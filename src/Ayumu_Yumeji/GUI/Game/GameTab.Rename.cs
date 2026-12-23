using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class GameTab
{
    private string _renameFolder = "", _renameTitle = "", _renamePath = "", _renameProblem = "", _renameFailed = "";
    private bool _openRename;

    private static string FolderName(string folder) => Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));

    private void AskRename(Game game) =>
        (_renameFolder, _renameTitle, _renameFailed, _openRename) = (FolderName(game.Folder), game.Title, "", true);

    private void CheckRename(Game game)
    {
        string name = _renameFolder.Trim(), title = _renameTitle.Trim();
        string parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(game.Folder)) ?? "";
        bool renamed = name != FolderName(game.Folder);
        _renamePath = name.Length == 0 || parent.Length == 0 ? game.Folder : Path.Combine(parent, name);
        bool taken = renamed && !string.Equals(name, FolderName(game.Folder), StringComparison.OrdinalIgnoreCase) &&
                     (Directory.Exists(_renamePath) || File.Exists(_renamePath));
        _renameProblem = name.Length == 0 ? "The folder needs a name."
            : name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.') ? "A folder name can't contain \\ / : * ? \" < > | or end with a period."
            : renamed && parent.Length == 0 ? "The game is at the root of a drive, so there is no folder to rename."
            : taken ? "A folder or file with that name already exists."
            : title.Length == 0 ? "The game needs a title."
            : game.Encoding.GetString(game.Encoding.GetBytes(title)) != title ? $"The title has characters that the game's code page ({game.Encoding.CodePage}) can't store."
            : "";
    }

    private void DrawRename()
    {
        if (work.Game is not { } game) return;
        bool appearing = OpenAsked("Change name", ref _openRename);
        if (appearing) CheckRename(game);
        if (!BeginDialog("Change name")) return;
        float label = LabelWidth("Folder name", "Game title"), field = Em(30f);
        bool edited = false;

        FormLabel("Folder name", label);
        ImGui.SetNextItemWidth(field);
        if (appearing) ImGui.SetKeyboardFocusHere();
        edited |= Input("##rename_folder", ref _renameFolder);

        FormLabel("Game title", label);
        ImGui.SetNextItemWidth(field);
        edited |= Input("##rename_title", ref _renameTitle);
        if (edited)
        {
            _renameFailed = "";
            CheckRename(game);
        }

        ImGui.Spacing();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + label + field);
        if (_renameProblem.Length > 0) ColoredText(Yellow, _renameProblem);
        else if (_renameFailed.Length > 0) ColoredText(Red, _renameFailed);
        else ColoredText(Gray, _renamePath);
        ImGui.PopTextWrapPos();
        if (DialogButtons(ready: _renameProblem.Length == 0)) Rename(game, _renameFolder.Trim(), _renameTitle.Trim());
        ImGui.EndPopup();
    }

    private void Rename(Game game, string name, string title)
    {
        if (work.ReadOnly) return;
        if (title != game.Title)
        {
            try
            {
                game.SetTitle(title, work.Settings.SaveBackups);
                work.WriteTree(game);
                work.Log.Log($"Changed the game's title to {title}.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                work.Log.LogError($"Could not write the title to RPG_RT.ini: {ex.Message}");
                (_renameFailed, _openRename) = ($"Could not save the title: {ex.Message}{(ex is FileChangedException ? " Try again." : "")}", true);
                return;
            }
        }
        if (name != FolderName(game.Folder)) work.Guard(() => MoveGame(game, name));
    }

    private void MoveGame(Game game, string name)
    {
        if (!ReferenceEquals(work.Game, game)) return;
        string from = game.Folder, to = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(from)) ?? "", name);
        string? save = work.Save?.File.Path;
        work.WriteTree(game);
        work.CloseGame();
        Exception? failed = null;
        try
        {
            if (Under(Environment.CurrentDirectory, from)) Environment.CurrentDirectory = DataFolder.Path;
            MoveFolder(from, to);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed = ex;
        }

        var settings = work.Settings;
        if (failed == null)
        {
            settings.RecentGames.RemoveAll(recent => string.Equals(recent, from, StringComparison.OrdinalIgnoreCase));
            settings.GameFolder = to;
            try { GameIdentity.Moved(DataFolder.Path, from, to); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { work.Log.LogWarning($"Could not note where the game is now: {ex.Message}"); }
            work.Log.Log($"Renamed the game folder to {to}.");
        }
        else
        {
            work.Log.LogError($"Could not rename {from} to {name}: {failed.Message}");
            bool inUse = (failed.HResult & 0xFFFF) is 5 or 32;
            _renameFailed = inUse ? "Could not rename the folder: it or a file in it is open in another program." : $"Could not rename the folder: {failed.Message}";
            _openRename = true;
        }
        string now = failed == null ? to : from;
        _folder = now;
        if (!work.OpenGame(now) || save == null || !Under(save, from)) return;
        string moved = Path.Combine(now, Path.GetRelativePath(from, save));
        if (File.Exists(moved)) work.OpenSave(moved);
    }

    private static bool Under(string path, string folder)
    {
        string inside = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), outer = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        return inside.StartsWith(outer, StringComparison.OrdinalIgnoreCase) &&
               (inside.Length == outer.Length || inside[outer.Length] is '\\' or '/');
    }

    private static void MoveFolder(string from, string to)
    {
        for (int tries = 0; ; tries++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (IOException) when (tries < 5)
            {
                Thread.Sleep(60);
            }
        }
    }
}
