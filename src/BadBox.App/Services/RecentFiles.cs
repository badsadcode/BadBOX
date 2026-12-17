using System.Text.Json;

namespace BadBox.App.Services;

/// <summary>The songs opened or saved most recently (full paths, newest first), kept in a small JSON file in app data.</summary>
public sealed class RecentFiles(string settingsFile)
{
    public const int MaxEntries = 10;

    public static RecentFiles Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BadBox", "recent.json"));

    public IReadOnlyList<string> List()
    {
        try
        {
            return File.Exists(settingsFile)
                ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(settingsFile)) ?? []
                : [];
        }
        catch (Exception)
        {
            return []; // a damaged settings file shouldn't stop the app; it's rewritten on the next save
        }
    }

    /// <summary>Puts a path at the top (moving it if it's already listed).</summary>
    public void Add(string path) =>
        Write([path, .. List().Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase))]);

    public void Remove(string path) =>
        Write([.. List().Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase))]);

    public void Clear() => Write([]);

    private void Write(IEnumerable<string> paths)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsFile)!);
            File.WriteAllText(settingsFile, JsonSerializer.Serialize(paths.Take(MaxEntries).ToList()));
        }
        catch (Exception)
        {
            // Recent files are a convenience; failing to remember one is not worth an error.
        }
    }
}
