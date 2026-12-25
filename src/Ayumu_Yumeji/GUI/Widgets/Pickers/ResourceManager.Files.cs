using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ResourceManager
{
    private void Import(Game game, Workspace work)
    {
        if (work.ReadOnly) return;
        string spec = Resources.Importable(_folder, game.Runtime.Targets);
        string kind = _folder.Kind switch { ResourceKind.Picture => "Picture", ResourceKind.Music => "Music", ResourceKind.Sound => "Sound", _ => "Movie" };
        if (!NativeDialogs.PickFile(_importFrom, $"{kind} files ({spec.Replace(";", ", ")})", spec, out string path)) return;
        _importFrom = Path.GetDirectoryName(path) ?? "";
        string file = OnDisk.Composed(Path.GetFileName(path)), name = Path.GetFileNameWithoutExtension(file);
        Importing(file, () =>
        {
            if (!_folder.IsPicture)
            {
                if (!Resources.Counts(_folder.Kind, path))
                {
                    Tell($"{file} was not imported: {_folder.Name} only takes {spec.Replace("*", "").Replace(";", ", ")} files.");
                    return;
                }
                var (folder, keep, keepDeleted) = (_folder, work.Settings.SaveBackups, work.Settings.KeepDeleted);
                Replacing(game, work, name, replace => Resources.ImportFile(game, folder, path, replace, keep, keepDeleted), file);
                return;
            }
            if (Resources.Prepare(File.ReadAllBytes(path), file, _folder, game.Runtime.Targets, out string error) is not { } prepared)
            {
                Tell(error);
                return;
            }
            (_prepared, _importName, _importFile, _transparent) = (prepared, name, file, prepared.Transparent);
            _zoom = Math.Clamp((int)MathF.Min(Em(36f) / prepared.Picture.Width, Em(17f) / prepared.Picture.Height), 1, 16);
            Recolor();
            _openColor = true;
        });
    }

    private void Tell(string message) => (_message, _openMessage) = (message, true);

    private void Importing(string file, Action import)
    {
        try { import(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Tell($"Could not import {file}: {ex.Message}"); }
    }

    private void Replacing(Game game, Workspace work, string name, Action<bool> write, string file)
    {
        var old = Resources.Existing(game, _folder, name);
        if (old.Count == 0)
        {
            Run(game, work, write, replace: false, file);
            return;
        }
        _replace = $"{Path.GetFileName(old[0])} already exists in {_folder.Name}. Replace it?";
        _replaceWith = () => Run(game, work, write, replace: true, file);
        _openReplace = true;
    }

    private void Run(Game game, Workspace work, Action<bool> write, bool replace, string file) => Importing(file, () =>
    {
        work.StopSounds();
        write(replace);
        Refresh(game);
        if (_entries.Find(e => !e.Rtp && OnDisk.NameOf(e.File).Equals(OnDisk.NameOf(file), StringComparison.OrdinalIgnoreCase)) is { } added)
        {
            (_picked, _reveal) = (added.File, true);
            if (!ListFilter.Matches(_filter.Text.Trim(), added.File)) _filter.Reset();
        }
        work.Log.Log($"Imported {file} into {_folder.Name}.");
    });

    private void Accept(Game game, Workspace work)
    {
        var prepared = _prepared!;
        _shown?.Release();
        (_prepared, _shown) = (null, null);
        bool xyz = _xyz;
        if (Resources.Encode(prepared.Picture, _transparent, xyz) is not { } bytes)
        {
            Tell($"Could not import {_importFile}: the image has more than 256 colors.");
            return;
        }
        var (folder, name, keep, keepDeleted) = (_folder, _importName, work.Settings.SaveBackups, work.Settings.KeepDeleted);
        Importing(_importFile, () => Replacing(game, work, name, replace => Resources.ImportPicture(game, folder, name, bytes, xyz, replace, keep, keepDeleted), _importFile));
    }

    private void Export(Resources.Entry entry)
    {
        if (!NativeDialogs.SaveAnyFile(_exportTo, entry.File, out string path)) return;
        _exportTo = Path.GetDirectoryName(path) ?? "";
        try { SafeWrite.Copy(entry.Path, path, overwrite: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Tell($"Could not export {entry.File}: {ex.Message}");
        }
    }
}
