using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class OwnChanges(Game game, GameData data, Logger log)
{
    private const int LookEveryMs = 2000;

    private readonly Background<Look> _looking = new();
    private (int Files, string Collaborator)? _seen;
    private DeltaMetadata? _unwritten;
    private long _lookedAt;
    private bool _unreadable;
    private bool _couldSave = !game.ReadOnly;

    private sealed record Look(DeltaMetadata? Changes);

    public Game Game => game;
    public DeltaMetadata? Listed { get; private set; }
    public string Problem { get; private set; } = "";

    public (Game Under, Game Over) Halves() =>
        (Game.Open(game.Folder, game.CodePage, readOnly: true), Game.Open(game.Folder, game.CodePage, readOnly: true, [game.Delta!]));

    public void Frame()
    {
        if (_looking.TryTake(out var look, out var failed)) Take(look?.Changes, failed);
        long now = Environment.TickCount64;
        if (_looking.Running || now - _lookedAt < LookEveryMs) return;
        _lookedAt = now;
        bool write = CouldSave();
        _looking.Start((cancel, _) => new Look(List(write, cancel)));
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

    private void Take(DeltaMetadata? listed, Exception? failed)
    {
        bool passing = failed is IOException or UnauthorizedAccessException && !_unreadable;
        _unreadable = failed is IOException or UnauthorizedAccessException;
        if (failed != null && !passing) Tell(failed);
        else if (listed != null) (Listed, Problem) = (listed, "");
    }

    private void Tell(Exception failed)
    {
        string problem = failed is DirectoryNotFoundException ? $"The {Words.Delta} folder {game.Delta} is missing." : $"Could not read the {Words.Delta} folder: {failed.Message}";
        if (problem != Problem) log.LogError(problem);
        (Listed, Problem) = (null, problem);
    }

    private DeltaMetadata? List(bool write, CancellationToken cancel)
    {
        string delta = game.Delta!, collaborator = data.Collaborator;
        DeltaMetadata? listed = null;
        try
        {
            var files = new HashCode();
            foreach (string file in DeltaFolder.Files(delta)) files.Add((file, FileStamp.Of(OnDisk.Place(delta, file))));
            var now = (files.ToHashCode(), collaborator);
            if (now != _seen)
            {
                bool decided = collaborator.Length > 0 || _seen is { Collaborator.Length: > 0 };
                (_seen, _unwritten) = (now, null);
                var (under, over) = Halves();
                listed = _unwritten = DeltaFolder.Describe(under, over, decided ? collaborator : null, cancel);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _seen = null;
            throw;
        }
        if (write && _unwritten != null)
            try
            {
                DeltaFolder.Write(delta, _unwritten, cancel);
                _unwritten = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (listed != null) log.LogWarning($"Could not save the list of your changes: {ex.Message}");
            }
        return listed;
    }
}
