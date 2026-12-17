using BadBox.App.Services;
using BadBox.Audio.Transcription;
using BadBox.Core;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadBox.App.ViewModels;

/// <summary>What the Hum window needs from the main window: playing the song along with the microphone.</summary>
public interface IHumHost
{
    /// <summary>
    /// Starts the song from its loop start (for humming along), after a count-in if that's switched on.
    /// Returns the song tick it starts at and how long the count-in lasts.
    /// </summary>
    (int StartTick, double CountInSeconds) StartSongForHumming();
    void StopSong();

    /// <summary>How far the speakers lag the engine (hummed notes are shifted back by this).</summary>
    double OutputLatencySeconds { get; }
}

/// <summary>
/// The Hum to notes window: get a recording (a WAV file, or the microphone), find its notes, show them, and
/// let the user tune the options before inserting. Analysing is slow-ish (it runs in the background, once per
/// recording); finding notes from the analysis is instant, so options update the preview immediately.
/// </summary>
public sealed partial class HumViewModel : ObservableObject
{
    // Mic recordings arrive a little late on top of the speaker lag (OpenAL hands over audio every ~20 ms).
    private const double MicrophoneLatencySeconds = 0.02;

    private readonly IFileDialogs? _dialogs;
    private readonly Song _song;
    private readonly string _channelName;
    private readonly int _cursorTick;
    private readonly IMicrophone? _microphone;
    private readonly IHumHost? _host;
    private readonly DispatcherTimer _meterTimer;
    private IReadOnlyList<PitchFrame> _frames = [];
    private bool _songPlaying;

