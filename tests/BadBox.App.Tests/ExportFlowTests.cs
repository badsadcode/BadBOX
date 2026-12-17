using System.Buffers.Binary;
using Avalonia.Headless.XUnit;
using BadBox.App.Services;
using BadBox.App.ViewModels;
using BadBox.App.Views;
using BadBox.Audio;

namespace BadBox.App.Tests;

public class ExportFlowTests
{
    private static int SampleRateOf(byte[] wav) => BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24));
    private static int BitsOf(byte[] wav) => BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34));

    [AvaloniaFact]
    public async Task Exporting_the_mix_uses_the_chosen_format_and_rate()
    {
        var dialogs = new FakeDialogs { ExportAnswer = new ExportOptions(WavFormat.Pcm24, 48000, Stems: false) };
        var h = new Harness(dialogs);

        await h.ViewModel.ExportWavCommand.ExecuteAsync(null);

        var wav = dialogs.LastWritten!.ToArray();
        Assert.Equal(48000, SampleRateOf(wav));
        Assert.Equal(24, BitsOf(wav));
        Assert.Contains("Exported", h.ViewModel.StatusText);
    }

    [AvaloniaFact]
    public async Task Exporting_stems_writes_one_numbered_file_per_audible_channel()
    {
        var folder = new MemoryFolder();
        var dialogs = new FakeDialogs { ExportAnswer = new ExportOptions(WavFormat.Float32, 44100, Stems: true), ExportFolder = folder };
        var h = new Harness(dialogs);
        h.ViewModel.Channels[1].Muted = true;     // Harmony is skipped
        h.ViewModel.Channels[0].Name = "Lead: main?";

        await h.ViewModel.ExportWavCommand.ExecuteAsync(null);

        Assert.Equal(["01 Lead_ main_.wav", "03 Bass.wav", "04 Hats.wav", "05 Kick.wav", "06 Snare.wav"], folder.Files.Keys.Order());
        Assert.All(folder.Files.Values, wav => Assert.Equal(32, BitsOf(wav)));
        Assert.Single(folder.Files.Values.Select(w => w.Length).Distinct()); // all the same length
        Assert.Contains("5 stems", h.ViewModel.StatusText);
    }

    [AvaloniaFact]
    public async Task Cancelling_the_options_exports_nothing()
    {
        var dialogs = new FakeDialogs { ExportAnswer = null };
        var h = new Harness(dialogs);

        await h.ViewModel.ExportWavCommand.ExecuteAsync(null);

        Assert.Null(dialogs.LastWritten);
    }

    [Theory]
    [InlineData("Lead", "Lead")]
    [InlineData("A/B: test?", "A_B_ test_")]
    [InlineData("Ends with dots...", "Ends with dots")]
    [InlineData("  ", "Untitled")]
    [InlineData("tab\there", "tab_here")]
    public void File_names_are_safe_on_windows(string name, string expected) =>
        Assert.Equal(expected, MainViewModel.SafeFileName(name));

    [AvaloniaFact]
    public void Export_dialog_shows_the_last_choice_and_returns_what_is_picked()
    {
        var dialog = new ExportDialog(new ExportOptions(WavFormat.Pcm24, 96000, Stems: true));

        Assert.Equal(new ExportOptions(WavFormat.Pcm24, 96000, true), dialog.Chosen);
    }
}
