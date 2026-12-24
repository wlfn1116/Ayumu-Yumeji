using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class TranslationEdits(Workspace work)
{
    private readonly HashSet<(Translation Language, PoFile File)> _edited = [];

    public int Unsaved
    {
        get
        {
            _edited.RemoveWhere(static edited => !edited.File.Dirty);
            return _edited.Count;
        }
    }

    private IEnumerable<PoFile> Dirty => _edited.Select(edited => edited.File).Where(file => file.Dirty);

    public IEnumerable<string> Files
    {
        get
        {
            string root = work.Game?.Folder ?? "";
            return Dirty.Select(file => root.Length > 0 ? Path.GetRelativePath(root, file.File.Path) : file.File.Path).Order(StringComparer.OrdinalIgnoreCase);
        }
    }

    public void Edited(Translation language, PoFile file)
    {
        _edited.Add((language, file));
        file.Forget();
        work.TranslationChanged();
    }

    public void Save(PoFile file, bool force = false)
    {
        if (work.ReadOnly) return;
        work.TrySave($"save {file.File.Name}", force, () =>
        {
            file.Save(force);
            work.Log.Log($"Saved {file.File.Name}: {file.Done} of {file.Wanted} entries translated.");
            work.TranslationChanged();
        }, () =>
        {
            if (Dirty.Contains(file)) Save(file, force: true);
        }, backed: false);
    }

    public void SaveAll()
    {
        foreach (var file in Dirty.ToList()) Save(file);
    }

    public void Discard(PoFile? only = null)
    {
        foreach (var (language, file) in _edited)
            if (only == null || file == only) language.Reread(file.File.Name);
        _edited.RemoveWhere(edited => only == null || edited.File == only);
        work.TranslationChanged();
    }
}
