using BadBox.Core;

namespace BadBox.App.Services;

/// <summary>
/// User presets: one <c>.badboxinst</c> file (an instrument as JSON) per preset, in a folder in the
/// user's app data. Plain files, so presets can be shared, backed up or deleted with any file manager.
/// </summary>
public sealed class PresetStore(string folder)
{
    public const string FileExtension = ".badboxinst";

    public static PresetStore Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BadBox", "Presets"));

    public string Folder { get; } = folder;

    /// <summary>User presets, by name, loaded fresh from disk. Unreadable files are skipped.</summary>
    public IReadOnlyList<Preset> List()
    {
        if (!Directory.Exists(Folder))
            return [];
        var presets = new List<Preset>();
        foreach (var path in Directory.EnumerateFiles(Folder, "*" + FileExtension).Order())
        {
            try
            {
                presets.Add(new Preset(Path.GetFileNameWithoutExtension(path), "My presets",
                    SongSerializer.InstrumentFromJson(File.ReadAllText(path))));
            }
            catch (Exception)
            {
                // A broken or half-written file shouldn't break the menu.
            }
        }
        return presets;
    }

    public void EnsureFolder() => Directory.CreateDirectory(Folder);
}
