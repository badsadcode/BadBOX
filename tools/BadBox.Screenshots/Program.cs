using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using BadBox.App.Services;
using BadBox.App.ViewModels;
using BadBox.App.Views;
using BadBox.Audio;

// Usage: dotnet run --project tools/BadBox.Screenshots -- [output folder]
string outputDir = Path.GetFullPath(args.Length > 0 ? args[0] : "screenshots");
Directory.CreateDirectory(outputDir);

AppBuilder.Configure<BadBox.App.App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .WithInterFont()
    .SetupWithoutStarting();

var app = (BadBox.App.App)Application.Current!;

foreach (var theme in app.Themes.All)
{
    app.Themes.Apply(theme);
    var vm = new MainViewModel(new AudioEngine(new NullAudioOutput("Headless preview")), app.Themes, dialogs: null);

    // Pretend we're mid-song so the playhead and highlights are visible.
    vm.SelectCell(vm.Channels[0].Cells[1]);
    vm.ShowPlayingBar(1);
    vm.Roll.SetPlayhead(vm.Song.TicksPerBar + 6 * 24 + 10);
    vm.AddNote(new BadBox.Core.Note(84, 14 * 24, 48)); // so Undo shows as enabled

    var window = new MainWindow { DataContext = vm, Width = 1360, Height = 880 };
    window.Show();
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();

    string path = Path.Combine(outputDir, $"badbox-{theme.File.ToLowerInvariant()}.png");
    using (var frame = window.CaptureRenderedFrame())
        frame?.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    window.Close();
    Console.WriteLine(path);
}

// The Hum to notes window with a synthetic hummed melody (vibrato, scoops, 25 cents sharp).
{
    app.Themes.Apply(app.Themes.All[0]);
    var song = BadBox.Core.DemoSong.Create();
    song.Key = 9;
    song.Scale = BadBox.Core.ScaleType.Minor;
    var hum = new HumViewModel(null, song, "Lead", microphone: new BadBox.Audio.OpenAL.OpenAlMicrophone());
    int[] melody = [57, 60, 64, 62, 60, 59, 57, 64, 62, 60];
    const int rate = 44100;
    var samples = new float[(int)((0.2 + melody.Length * 0.35 + 0.3) * rate)];
    double phase = 0;
    for (int i = 0; i < samples.Length; i++)
    {
        double t = (double)i / rate;
        int index = (int)((t - 0.2) / 0.35);
        if (t < 0.2 || index >= melody.Length) continue;
        double inNote = t - 0.2 - index * 0.35;
        if (inNote > 0.3) continue;
        double cents = 25 + 30 * Math.Sin(2 * Math.PI * 5.5 * t) * Math.Clamp((inNote - 0.1) / 0.1, 0, 1) - 80 * Math.Max(0, 1 - inNote / 0.06);
        phase += 440 * Math.Pow(2, (melody[index] - 69 + cents / 100) / 12) / rate;
        double envelope = Math.Min(1, Math.Min(inNote / 0.02, (0.3 - inNote) / 0.03));
        samples[i] = (float)(0.3 * envelope * (Math.Sin(2 * Math.PI * phase) + 0.4 * Math.Sin(4 * Math.PI * phase) + 0.2 * Math.Sin(6 * Math.PI * phase)));
    }
    // Keep the UI thread running while the analysis finishes: blocking it would deadlock (the analysis
    // continues on the UI thread when its background work is done).
    var analysis = hum.AnalyseAsync(new BadBox.Audio.Transcription.MonoAudio(samples, rate), "the recording");
    while (!analysis.IsCompleted)
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(10);
    }
    var window = new HumWindow { DataContext = hum };
    window.Show();
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    string path = Path.Combine(outputDir, "badbox-hum.png");
    using (var frame = window.CaptureRenderedFrame())
        frame?.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    window.Close();
    Console.WriteLine(path);
}

// The export dialog, set to stems.
{
    app.Themes.Apply(app.Themes.All[0]);
    var dialog = new ExportDialog(new BadBox.App.Services.ExportOptions(BadBox.Audio.WavFormat.Pcm24, 48000, BadBox.App.Services.ExportKind.Stems));
    dialog.Show();
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    string path = Path.Combine(outputDir, "badbox-export-dialog.png");
    using (var frame = dialog.CaptureRenderedFrame())
        frame?.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    dialog.Close();
    Console.WriteLine(path);
}

