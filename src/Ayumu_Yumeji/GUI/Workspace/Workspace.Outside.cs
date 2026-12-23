using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Workspace
{
    public Func<int, Map?>? MapInMemory;

    public readonly Queue<(FileChangedException Change, Action Overwrite, bool Backed)> Changed = new();
    private readonly Dictionary<string, (FileStamp Stamp, bool Dirty)> _told = new(StringComparer.OrdinalIgnoreCase);

    private void AskOverwrite(FileChangedException changed, Action overwrite, bool backed = true)
    {
        Log.LogWarning($"{changed.Message} It wasn't saved.");
        foreach (var (waiting, _, _) in Changed)
            if (string.Equals(waiting.FilePath, changed.FilePath, StringComparison.OrdinalIgnoreCase)) return;
        Changed.Enqueue((changed, overwrite, backed));
    }

    public bool TrySave(string what, bool force, Action save, Action again, bool backed = true)
    {
        try
        {
            save();
            return true;
        }
        catch (FileChangedException ex) when (!force)
        {
            AskOverwrite(ex, again, backed);
        }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            Log.LogError($"Could not {what}: {ex.Message}");
        }
        return false;
    }

    public bool Looking { get; private set; }

    public bool ChangedOutside(StoredFile file, FileStamp now, bool dirty)
    {
        if (now == file.Stamp || (_told.TryGetValue(file.Path, out var told) && told == (now, dirty))) return false;
        _told[file.Path] = (now, dirty);
        if (now.Exists && !dirty) return true;
        Log.LogWarning(now.Exists ? $"{file.Name} was changed by another program, and it has unsaved changes here. Saving it will ask whether to save over the other program's version."
                                  : $"{file.Name} was deleted by another program.");
        return false;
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

    public void LogSaved(string path, string? backup) =>
        Log.Log($"Saved {Path.GetFileName(path)}" + (backup != null ? $"; the old file is kept as {Path.GetFileName(backup)}." : "."));

    public void LogReloaded(string path) => Log.Log($"{Path.GetFileName(path)} was changed by another program, so it was reloaded.");

    private void FollowOutside(Game game)
    {
        var (db, tree) = (game.Database, game.Tree);
        bool read = ChangedOutside(db.File, db.File.Now, db.Dirty) && Reloaded(game, game.ReloadDatabase, db.File.Path);
        read |= ChangedOutside(tree.File, tree.File.Now, tree.Dirty) && Reloaded(game, game.ReloadTree, tree.File.Path);
        if (read) Reindex([]);
        if (Translation is { } language) FollowTranslation(language);
        if (Save is not { } save || !ChangedOutside(save.File, save.File.Now, save.Dirty) || ReadSave(save.File.Path) is not { } fresh) return;
        Save = fresh;
        SaveVersion++;
        LogReloaded(save.File.Path);
    }

    public void FollowTranslation(Translation language)
    {
        var loaded = language.Loaded();
        if (loaded.Count == 0) return;
        var stamps = language.Stamps();
        bool reread = false;
        foreach (var (name, po) in loaded)
        {
            var now = stamps.GetValueOrDefault(name, FileStamp.None);
            if (po == null ? !now.Exists : now == po.File.Stamp || !ChangedOutside(po.File, now, po.Dirty)) continue;
            language.Reread(name);
            LogReloaded(po?.File.Path ?? language.PathOf(name));
            reread = true;
        }
        if (reread) TranslationVersion++;
    }

    private bool Reloaded(Game game, Action read, string path)
    {
        if (!ReadAgain(game, read, path)) return false;
        LogReloaded(path);
        return true;
    }

    private bool ReadAgain(Game game, Action read, string path)
    {
        try
        {
            read();
            MakeText(game);
            GameVersion++;
            return true;
        }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            Log.LogError($"Could not read {Path.GetFileName(path)} again: {ex.Message}");
            return false;
        }
    }
}
