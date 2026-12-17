using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;

namespace BadBox.App.Services;

/// <param name="Name">Shown in the theme picker.</param>
/// <param name="File">File name in Themes/, without extension.</param>
/// <param name="BaseVariant">Light or Dark: decides how the built-in Fluent controls (combo boxes etc.) look.</param>
public sealed record ThemeInfo(string Name, string File, ThemeVariant BaseVariant)
{
    public override string ToString() => Name;
}

/// <summary>
/// Swaps colour themes at runtime. A theme is a ResourceDictionary of BB.* brushes; the UI only
/// refers to those through DynamicResource, so swapping the dictionary restyles everything live.
/// </summary>
public sealed class ThemeManager(Application app)
{
    private ResourceDictionary? _active;

    public IReadOnlyList<ThemeInfo> All { get; } =
    [
        new("Midnight Neon", "Neon", ThemeVariant.Dark),
        new("Paper", "Paper", ThemeVariant.Light),
        new("Pocket", "Pocket", ThemeVariant.Light),
    ];

    public ThemeInfo Current { get; private set; } = null!;

    /// <summary>Raised after a theme is applied, for code that caches brushes (e.g. view models).</summary>
    public event Action? Changed;

    public void Apply(ThemeInfo theme)
    {
        var dictionary = (ResourceDictionary)AvaloniaXamlLoader.Load(new Uri($"avares://BadBox/Themes/{theme.File}.axaml"));
        var merged = app.Resources.MergedDictionaries;
        if (_active is not null)
            merged.Remove(_active);
        merged.Add(dictionary);
        _active = dictionary;

        app.RequestedThemeVariant = theme.BaseVariant;
        Current = theme;
        Changed?.Invoke();
    }

    /// <summary>Looks up a BB.* brush from the active theme. Magenta means a key is missing from a theme file.</summary>
    public IBrush Brush(string key) =>
        app.TryGetResource(key, app.ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Magenta;

    public Color Color(string key) => Brush(key) is ISolidColorBrush solid ? solid.Color : Colors.Magenta;

    /// <summary>Channel colours cycle through the theme's eight channel brushes (BB.Channel0 to BB.Channel7).</summary>
    public Color ChannelColor(int channelIndex) => Color($"BB.Channel{channelIndex % 8}");
}
