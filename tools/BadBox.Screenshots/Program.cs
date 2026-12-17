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
    vm.PlayheadTick = 6 * 24 + 10;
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

// A busier song in the default theme: many channels and bars, a loop, triplet grid.
{
    app.Themes.Apply(app.Themes.All[0]);
    var vm = new MainViewModel(new AudioEngine(new NullAudioOutput("Headless preview")), app.Themes, dialogs: null);
    for (int i = 0; i < 5; i++)
        vm.DuplicateChannel(vm.Channels[i % 4]);
    vm.BarCount = 24;
    vm.SetLoop(4, 7);
    vm.SelectedGrid = vm.GridOptions.First(g => g.PerBeat == 3);
    vm.SelectCell(vm.Channels[1].Cells[5]);
    vm.Editor!.Pan = -0.4;
    vm.Editor.Waveform = BadBox.Core.Waveform.Saw;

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
