using System.Diagnostics;
using System.Text.Json;

namespace BadBox.App.Services;

/// <summary>What an autosave file is, stored next to it as JSON.</summary>
public sealed record AutosaveInfo(
    int ProcessId, DateTime ProcessStartUtc, DateTime SavedUtc, string SongName, string? OriginalPath);

/// <summary>An autosave left behind by a BadBox that didn't close normally.</summary>
public sealed record AbandonedAutosave(string SongPath, string InfoPath, AutosaveInfo Info);

/// <summary>
/// Crash protection. Each running BadBox writes its unsaved song to its own file in an app-data folder
/// (never over the user's files), and deletes it when it closes normally. A file whose BadBox is no longer
/// running was left by a crash or power cut: <see cref="FindAbandoned"/> finds those so they can be offered back.
/// </summary>
/// <remarks>
/// Each autosave is two files: <c>{session}.badbox</c> (an ordinary song file: it can even be opened by hand)
/// and <c>{session}.json</c> (whose process wrote it and when). "Still running" is judged by process id AND
/// process start time, because Windows reuses process ids.
/// </remarks>
public sealed class AutosaveStore
{
    private readonly string _session = Guid.NewGuid().ToString("N");
    private readonly Func<int, DateTime?> _processStartTime;

    /// <param name="processStartTime">How to look up a running process's start time (tests replace it). Null = not running.</param>
    public AutosaveStore(string folder, Func<int, DateTime?>? processStartTime = null)
    {
        Folder = folder;
        _processStartTime = processStartTime ?? RunningProcessStart;
    }

    public static AutosaveStore Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BadBox", "Autosave"));

    public string Folder { get; }
    public string SongPath => Path.Combine(Folder, _session + ".badbox");
    private string InfoPath => Path.Combine(Folder, _session + ".json");

    /// <summary>Who we are, for the info file. Tests can pretend to be another process.</summary>
    public int ProcessId { get; init; } = Environment.ProcessId;
    public DateTime ProcessStartUtc { get; init; } = Process.GetCurrentProcess().StartTime.ToUniversalTime();

    /// <summary>Writes this session's autosave. Replaces the previous one in one step, so a crash mid-write leaves the old one intact.</summary>
    public void Write(string songJson, string songName, string? originalPath, DateTime nowUtc)
    {
        Directory.CreateDirectory(Folder);
        WriteAtomically(SongPath, songJson);
        var info = new AutosaveInfo(ProcessId, ProcessStartUtc, nowUtc, songName, originalPath);
        WriteAtomically(InfoPath, JsonSerializer.Serialize(info));
    }

    /// <summary>Removes this session's autosave (saved, discarded, or closing normally). Safe to call any time.</summary>
    public void DeleteOwn()
    {
        TryDelete(SongPath);
        TryDelete(InfoPath);
    }

    /// <summary>Autosaves whose BadBox isn't running any more, newest first. Unreadable leftovers are skipped.</summary>
    public IReadOnlyList<AbandonedAutosave> FindAbandoned()
    {
        if (!Directory.Exists(Folder))
            return [];
        var found = new List<AbandonedAutosave>();
        foreach (var infoPath in Directory.EnumerateFiles(Folder, "*.json"))
        {
            string songPath = Path.ChangeExtension(infoPath, ".badbox");
            if (songPath == SongPath || !File.Exists(songPath))
                continue;
            try
            {
                var info = JsonSerializer.Deserialize<AutosaveInfo>(File.ReadAllText(infoPath));
                if (info is not null && !IsRunning(info))
                    found.Add(new AbandonedAutosave(songPath, infoPath, info));
            }
            catch (Exception)
            {
                // A half-written info file from a crash during writing: ignore it rather than fail startup.
            }
        }
        return [.. found.OrderByDescending(a => a.Info.SavedUtc)];
    }

    public static void Delete(AbandonedAutosave autosave)
    {
        TryDelete(autosave.SongPath);
        TryDelete(autosave.InfoPath);
    }

    private bool IsRunning(AutosaveInfo info) =>
        _processStartTime(info.ProcessId) is { } started && Math.Abs((started - info.ProcessStartUtc).TotalSeconds) < 2;

    private static DateTime? RunningProcessStart(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.HasExited ? null : process.StartTime.ToUniversalTime();
        }
        catch (Exception)
        {
            return null; // not running, or not allowed to look (then it's someone else's process anyway)
        }
    }

    private static void WriteAtomically(string path, string text)
    {
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception)
        {
            // Best effort: a leftover file is offered again next time, never a reason to crash.
        }
    }
}
