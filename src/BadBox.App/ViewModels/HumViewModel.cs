using BadBox.App.Services;
using BadBox.Audio.Transcription;
using BadBox.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadBox.App.ViewModels;

/// <summary>
/// The Hum to notes window: get a recording (a WAV file, or the microphone), find its notes, show them, and
/// let the user tune the options before inserting. Analysing is slow-ish (it runs in the background, once per
/// recording); finding notes from the analysis is instant, so options update the preview immediately.
/// </summary>
public sealed partial class HumViewModel : ObservableObject
{
    private readonly IFileDialogs? _dialogs;
    private readonly Song _song;
    private IReadOnlyList<PitchFrame> _frames = [];

    /// <param name="targetDescription">Where the notes will go, e.g. "Lead, from bar 3 (the cursor)".</param>
    public HumViewModel(IFileDialogs? dialogs, Song song, string targetDescription)
    {
        _dialogs = dialogs;
        _song = song;
        Target = targetDescription;
        SnapToScale = song.Scale != ScaleType.Chromatic;
        ScaleName = song.Scale == ScaleType.Chromatic
            ? "no scale set (choose one under the piano roll)"
            : $"{Scales.KeyNames[song.Key]} {Scales.Name(song.Scale).ToLowerInvariant()}";
    }

    public string Target { get; }
    public string ScaleName { get; }
    public bool CanSnapToScale => _song.Scale != ScaleType.Chromatic;

    /// <summary>The notes found with the current options; what gets inserted.</summary>
    [ObservableProperty] public partial Transcription? Result { get; private set; }

    [ObservableProperty] public partial string Status { get; private set; } = "Load a recording of humming, singing or whistling.";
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
