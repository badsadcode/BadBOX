using Avalonia.Headless.XUnit;
using BadBox.App.Services;
using BadBox.Core;

namespace BadBox.App.Tests;

/// <summary>A temporary folder that cleans itself up.</summary>
public sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "badbox-test-" + Guid.NewGuid().ToString("N"));
    public void Dispose()
    {
        if (Directory.Exists(Path))
            Directory.Delete(Path, recursive: true);
    }
}

public class AutosaveStoreTests
{
    private static readonly DateTime Start = new(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>A store pretending to be process <paramref name="pid"/>, in a world where only <paramref name="running"/> processes exist.</summary>
    private static AutosaveStore Store(string folder, int pid, params (int Pid, DateTime Start)[] running) =>
        new(folder, p => running.Where(r => r.Pid == p).Select(r => (DateTime?)r.Start).FirstOrDefault())
        {
            ProcessId = pid,
            ProcessStartUtc = Start,
        };

    [Fact]
    public void Writes_a_song_and_info_file_and_cleans_up_on_request()
    {
        using var temp = new TempFolder();
        var store = Store(temp.Path, 1);

        store.Write(SongSerializer.ToJson(DemoSong.Create()), "First Light", null, Start);
        Assert.Equal("First Light", SongSerializer.FromJson(File.ReadAllText(store.SongPath)).Name);
        Assert.Equal(2, Directory.GetFiles(temp.Path).Length);

        store.DeleteOwn();
        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public void A_crashed_sessions_autosave_is_found()
    {
        using var temp = new TempFolder();
        Store(temp.Path, pid: 100).Write("{}", "Lost song", @"C:\Music\Lost song.badbox", Start);

        var abandoned = Store(temp.Path, pid: 200).FindAbandoned(); // process 100 isn't running any more

        var found = Assert.Single(abandoned);
        Assert.Equal("Lost song", found.Info.SongName);
        Assert.Equal(@"C:\Music\Lost song.badbox", found.Info.OriginalPath);
    }

    [Fact]
    public void Another_running_badbox_is_left_alone()
    {
        using var temp = new TempFolder();
        Store(temp.Path, pid: 100).Write("{}", "Open elsewhere", null, Start);

        var abandoned = Store(temp.Path, pid: 200, running: (100, Start)).FindAbandoned();

        Assert.Empty(abandoned);
    }

    [Fact]
    public void A_reused_process_id_does_not_hide_a_crash()
    {
        using var temp = new TempFolder();
        Store(temp.Path, pid: 100).Write("{}", "Crashed", null, Start);

        // Some other program got process id 100 later, so its start time differs.
        var abandoned = Store(temp.Path, pid: 200, running: (100, Start.AddHours(3))).FindAbandoned();

        Assert.Single(abandoned);
    }

    [Fact]
    public void Its_own_autosave_is_never_offered()
    {
        using var temp = new TempFolder();
        var store = Store(temp.Path, pid: 100);
        store.Write("{}", "Mine", null, Start);

        Assert.Empty(store.FindAbandoned()); // even though "process 100" looks not-running to this fake
    }

    [Fact]
    public void Newest_comes_first_and_damaged_leftovers_are_skipped()
    {
        using var temp = new TempFolder();
        Store(temp.Path, 1).Write("{}", "Older", null, Start);
        Store(temp.Path, 2).Write("{}", "Newer", null, Start.AddMinutes(5));
        File.WriteAllText(System.IO.Path.Combine(temp.Path, "broken.json"), "{ half wri");
        File.WriteAllText(System.IO.Path.Combine(temp.Path, "broken.badbox"), "");

        var abandoned = Store(temp.Path, 3).FindAbandoned();

        Assert.Equal(["Newer", "Older"], abandoned.Select(a => a.Info.SongName));
    }
}

public class AutosaveFlowTests
{
    private static AutosaveStore Store(string folder) => new(folder, _ => null);

    [AvaloniaFact]
    public void Autosaves_only_unsaved_changes_and_only_when_something_changed()
    {
        using var temp = new TempFolder();
        var store = Store(temp.Path);
        var h = new Harness(autosave: store);

        h.ViewModel.AutosaveNow();
        Assert.False(File.Exists(store.SongPath));     // nothing unsaved yet

        h.ViewModel.AddNote(new Note(90, 0, 24));
        h.ViewModel.AutosaveNow();
        Assert.True(File.Exists(store.SongPath));
        Assert.StartsWith("Autosaved", h.ViewModel.AutosaveStatus);
        var written = File.GetLastWriteTimeUtc(store.SongPath);

        File.SetLastWriteTimeUtc(store.SongPath, written.AddDays(-1));
        h.ViewModel.AutosaveNow();                      // no change since: not rewritten
        Assert.Equal(written.AddDays(-1), File.GetLastWriteTimeUtc(store.SongPath));
    }

    [AvaloniaFact]
    public void The_autosave_holds_the_latest_edit()
    {
        using var temp = new TempFolder();
        var store = Store(temp.Path);
        var h = new Harness(autosave: store);

        h.ViewModel.AddNote(new Note(90, 0, 24));
        h.ViewModel.AutosaveNow();
        h.ViewModel.SongName = "Renamed";
        h.ViewModel.AutosaveNow();

        Assert.Equal("Renamed", SongSerializer.FromJson(File.ReadAllText(store.SongPath)).Name);
    }

    [AvaloniaFact]
    public async Task Saving_and_undoing_to_saved_remove_the_autosave()
    {
        using var temp = new TempFolder();
        var store = Store(temp.Path);
        var h = new Harness(new FakeDialogs(), autosave: store);

        h.ViewModel.AddNote(new Note(90, 0, 24));
        h.ViewModel.AutosaveNow();
        await h.ViewModel.SaveSongAsync();
        Assert.False(File.Exists(store.SongPath));

        h.ViewModel.AddNote(new Note(91, 0, 24));
        h.ViewModel.AutosaveNow();
        h.ViewModel.UndoCommand.Execute(null);          // back to what's saved
        h.ViewModel.AutosaveNow();
        Assert.False(File.Exists(store.SongPath));
    }

    [AvaloniaFact]
    public void Closing_normally_removes_the_autosave()
    {
        using var temp = new TempFolder();
        var store = Store(temp.Path);
        var h = new Harness(autosave: store);
        h.ViewModel.AddNote(new Note(90, 0, 24));
        h.ViewModel.AutosaveNow();

        h.ViewModel.Dispose();

        Assert.False(File.Exists(store.SongPath));
    }

    /// <summary>Leaves an autosave behind as a crashed BadBox would, and returns the folder.</summary>
    private static string CrashWith(TempFolder temp, Song song, string? originalPath = null)
    {
        new AutosaveStore(temp.Path, _ => null) { ProcessId = 999_999 }
            .Write(SongSerializer.ToJson(song), song.Name, originalPath, DateTime.UtcNow);
        return temp.Path;
    }

    private static Song LostSong()
    {
        var song = SongTemplates.Empty();
        song.Name = "Lost masterpiece";
        song.Tempo = 101;
        return song;
    }

    [AvaloniaFact]
    public async Task After_a_crash_restore_brings_the_song_back_as_unsaved_work()
    {
        using var temp = new TempFolder();
        CrashWith(temp, LostSong());
        var dialogs = new FakeDialogs { QuestionAnswer = true };
        var h = new Harness(dialogs, autosave: Store(temp.Path));

        await h.ViewModel.OfferRecoveryAsync();

        Assert.Contains("Lost masterpiece", Assert.Single(dialogs.Questions));
        Assert.Equal("Lost masterpiece", h.ViewModel.Song.Name);
        Assert.Equal(101, h.ViewModel.Song.Tempo);
        Assert.True(h.ViewModel.HasUnsavedChanges);
        Assert.Empty(Store(temp.Path).FindAbandoned());   // the old file is gone (it's this session's work now)
    }

    [AvaloniaFact]
    public async Task A_restored_song_saves_back_to_its_original_file()
    {
        using var temp = new TempFolder();
        var original = new MemorySongFile("Lost masterpiece.badbox", localPath: @"C:\Music\Lost masterpiece.badbox");
        CrashWith(temp, LostSong(), original.LocalPath);
        var dialogs = new FakeDialogs { QuestionAnswer = true };
        dialogs.FilesByPath[original.LocalPath!] = original;
        var h = new Harness(dialogs, autosave: Store(temp.Path));

        await h.ViewModel.OfferRecoveryAsync();
        await h.ViewModel.SaveSongAsync();

        Assert.Equal(0, dialogs.SavePickerShown);
        Assert.Equal("Lost masterpiece", SongSerializer.FromJson(original.Text).Name);
    }

    [AvaloniaFact]
    public async Task Delete_it_discards_the_autosave_and_keeps_the_current_song()
    {
        using var temp = new TempFolder();
        CrashWith(temp, LostSong());
        var h = new Harness(new FakeDialogs { QuestionAnswer = false }, autosave: Store(temp.Path));

        await h.ViewModel.OfferRecoveryAsync();

        Assert.Equal("First Light", h.ViewModel.Song.Name);
        Assert.Empty(Store(temp.Path).FindAbandoned());
    }

    [AvaloniaFact]
    public async Task Closing_the_question_keeps_the_autosave_for_next_time()
    {
        using var temp = new TempFolder();
        CrashWith(temp, LostSong());
        var h = new Harness(new FakeDialogs { QuestionAnswer = null }, autosave: Store(temp.Path));

        await h.ViewModel.OfferRecoveryAsync();

        Assert.Single(Store(temp.Path).FindAbandoned());
    }

    [AvaloniaFact]
    public async Task Nothing_to_recover_asks_nothing()
    {
        using var temp = new TempFolder();
        var dialogs = new FakeDialogs();
        var h = new Harness(dialogs, autosave: Store(temp.Path));

        await h.ViewModel.OfferRecoveryAsync();

        Assert.Empty(dialogs.Questions);
    }
}

public class RecentFilesTests
{
    [Fact]
    public void Newest_first_without_duplicates_and_limited()
    {
        using var temp = new TempFolder();
        var recent = new RecentFiles(Path.Combine(temp.Path, "recent.json"));

        for (int i = 0; i < 12; i++)
            recent.Add($@"C:\Songs\song{i}.badbox");
        recent.Add(@"C:\Songs\song5.badbox");

        var list = recent.List();
        Assert.Equal(RecentFiles.MaxEntries, list.Count);
        Assert.Equal(@"C:\Songs\song5.badbox", list[0]);
        Assert.Single(list, p => p.EndsWith("song5.badbox"));
    }

    [Fact]
    public void A_damaged_settings_file_means_an_empty_list()
    {
        using var temp = new TempFolder();
        Directory.CreateDirectory(temp.Path);
        File.WriteAllText(Path.Combine(temp.Path, "recent.json"), "not json");

        Assert.Empty(new RecentFiles(Path.Combine(temp.Path, "recent.json")).List());
    }

    [AvaloniaFact]
    public async Task Opening_and_saving_add_to_the_list_and_missing_files_drop_off()
    {
        using var temp = new TempFolder();
        var recent = new RecentFiles(Path.Combine(temp.Path, "recent.json"));
        var song = new MemorySongFile("A.badbox", System.Text.Encoding.UTF8.GetBytes(SongSerializer.ToJson(DemoSong.Create())), @"C:\A.badbox");
        var dialogs = new FakeDialogs { FileToOpen = song };
        dialogs.FilesByPath[@"C:\A.badbox"] = song;
        var h = new Harness(dialogs, recent: recent);

        h.ViewModel.OpenSongCommand.Execute(null);
        Assert.Equal([@"C:\A.badbox"], recent.List());

        recent.Add(@"C:\Gone.badbox");
        await h.ViewModel.OpenRecentAsync(@"C:\Gone.badbox");
        Assert.Equal([@"C:\A.badbox"], recent.List());
        Assert.Contains("Can't find", h.ViewModel.StatusText);
    }
}
