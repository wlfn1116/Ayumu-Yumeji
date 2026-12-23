using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class GameData
{
    public ProjectData? Shared { get; private set; }
    public string? SharedAt { get; private set; }

    public bool SharedLocked => Shared != null && _game is { ReadOnly: true };

    public void Use(Game game)
    {
        _game = game;
        Reread(game);
        _marksWritten = _marksSeen = Marks.NotesVersion;
    }

    private void Reread(Game game)
    {
        (Shared, SharedAt) = (ProjectFile.Read(game), ProjectFile.Found(game));
        if (Shared is { } data) Marks.Replace(data.Notes, data.DebugRooms);
    }

    private void Update(Func<ProjectData, ProjectData> change)
    {
        if (Shared is not { } data || _game is not { ReadOnly: false } game) return;
        Shared = ProjectFile.Change(game, was => change(was ?? data));
        SharedAt = ProjectFile.Target(game);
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
            KeepRanges(data.Ranges);
            _writes.Put(NotesFile, Marks.NotesText());
            if (!_writes.Finish()) throw new IOException("They couldn't be saved on this computer.");
        }
        ProjectFile.Remove(game, keepDeleted || Shared == null);
        Reread(game);
    }
}
