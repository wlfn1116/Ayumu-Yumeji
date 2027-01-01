using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class OwnChanges(Game game, GameData data, Logger log)
{
    private const int LookEveryMs = 2000;
    public const string CouldNotSave = "Could not save the list of your changes: ";

    private readonly Background<Look> _looking = new();
    private (int Files, string Collaborator)? _seen;
    private DeltaMetadata? _unwritten;
    private long _lookedAt;
    private bool _unreadable;
    private bool _couldSave = !game.ReadOnly;

    private sealed record Look(DeltaMetadata? Changes, string NotSaved);

    public Game Game => game;
    public DeltaMetadata? Listed { get; private set; }
    public string Problem { get; private set; } = "";
    public string NotSaved { get; private set; } = "";

    public (Game Under, Game Over) Halves() =>
        (Game.Open(game.Folder, game.CodePage, readOnly: true), Game.Open(game.Folder, game.CodePage, readOnly: true, [game.Delta!]));

    public void Frame()
    {
        TakeLook();
        long now = Environment.TickCount64;
        if (_looking.Running || now - _lookedAt < LookEveryMs) return;
        _lookedAt = now;
        bool write = CouldSave();
        _looking.Start((cancel, _) => List(write, cancel));
    }

    public void SaveAgain()
    {
        if (NotSaved.Length == 0) return;
        _looking.Wait();
        TakeLook();
        NotSaved = Save(CancellationToken.None);
    }

    public void LeaveUnsaved()
    {
        if (NotSaved.Length == 0) return;
        _looking.Wait();
        TakeLook();
        (_unwritten, NotSaved) = (null, "");
    }

    public void Cancel() => _looking.Cancel();

    public Task Finish() => !CouldSave() ? Task.CompletedTask : Task.Run(() =>
    {
        _looking.Wait();
        try { List(write: true, CancellationToken.None); }
        catch (Exception ex) { Tell(ex); }
    });

    private bool CouldSave()
    {
        bool before = _couldSave;
        _couldSave = !game.ReadOnly;
        return before || _couldSave;
    }

    private void TakeLook()
    {
        if (!_looking.TryTake(out var look, out var failed)) return;
        bool passing = failed is IOException or UnauthorizedAccessException && !_unreadable;
        _unreadable = failed is IOException or UnauthorizedAccessException;
        if (failed != null && !passing) Tell(failed);
        else if (look is { Changes: { } listed }) (Listed, Problem) = (listed, "");
        if (look != null) NotSaved = look.NotSaved;
    }

    private void Tell(Exception failed)
    {
        string problem = failed is DirectoryNotFoundException ? $"The {Words.Delta} folder {game.Delta} is missing." : $"Could not read the {Words.Delta} folder: {failed.Message}";
        if (problem != Problem) log.LogError(problem);
        (Listed, Problem) = (null, problem);
    }

    private Look List(bool write, CancellationToken cancel)
    {
        string delta = game.Delta!, collaborator = data.Collaborator;
        DeltaMetadata? listed = null, before = _unwritten;
        try
        {
            var files = new HashCode();
            foreach (string file in DeltaFolder.Files(delta)) files.Add((file, FileStamp.Of(OnDisk.Place(delta, file)), FileStamp.Of(OnDisk.Place(game.Folder, file))));
            var now = (files.ToHashCode(), collaborator);
            if (now != _seen)
            {
                bool decided = collaborator.Length > 0 || _seen is { Collaborator.Length: > 0 };
                (_seen, _unwritten) = (now, null);
                var (under, over) = Halves();
                listed = _unwritten = DeltaFolder.Describe(under, over, decided ? collaborator : null, before, cancel);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (_seen, _unwritten) = (null, before);
            throw;
        }
        string notSaved = write ? Save(cancel) : "";
        if (notSaved.Length > 0 && notSaved != NotSaved) log.LogWarning(notSaved);
        return new Look(listed, notSaved);
    }

    private string Save(CancellationToken cancel)
    {
        if (_unwritten == null) return "";
        try { DeltaFolder.Write(game.Delta!, _unwritten, cancel); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return CouldNotSave + ex.Message; }
        _unwritten = null;
        return "";
    }
}