// The "save changes?" dialog.
{
    app.Themes.Apply(app.Themes.All[0]);
    var dialog = new SaveChangesDialog("First Light");
    dialog.Show();
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    string path = Path.Combine(outputDir, "badbox-save-dialog.png");
    using (var frame = dialog.CaptureRenderedFrame())
        frame?.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    dialog.Close();
    Console.WriteLine(path);
}

// The FM editor and the wave drawing pad, cropped to the side panel.
foreach (var (file, setup) in new (string, Action<MainViewModel>)[]
{
    ("panel-fm", vm => vm.ApplyPreset(BadBox.Core.BuiltInPresets.All.First(p => p.Name == "E-Piano"))),
    ("panel-drawn", vm => vm.Editor!.Wave = ChannelEditorViewModel.WaveOptions.First(o => o.Value == BadBox.Core.Waveform.Custom)),
    ("panel-filter", vm => { vm.ApplyPreset(BadBox.Core.BuiltInPresets.All.First(p => p.Name == "Acid Bass")); vm.Editor!.Tab = EditorTab.Filter; }),
    ("panel-envelope", vm => vm.Editor!.Tab = EditorTab.Envelope),
    ("panel-pitch", vm => vm.Editor!.Tab = EditorTab.Pitch),
    ("panel-fx", vm => vm.Editor!.Tab = EditorTab.Effects),
})
{
    app.Themes.Apply(app.Themes.All[0]);
    var vm = new MainViewModel(new AudioEngine(new NullAudioOutput("Headless preview")), app.Themes, dialogs: null);
    setup(vm);
    var window = new MainWindow { DataContext = vm, Width = 1360, Height = 1000 };
    window.Show();
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    string path = Path.Combine(outputDir, $"badbox-{file}.png");
    using (var frame = window.CaptureRenderedFrame())
    using (var cropped = new Avalonia.Media.Imaging.CroppedBitmap(frame!, new Avalonia.PixelRect(985, 175, 370, 790)))
    {
        var target = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(370, 790));
        using (var ctx = target.CreateDrawingContext())
            ctx.DrawImage(cropped, new Avalonia.Rect(0, 0, 370, 790));
        target.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
    window.Close();
    Console.WriteLine(path);
}

// A busier song in the default theme: 4-bar view, A minor highlighting, a selection, varied velocities.
{
    app.Themes.Apply(app.Themes.All[0]);
    var vm = new MainViewModel(new AudioEngine(new NullAudioOutput("Headless preview")), app.Themes, dialogs: null);
    for (int i = 0; i < 2; i++)
        vm.DuplicateChannel(vm.Channels[i]);
    vm.BarCount = 16;
    vm.SetLoop(4, 7);
    vm.SelectedKey = MainViewModel.KeyOptions[9];
    vm.SelectedScale = MainViewModel.ScaleOptions.First(o => o.Value == BadBox.Core.ScaleType.Minor);
    vm.SelectCell(vm.Channels[0].Cells[0]);
    vm.SelectedView = MainViewModel.ViewOptions.First(o => o.Value == 4);
    vm.Roll.PaintVelocity(100, 0.45, true);
    vm.Roll.PaintVelocity(200, 0.7, true);
    vm.Roll.PointerDown(390 + 50, 72); vm.Roll.PointerUp();
    vm.Roll.PointerDown(390 + 100, 76, shift: true); vm.Roll.PointerUp();
    vm.Roll.SetCursor(2 * 384 + 96);
    vm.Roll.SetPlayhead(3 * 384 + 120);
    vm.ShowPlayingBar(3);
    vm.ClickCell(vm.Channels[2].Cells[4], false);
    vm.ClickCell(vm.Channels[3].Cells[5], true);
    vm.SelectCell(vm.Channels[0].Cells[1]);
    vm.Editor!.Tab = EditorTab.Pitch;

    var window = new MainWindow { DataContext = vm, Width = 1360, Height = 880 };
    window.Show();
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    string path = Path.Combine(outputDir, "badbox-busy.png");
    using (var frame = window.CaptureRenderedFrame())
        frame?.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    window.Close();
    Console.WriteLine(path);
}
