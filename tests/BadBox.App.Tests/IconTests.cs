using Avalonia;
using Avalonia.Headless.XUnit;
using BadBox.App.Controls;

namespace BadBox.App.Tests;

public class IconTests
{
    private static readonly string IconFolder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
        "src", "BadBox.App", "Assets", "Icons");

    public static TheoryData<string> AllIcons =>
        [.. Directory.GetFiles(IconFolder, "*.svg").Select(f => Path.GetFileNameWithoutExtension(f)!).Order()];

    [AvaloniaTheory]
    [MemberData(nameof(AllIcons))]
    public void Every_icon_loads_and_stays_inside_its_box(string name)
    {
        var icon = IconLibrary.Get(name);

        Assert.Equal(new Rect(0, 0, 24, 24), icon.ViewBox);
        Assert.NotEmpty(icon.Parts);
        foreach (var part in icon.Parts)
        {
            Assert.True(part.Fill || part.Stroke, $"{name}: a shape that is neither filled nor stroked");
            var bounds = part.Geometry.Bounds.Inflate(part.Stroke ? part.StrokeWidth / 2 : 0);
            Assert.True(new Rect(0, 0, 24, 24).Contains(bounds), $"{name}: {bounds} goes outside 24×24");
        }
    }

    [AvaloniaFact]
    public void Every_icon_the_app_names_exists()
    {
        // Icon names used in XAML and code; a typo would only show up as an exception at runtime.
        var source = Directory.GetFiles(Path.Combine(IconFolder, "..", ".."), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".axaml") || f.EndsWith(".cs"))
            .Select(File.ReadAllText);
        var used = source.SelectMany(text => System.Text.RegularExpressions.Regex.Matches(text, @"Kind\s*=\s*""([a-z0-9-]+)""|""(wave-[a-z0-9-]+)""")
            .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)).Distinct().ToList();

        Assert.True(used.Count >= 30, $"only found {used.Count} icon names: the search pattern may be out of date");
        Assert.All(used, name => Assert.True(File.Exists(Path.Combine(IconFolder, name + ".svg")), $"missing icon: {name}"));
    }

    [AvaloniaFact]
    public void The_logo_has_six_letters_with_ids_for_colouring()
    {
        var logo = IconLibrary.Get("logo.svg");

        Assert.Equal(new Rect(0, 0, 120, 28), logo.ViewBox);
        Assert.Equal(["letter-0", "letter-1", "letter-2", "letter-3", "letter-4", "letter-5"], logo.Parts.Select(p => p.Id));
    }
}
