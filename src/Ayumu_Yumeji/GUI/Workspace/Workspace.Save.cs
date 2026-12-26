using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Workspace
{
    private Task _saving = Task.CompletedTask;

    public void SaveBeside(string what, Action save) => _saving = Task.WhenAll(_saving, Task.Run(() =>
    {
        try { save(); }
        catch (Exception ex) { Log.LogError($"Could not save {what}: {ex.Message}"); }
    }));

    public void FinishSaving()
    {
        _saving.Wait();
        SafeWrite.StopGathering();
    }

    public void OpenSave(string path)
    {
        path = Path.GetFullPath(path);
        if (Game == null || ReadSave(path) is not { } save) return;
        Save = save;
        Settings.SaveFile = path;
        SaveVersion++;
        Log.Log($"Opened {LogColor.White(Path.GetFileName(path))}: {Term(save.HeroName, "actors.name")} level {save.HeroLevel}, " +
                $"{Words.Counted(save.Switches.Count(on => on), "switch")} on, on map {save.MapId:0000} at ({save.X}, {save.Y}).");
    }

    private SaveFile? ReadSave(string path)
    {
        try { return SaveFile.Load(path, Game!.Encoding); }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            Log.LogError($"Could not open {Path.GetFileName(path)}: {ex.Message}");
            return null;
        }
    }

    public void CloseSave()
    {
        Save = null;
        SaveVersion++;
    }

    public void SaveDatabase(bool force = false)
    {
        if (Game is not { Database: { Dirty: true } database }) return;
        TrySave($"save {database.File.Name}", force, () =>
        {
            LogSaved(database.File.Path, database.Save(Settings.SaveBackups, force));
            GameChanged();
            Reindex([]);
        }, () =>
        {
            if (ReferenceEquals(Game?.Database, database)) SaveDatabase(force: true);
        });
    }

    public void WriteSave(string? path = null, bool force = false)
    {
        if (Save is not { } save) return;
        path ??= save.File.Path;
        TrySave($"save {Path.GetFileName(path)}", force, () =>
        {
            if (ReadOnly) throw new ReadOnlyGameException();
            LogSaved(path, save.Write(path, Settings.SaveBackups, force));
            Settings.SaveFile = path;
            SaveVersion++;
        }, () =>
        {
            if (ReferenceEquals(Save, save)) WriteSave(path, force: true);
        });
    }
}
