using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class GameData
{
    public ProjectData? Shared { get; private set; }
    public string? SharedAt { get; private set; }
    private ExplorerMarks? _sharedMarks;

    public bool SharedLocked => Shared != null && _game is { ReadOnly: true };

    public void Use(Game game)
    {
        _game = game;
        game.MapMade = Forget;
        Reread(game);
        _marksWritten = _marksSeen = Marks.NotesVersion;
    }

    private void Reread(Game game)
    {
        (Shared, SharedAt) = (ProjectFile.Read(game), ProjectFile.Found(game));
        if (Shared is { } data) TakeIn(data);
    }

    private void TakeIn(ProjectData data)
    {
        var now = new ExplorerMarks();
        now.Replace(data.Notes, data.DebugRooms);
        if (_sharedMarks is { } was) Marks.TakeIn(was, now);
        else UseInstead(now);
        _sharedMarks = now;
    }

    private void UseInstead(ExplorerMarks shared)
    {
        bool own = _notesKept.Length > 0 && !_notesKept.EndsWith(SharedLine, StringComparison.Ordinal);
        if (own && (Marks.Notes.Any(note => shared.Note(note.Key) != note.Value) || Marks.DebugRooms.Any(map => !shared.IsDebugRoom(map))))
        {
            string copy = Enumerable.Range(1, int.MaxValue).Select(n => Path.Combine(Explorer, n == 1 ? "notes.own.txt" : $"notes.own.{n}.txt")).First(name => !File.Exists(name));
            own = OwnFile.TryCopy(NotesFile, copy);
            if (own) Logger.Current.LogWarning($"The map notes and debug rooms in {Path.GetFileName(SharedAt)} are used now. Your own are kept in {copy}.");
        }
        Marks.Replace(shared.Notes, shared.DebugRooms);
        if (own) PutNotes();
    }

    private void Update(Func<ProjectData, ProjectData> change)
    {
        if (Shared is not { } data || _game is not { ReadOnly: false } game) return;
        Shared = ProjectFile.Change(game, was =>
        {
            TakeIn(was ?? data);
            return change(was ?? data);
        });
        SharedAt = ProjectFile.Target(game);
        TakeIn(Shared);
    }

    public void Share()
    {
        if (_game is not { } game) return;
        ProjectFile.Change(game, was => was ?? new ProjectData(_ranges, [.. Marks.DebugRooms.Order()], new(Marks.Notes), _runsOn));
        Reread(game);
    }

    public void Unshare(bool keepDeleted)
    {
        if (_game is not { } game) return;
        if (Shared is { } data)
        {
            if (data.Players is { } players) KeepRunsOn(players);
            KeepRanges([.. data.Ranges, .. _ranges.Where(own => !data.Ranges.Exists(range => range.Name == own.Name))]);
            _writes.Put(NotesFile, _notesKept = Marks.NotesText());
            if (!_writes.Finish()) throw new IOException("They couldn't be saved on this computer.");
        }
        ProjectFile.Remove(game, keepDeleted || Shared == null);
        (_sharedMarks, _marksNotShared) = (null, false);
        Reread(game);
    }
}
