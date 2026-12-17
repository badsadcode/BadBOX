using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BadBox.App.Services;
using BadBox.App.ViewModels;
using BadBox.App.Views;
using BadBox.Audio;
using BadBox.Audio.OpenAL;

namespace BadBox.App;

public partial class App : Application
{
    public ThemeManager Themes { get; private set; } = null!;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Themes = new ThemeManager(this);
        Themes.Apply(Themes.All[0]);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            IAudioOutput output = (IAudioOutput?)OpenAlOutput.TryCreate(out string error) ?? new NullAudioOutput(error);
            var engine = new AudioEngine(output);
            var window = new MainWindow();
            var viewModel = new MainViewModel(engine, Themes, new AvaloniaFileDialogs(window),
                autosave: AutosaveStore.Default, recent: RecentFiles.Default, midi: new BadBox.Midi.DryWetMidiKeyboard(), microphone: new OpenAlMicrophone());
            window.DataContext = viewModel;
            window.Opened += async (_, _) => await viewModel.OfferRecoveryAsync();
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => viewModel.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
