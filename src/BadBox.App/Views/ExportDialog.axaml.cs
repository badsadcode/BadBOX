using Avalonia.Controls;
using BadBox.App.Services;
using BadBox.App.ViewModels;
using BadBox.Audio;

namespace BadBox.App.Views;

/// <summary>Lets the user choose how to export. Closes with the chosen <see cref="ExportOptions"/>, or null if cancelled.</summary>
public partial class ExportDialog : Window
{
    public static IReadOnlyList<Option<ExportKind>> WhatOptions { get; } =
    [
        new(ExportKind.Song, "The whole song (one WAV)"),
        new(ExportKind.Stems, "Stems (one WAV per channel)"),
        new(ExportKind.Midi, "MIDI file (notes only)"),
    ];

    public static IReadOnlyList<Option<WavFormat>> FormatOptions { get; } =
        [new(WavFormat.Pcm16, "WAV 16-bit (CD quality)"), new(WavFormat.Pcm24, "WAV 24-bit"), new(WavFormat.Float32, "WAV 32-bit float")];

    public static IReadOnlyList<Option<int>> RateOptions { get; } =
        [new(44100, "44.1 kHz"), new(48000, "48 kHz"), new(88200, "88.2 kHz"), new(96000, "96 kHz")];

    // Avalonia's XAML loader needs a parameterless constructor.
    public ExportDialog() : this(ExportOptions.Default) { }

    public ExportDialog(ExportOptions current)
    {
        InitializeComponent();
        What.ItemsSource = WhatOptions;
        Format.ItemsSource = FormatOptions;
        Rate.ItemsSource = RateOptions;
        What.SelectedItem = WhatOptions.First(o => o.Value == current.Kind);
        Format.SelectedItem = FormatOptions.First(o => o.Value == current.Format);
        Rate.SelectedItem = RateOptions.FirstOrDefault(o => o.Value == current.SampleRate) ?? RateOptions[0];

        What.SelectionChanged += (_, _) => UpdateHint();
        Format.SelectionChanged += (_, _) => UpdateHint();
        UpdateHint();
        ExportButton.Click += (_, _) => Close(Chosen);
        CancelButton.Click += (_, _) => Close(null);
    }

    public ExportOptions Chosen => new(
        ((Option<WavFormat>)Format.SelectedItem!).Value,
        ((Option<int>)Rate.SelectedItem!).Value,
        ((Option<ExportKind>)What.SelectedItem!).Value);

    private void UpdateHint()
    {
        var chosen = Chosen;
        bool audio = chosen.Kind != ExportKind.Midi;
        Format.IsEnabled = audio;
        Rate.IsEnabled = audio;
        if (!audio)
        {
            Hint.Text = "Notes, tempo and time signature, one track per channel, for other music software. "
                + "Sounds stay in BadBox: the other program plays the notes with its own instruments.";
            return;
        }
        Hint.Text = chosen.Kind == ExportKind.Stems
            ? "Each channel you can hear (mute and solo count) becomes its own file, all the same length, so they line up "
              + "in another program. Stems skip the master limiter, so together they add up exactly to the mix"
              + (chosen.Format == WavFormat.Float32 ? "." : "; 32-bit float keeps any peaks above full scale.")
            : chosen.Format switch
            {
                WavFormat.Pcm16 => "Best for sharing and playing anywhere. Dithered, so quiet endings stay smooth.",
                WavFormat.Pcm24 => "More headroom if you'll mix or master it further.",
                _ => "Never clips. For further work in another music program.",
            };
    }
}
