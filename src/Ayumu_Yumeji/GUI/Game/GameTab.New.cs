using System.Text;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class GameTab
{
    private string _newTitle = "", _newParent = "", _newPath = "";
    private readonly DiskCheck _newCheck = new();
    private int _newCodePage = 1252;
    private bool _openNew, _new2003, _newFromInstall;

    private void AskNewGame()
    {
        (_newTitle, _newParent, _openNew) = ("New game", GamesFolder, true);
        if (work.Game is { } game) (_newCodePage, _new2003) = (game.Encoding.CodePage, game.Database.Is2003);
    }

    private void CheckNewGame()
    {
        string name = SafeFolderName(_newTitle), parent = OnDisk.Typed(_newParent, GamesFolder);
        _newPath = name.Length == 0 || parent.Length == 0 ? "" : Path.Combine(parent, name);
        _newFromInstall = RpgMakerInstall.Folder(_new2003) != null;
    }

    private string NewGameProblem()
    {
        (string title, string path, int page) = (_newTitle.Trim(), _newPath, _newCodePage);
        return _newCheck.Problem($"{page} {title}\n{path}", () =>
            title.Length == 0 ? "The game needs a title."
            : path.Length == 0 ? "Pick where to create the game's folder."
            : !Transcode.Fits(title, Encoding.GetEncoding(page)) ? "The title cannot be written in this text encoding."
            : !Directory.Exists(Path.GetDirectoryName(path)) ? "That folder does not exist."
            : TakenProblem(path));
    }

    private void DrawNewGame()
    {
        var style = ImGui.GetStyle();
        bool appearing = OpenAsked("New game", ref _openNew);
        if (appearing) CheckNewGame();
        if (!BeginDialog("New game")) return;
        float label = LabelWidth("Text encoding", "In folder", "Title", "Engine"), field = Em(30f);
        bool edited = false;

        FormLabel("Title", label);
        ImGui.SetNextItemWidth(field);
        if (appearing) ImGui.SetKeyboardFocusHere();
        edited |= Input("##new_title", ref _newTitle);

        FormLabel("In folder", label);
        ImGui.SetNextItemWidth(field - BrowseWidth - style.ItemInnerSpacing.X);
        edited |= Input("##new_parent", ref _newParent);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        edited |= BrowseButton("new_parent", ref _newParent);

        FormLabel("Text encoding", label);
        var pages = MainWindow.CodePages;
        ImGui.SetNextItemWidth(field);
        if (FittedCombo("##new_codepage", MainWindow.CodePageName(_newCodePage)))
        {
            for (int i = 1; i < pages.Length; i++)
                if (ComboRow(pages[i].Name, pages[i].Page == _newCodePage))
                {
                    _newCodePage = pages[i].Page;
                    edited = true;
                }
            ImGui.EndCombo();
        }

        FormLabel("Engine", label);
        if (ImGui.RadioButton("RPG Maker 2000", !_new2003)) (_new2003, edited) = (false, true);
        ImGui.SameLine(0, OptionGap);
        if (ImGui.RadioButton("RPG Maker 2003", _new2003)) (_new2003, edited) = (true, true);
        if (edited) CheckNewGame();

        ImGui.Spacing();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + label + field);
        string problem = NewGameProblem();
        if (problem.Length > 0) ColoredText(Yellow, problem);
        else ColoredText(Gray, _newPath);
        string engine = _new2003 ? "2003" : "2000";
        ColoredText(Gray, _newFromInstall ? $"Made from the files of RPG Maker {engine}'s New Project."
            : $"RPG Maker {engine} is not installed: one entry in each database table, one map, and empty graphics and sound folders.");
        ImGui.PopTextWrapPos();
        if (DialogButtons("Create", ready: _newCheck.Answered && problem.Length == 0))
        {
            string path = _newPath, title = _newTitle.Trim();
            int page = _newCodePage;
            bool is2003 = _new2003;
            work.Guard(() => CreateGame(path, title, page, is2003));
        }
        ImGui.EndPopup();
    }

    private void CreateGame(string path, string title, int codePage, bool is2003)
    {
        try
        {
            Game.Create(path, title, codePage, is2003);
            work.Log.Log($"Made a new RPG Maker {(is2003 ? "2003" : "2000")} game in {path}.");
            _folder = path;
            work.OpenGame(path);
        }
        catch (Exception ex) when (LcfIO.Failed(ex) || ex is NotSupportedException)
        {
            work.Log.LogError($"Could not make the game: {ex.Message}");
        }
    }
}