    /// <param name="channelName">The channel the notes will go into.</param>
    /// <param name="cursorTick">Where notes go when not humming along with the song (the piano roll's cursor).</param>
    public HumViewModel(IFileDialogs? dialogs, Song song, string channelName, int cursorTick = 0,
        IMicrophone? microphone = null, IHumHost? host = null)
    {
        _dialogs = dialogs;
        _song = song;
        _channelName = channelName;
        _cursorTick = cursorTick;
        _microphone = microphone;
        _host = host;
        _meterTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => UpdateMeter());
        StartTick = cursorTick;
        SnapToScale = song.Scale != ScaleType.Chromatic;
        ScaleName = song.Scale == ScaleType.Chromatic
            ? "no scale set (choose one under the piano roll)"
            : $"{Scales.KeyNames[song.Key]} {Scales.Name(song.Scale).ToLowerInvariant()}";
    }

    /// <summary>Where the notes will go, e.g. "Lead, from bar 3 (the cursor)".</summary>
    public string Target => $"{_channelName}, from bar {StartTick / _song.TicksPerBar + 1} " +
        (TimeShiftSeconds > 0 ? "(where the song started)" : "(the cursor)");

    /// <summary>Song position the recording's time zero maps to.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Target))]
    public partial int StartTick { get; private set; }

    /// <summary>Seconds to move every note earlier (latency when humming along with the song), else 0.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Target))]
    public partial double TimeShiftSeconds { get; private set; }

    public bool HasMicrophone => _microphone is not null;

    /// <summary>Play the song while recording, so the humming fits its bars.</summary>
    [ObservableProperty] public partial bool PlaySongWhileHumming { get; set; } = true;

    [ObservableProperty] public partial bool IsRecording { get; private set; }
    [ObservableProperty] public partial double MicLevel { get; private set; }
    [ObservableProperty] public partial string RecordingTime { get; private set; } = "";

    /// <summary>Record button: starts, or stops and analyses.</summary>
    [RelayCommand]
    private async Task ToggleRecording()
    {
        if (IsRecording)
            await StopRecordingAsync();
        else
            StartRecording();
    }

    public void StartRecording()
    {
        if (_microphone is null || IsRecording)
            return;
        if (!_microphone.Start(out string error))
        {
            Status = error;
            return;
        }
        IsRecording = true;
        _songPlaying = PlaySongWhileHumming && _host is not null;
        if (_songPlaying)
        {
            var (start, countIn) = _host!.StartSongForHumming();
            StartTick = start;
            // The recording starts before the count-in; the song (and the humming) after it, heard late by the latency.
            TimeShiftSeconds = countIn + _host.OutputLatencySeconds + MicrophoneLatencySeconds;
        }
        else
        {
            StartTick = _cursorTick;
            TimeShiftSeconds = 0;
        }
        Status = !_songPlaying ? "Recording: hum now. Press Stop when done."
            : TimeShiftSeconds > 0.5 ? "Count-in… then hum along with the song. Press Stop when done."
            : "Recording: hum along with the song. Press Stop when done.";
        _meterTimer.Start();
    }

    public async Task StopRecordingAsync()
    {
        if (!IsRecording || _microphone is null)
            return;
        var audio = _microphone.Stop();
        if (_songPlaying)
            _host!.StopSong();
        _meterTimer.Stop();
        IsRecording = false;
        MicLevel = 0;
        await AnalyseAsync(audio, "your humming");
    }

    private void UpdateMeter()
    {
        if (_microphone is null)
            return;
        MicLevel = _microphone.Level;
        RecordingTime = TimeSpan.FromSeconds(_microphone.Seconds).ToString(@"m\:ss");
    }

    /// <summary>Closing the window while recording: stop cleanly, keep nothing.</summary>
    public void Abandon()
    {
        if (!IsRecording)
            return;
        _microphone?.Stop();
        if (_songPlaying)
            _host?.StopSong();
        _meterTimer.Stop();
        IsRecording = false;
    }
    public string ScaleName { get; }
    public bool CanSnapToScale => _song.Scale != ScaleType.Chromatic;

    /// <summary>The notes found with the current options; what gets inserted.</summary>
    [ObservableProperty] public partial Transcription? Result { get; private set; }

    [ObservableProperty] public partial string Status { get; private set; } = "Record yourself, or load a recording of humming, singing or whistling.";
    [ObservableProperty] public partial bool IsBusy { get; private set; }

    [ObservableProperty] public partial bool SnapToScale { get; set; }
    [ObservableProperty] public partial bool CorrectTuning { get; set; } = true;

    /// <summary>Snap start and length to the song's grid when inserting.</summary>
    [ObservableProperty] public partial bool Quantize { get; set; } = true;

    public bool HasNotes => Result is { Notes.Count: > 0 };

    partial void OnSnapToScaleChanged(bool value) => FindNotes();
    partial void OnCorrectTuningChanged(bool value) => FindNotes();
    partial void OnResultChanged(Transcription? value) => OnPropertyChanged(nameof(HasNotes));

    [RelayCommand]
    private async Task LoadWav()
    {
        if (_dialogs is null || await _dialogs.OpenReadAsync(FileKind.Wav) is not { } stream)
            return;
        try
        {
            MonoAudio audio;
            await using (stream)
                audio = WavReader.Read(stream);
            StartTick = _cursorTick; // a file starts at the cursor
            TimeShiftSeconds = 0;
            await AnalyseAsync(audio, "the recording");
        }
        catch (Exception ex)
        {
            Status = $"Couldn't read that file: {ex.Message}";
        }
    }

    /// <summary>Analyses a recording in the background, then finds its notes.</summary>
    public async Task AnalyseAsync(MonoAudio audio, string description)
    {
        IsBusy = true;
        Status = $"Listening to {description} ({audio.Seconds:0.0} s)…";
        try
        {
            _frames = await Task.Run(() => PitchTracker.Track(audio));
            FindNotes();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void FindNotes()
    {
        if (_frames.Count == 0)
            return;
        Result = NoteFinder.Find(_frames, new TranscriptionOptions
        {
            Scale = SnapToScale ? _song.Scale : ScaleType.Chromatic,
            Key = _song.Key,
            CorrectTuning = CorrectTuning,
        });
        int count = Result.Notes.Count;
        Status = count == 0
            ? "No notes found. Hum a bit louder or closer, one note at a time, in a quiet room."
            : $"{count} note{(count == 1 ? "" : "s")} found."
              + (CorrectTuning && Math.Abs(Result.TuningOffsetCents) >= 5
                  ? $" You were {Math.Abs(Result.TuningOffsetCents):0} cents {(Result.TuningOffsetCents > 0 ? "sharp" : "flat")}: corrected."
                  : "");
    }
}
