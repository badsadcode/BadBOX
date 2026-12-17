using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using BadBox.App.Controls;
using BadBox.App.Services;
using BadBox.App.ViewModels;
using BadBox.App.Views;
using BadBox.Audio;

namespace BadBox.App.Tests;

/// <summary>Pretends to be a sound card: keeps the source so tests can pull samples from it.</summary>
public sealed class CapturingOutput : IAudioOutput
{
    public ISampleSource? Source { get; private set; }
    public string Name => "Test output";
    public int SampleRate => 44100;
    public bool IsPlaying => Source is not null;
    public double LatencySeconds { get; set; }
    public void Start(ISampleSource source) => Source = source;
    public void Stop() => Source = null;
    public void Dispose() { }

    /// <summary>Loudest sample in the next <paramref name="count"/> samples (0 if never started).</summary>
    public float PullPeak(int count = 4096)
    {
        if (Source is null)
            return 0;
        var buffer = new float[count * 2]; // stereo
        Source.Read(buffer);
        return buffer.Max(Math.Abs);
    }
}

/// <summary>The most recently created harness window (owner for dialogs in tests).</summary>
public static class TopLevelFinder
{
    public static Window? Last { get; set; }
}

/// <summary>A real MainWindow with a fresh demo song, shown headlessly.</summary>
public sealed class Harness
{
    /// <param name="dialogs">File pickers and questions; null = none (the app then never asks).</param>
    public Harness(IFileDialogs? dialogs = null, AutosaveStore? autosave = null, RecentFiles? recent = null,
        BadBox.Midi.IMidiKeyboard? midi = null, double latencySeconds = 0,
        BadBox.Audio.Transcription.IMicrophone? microphone = null)
    {
        var app = (App)Application.Current!;
        Output = new CapturingOutput { LatencySeconds = latencySeconds };
        ViewModel = new MainViewModel(new AudioEngine(Output), app.Themes, dialogs, autosave: autosave, recent: recent, midi: midi,
            microphone: microphone);
        Window = new MainWindow { DataContext = ViewModel, Width = 1360, Height = 880 };
        TopLevelFinder.Last = Window;
        Window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    public CapturingOutput Output { get; }
    public MainViewModel ViewModel { get; }
    public MainWindow Window { get; }
    public PianoRoll Roll => Window.FindControl<PianoRoll>("Roll")!;

    public SequenceCellViewModel Cell(int channel, int bar) => ViewModel.Channels[channel].Cells[bar];

    /// <summary>
    /// Window coordinates of a point a few ticks after <paramref name="tick"/> (view ticks: from the start of
    /// the first bar shown) in a pitch's row of the piano roll.
    /// </summary>
    public Point RollPoint(int pitch, int tick)
    {
        // Like a person would: scroll the row into view first if it's hidden.
        var scroller = Window.FindControl<ScrollViewer>("RollScroller")!;
        double rowTop = Roll.RowTop(pitch);
        if (rowTop < scroller.Offset.Y || rowTop + Roll.RowHeight > scroller.Offset.Y + scroller.Viewport.Height)
        {
            scroller.Offset = new Vector(0, Math.Max(0, rowTop - scroller.Viewport.Height / 2));
            Pump();
        }
        double tickWidth = (Roll.Bounds.Width - PianoRoll.KeyWidth) / ViewModel.Roll.ViewTicks;
        var local = new Point(PianoRoll.KeyWidth + (tick + 4) * tickWidth, rowTop + Roll.RowHeight / 2);
        return Roll.TranslatePoint(local, Window)!.Value;
    }

    public void Pump() => Dispatcher.UIThread.RunJobs();
}
