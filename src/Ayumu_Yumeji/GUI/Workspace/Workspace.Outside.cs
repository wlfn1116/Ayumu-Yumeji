using System.Text;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Workspace
{
    public Func<int, Map?>? MapInMemory;

    public readonly Queue<(FileChangedException Change, Action Overwrite, bool Backed)> Changed = new();
    private readonly Dictionary<string, (FileStamp Stamp, bool Dirty)> _told = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _unread = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Rune> _unstorable = [];
    private List<string>? _saveProblems;

    private void AskOverwrite(FileChangedException changed, Action overwrite, bool backed = true)
    {
        Log.LogWarning($"{changed.Message} It wasn't saved.");
        foreach (var (waiting, _, _) in Changed)
            if (string.Equals(waiting.FilePath, changed.FilePath, StringComparison.OrdinalIgnoreCase)) return;
        Changed.Enqueue((changed, overwrite, backed && KeepsBackups(changed.FilePath)));
    }

    public bool KeepsBackups(string path) => Settings.SaveBackups > 0 && !(Game?.Delta is { } patch && OnDisk.Within(path, patch));

    public string? MapProblem { get; set; }

    public bool ShownElsewhere(string message) =>
        message == PlayProblem || message == MapProblem || Changed.Any(asked => message.StartsWith(asked.Change.Message, StringComparison.Ordinal));

    public bool TrySave(string what, bool force, Action save, Action again, bool backed = true)
    {
        string failed = $"Could not {what}: ";
        try
        {
            save();
            Solved(failed);
            return true;
        }
        catch (FileChangedException ex) when (!force)
        {
            AskOverwrite(ex, again, backed);
        }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            string problem = failed + FileNotSavedException.Reason(ex, failed);
            _saveProblems?.Add(problem);
            Log.LogError(problem);
        }
        return false;
    }

    public List<string> ProblemsOf(Action saving)
    {
        var problems = _saveProblems = [];
        saving();
        _saveProblems = null;
        return problems;
    }

    public T? TryRead<T>(string what, Func<T?> read, string? toldOnceFor = null) where T : class
    {
        string failed = $"Could not read {what}: ";
        try
        {
            var result = read();
            if (toldOnceFor != null) _unread.Remove(toldOnceFor);
            Solved(failed);
            return result;
        }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            if (toldOnceFor == null || _unread.Add(toldOnceFor)) Log.LogError(failed + ex.Message);
            return null;
        }
    }

    public bool Looking { get; private set; }

    public bool ChangedOutside(StoredFile file, FileStamp now, bool dirty)
    {
        if (now == file.Stamp)
        {
            if (_told.Remove(file.Path)) Solved($"{file.Name} ");
            return false;
        }
        bool again = now.Exists && !dirty && _unread.Contains(file.Path);
        if (!again && _told.TryGetValue(file.Path, out var told) && told == (now, dirty)) return false;
        _told[file.Path] = (now, dirty);
        if (now.Exists && !dirty) return true;
        Log.LogWarning(now.Exists ? $"{file.Name} was changed by another program, and it has unsaved changes here. Saving it will ask whether to save over the other program's version."
                                  : Directory.Exists(Path.GetDirectoryName(file.Path)) ? $"{file.Name} was deleted by another program."
                                  : $"{file.Name} can't be reached right now.");
        return false;
    }

    public T? ReadChanged<T>(StoredFile file, FileStamp now, bool dirty, Func<T?> read) where T : class
    {
        if (!ChangedOutside(file, now, dirty) || TryRead(file.Stamp.Exists ? $"{file.Name} again" : file.Name, read, toldOnceFor: file.Path) is not { } fresh) return null;
        Log.Log($"{file.Name} was changed by another program, so it was reloaded.");
        return fresh;
    }

    public string Stored(string typed)
    {
        var encoding = Game!.Encoding;
        string stored = Transcode.Stored(typed, encoding);
        if (stored == typed) return typed;
        Rune[] unstorable = [.. typed.EnumerateRunes().Where(letter => !Transcode.Fits(letter.ToString(), encoding) && _unstorable.Add(letter))];
        if (unstorable.Length > 0)
            Log.LogWarning($"The game's code page ({encoding.CodePage}) can't store {Words.Listed(unstorable.Select(letter => letter.ToString()))}. " +
                           (unstorable.Length == 1 ? "It becomes a similar letter or a question mark." : "They become similar letters or question marks."));
        return stored;
    }

    public void LogPasted(string what, ICollection<string> lost, IReadOnlyList<string> lacks)
    {
        if (lost.Count > 0) Log.LogWarning($"Some pasted text can't be written in this game's code page: {string.Join(", ", lost.Distinct().Take(8))}.");
        if (lacks.Count == 0) return;
        Log.LogWarning($"The pasted {what} {(what.EndsWith('s') ? "use" : "uses")} {Words.Listed(lacks, 12)}, which this game doesn't have.");
    }

    public T Unpacked<T>(Game game, string what, Func<Game, ICollection<string>, ICollection<string>, T> read, out List<string> lost, out List<string> lacks)
    {
        (lost, lacks) = ([], []);
        var content = read(game, lost, lacks);
        if (content is null) Log.LogError($"The copied {what} can't be read, so nothing was pasted.");
        return content;
    }

    public void LogSaved(string path, string? backup)
    {
        string saved = $"Saved {Path.GetFileName(path)}", folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if (backup == null) Log.Log($"{saved}.");
        else if (SafeWrite.StayedBeside(path, backup))
            Log.LogWarning($"{saved}; the old file is kept next to it as {Path.GetFileName(backup)}, because the backup folder can't be used.");
        else Log.Log($"{saved}; the old file is kept as {(OnDisk.Within(backup, folder) ? Path.GetRelativePath(folder, backup) : backup)}.");
    }

    private void FollowOutside(Game game)
    {
        Data.Follow();
        if (game.Players != Data.RunsOn)
        {
            game.Players = Data.RunsOn;
            GameChanged();
        }
        var (db, tree) = (game.Database, game.Tree);
        bool read = ReadChanged(db.File, db.File.Now, db.Dirty, () => ReadAgain(game, game.ReloadDatabase)) != null;
        read |= ReadChanged(tree.File, tree.File.Now, tree.Dirty, () => ReadAgain(game, game.ReloadTree)) != null;
        read |= game.FindArrivedMaps();
        if (read) Reindex([]);
        if (Translation is { } language) FollowTranslation(language);
        if (Save is not { } save || ReadChanged(save.File, save.File.Now, save.Dirty, () => SaveFile.Load(save.File.Path, game.Encoding)) is not { } fresh) return;
        Save = fresh;
        SaveVersion++;
    }

    public void FollowTranslation(Translation language)
    {
        bool reread = _unread.Contains(language.Folder);
        if (TryRead($"the translation {language.Code}", language.Stamps, toldOnceFor: language.Folder) is not { } stamps) return;
        foreach (var (name, po) in language.Loaded())
        {
            var now = stamps.GetValueOrDefault(name, FileStamp.None);
            if (po == null ? now.Exists : now != po.File.Stamp)
                reread |= ReadChanged(po?.File ?? new StoredFile(language.PathOf(name), null, FileStamp.None), now, po is { Dirty: true }, () => language.ReadAgain(name)) != null;
        }
        if (reread) TranslationVersion++;
    }

    private Game ReadAgain(Game game, Action read)
    {
        read();
        MakeText(game);
        GameChanged();
        return game;
    }
}
