using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class GameTab
{
    private string _impSource = "", _impParent = "", _impName = "", _impPath = "";
    private readonly DiskCheck _impCheck = new();
    private bool _impConvert, _impNameFollows, _openImport;
    private readonly Background<EasyProject.Result> _importing = new();
    private volatile string _impStatus = "";

    private void AskImport()
    {
        (_impSource, _impName, _impParent, _impNameFollows, _openImport) = ("", "", GamesFolder, true, true);
    }

    private void CheckImport()
    {
        string source = OnDisk.Typed(_impSource, GamesFolder), parent = OnDisk.Typed(_impParent, GamesFolder);
        if (_impNameFollows) _impName = source.Length == 0 ? "" : FolderName(source);
        string name = SafeFolderName(_impName);
        _impPath = name.Length == 0 || parent.Length == 0 ? "" : Path.Combine(parent, name);
    }

    private string ImportProblem()
    {
        (string source, string parent, string path) = (OnDisk.Typed(_impSource, GamesFolder), OnDisk.Typed(_impParent, GamesFolder), _impPath);
        return _impCheck.Problem($"{source}\n{parent}\n{path}", () =>
            source.Length == 0 ? "Pick the folder of the game to import."
            : !Game.IsRpgMakerGame(source) ? "This folder does not contain a valid RPG Maker project."
            : parent.Length == 0 ? "Pick where to create the project's folder."
            : !Directory.Exists(parent) ? "That folder does not exist."
            : path.Length == 0 ? "The project needs a folder name."
            : TakenProblem(path));
    }

    private void DrawImport()
    {
        var style = ImGui.GetStyle();
        bool appearing = OpenAsked("Import project", ref _openImport);
        if (appearing) CheckImport();
        if (_importing.Running && !AnyPopup) ImGui.OpenPopup("Import project");
        if (!BeginDialog("Import project")) return;
        float label = LabelWidth("Path to source project", "Path to games folder", "Game folder"), field = Em(30f);
        if (_importing.Running)
        {
            WrappedText(Gray, _impStatus, label + field);
            if (_importing.TryTake(out var imported, out var error))
            {
                FinishImport(imported, error);
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndPopup();
            return;
        }
        bool edited = false;
        float browse = BrowseWidth + style.ItemInnerSpacing.X;

        FormLabel("Path to source project", label);
        ImGui.SetNextItemWidth(field - browse);
        if (appearing) ImGui.SetKeyboardFocusHere();
        edited |= Input("##imp_source", ref _impSource);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        edited |= BrowseButton("imp_source", ref _impSource);

        FormLabel("Path to games folder", label);
        ImGui.SetNextItemWidth(field - browse);
        edited |= Input("##imp_parent", ref _impParent);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        edited |= BrowseButton("imp_parent", ref _impParent);

        FormLabel("Game folder", label);
        ImGui.SetNextItemWidth(field);
        if (Input("##imp_name", ref _impName))
        {
            _impNameFollows = false;
            edited = true;
        }
        ImGui.Checkbox("Convert XYZ images to PNG", ref _impConvert);
        if (edited) CheckImport();

        ImGui.Spacing();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + label + field);
        string problem = ImportProblem();
        if (problem.Length > 0) ColoredText(Yellow, problem);
        else ColoredText(Gray, _impPath);
        ImGui.PopTextWrapPos();
        if (DialogButtons(ready: _impCheck.Answered && problem.Length == 0))
        {
            string from = OnDisk.Typed(_impSource, GamesFolder), to = _impPath;
            bool convert = _impConvert;
            work.Guard(() => StartImport(from, to, convert));
        }
        ImGui.EndPopup();
    }

    private void StartImport(string source, string target, bool convert)
    {
        int page = work.Settings.CodePage;
        _impStatus = "Importing database and map tree...";
        _importing.Start((cancel, _) => EasyProject.Import(source, target, convert, page, text => _impStatus = text, cancel));
        (_impSource, _impPath) = (source, target);
    }

    private void FinishImport(EasyProject.Result? result, Exception? error)
    {
        if (result == null)
        {
            work.Log.LogError($"Could not import {_impSource}: {error?.GetBaseException().Message}");
            return;
        }
        string pictures = result.Pictures > 0 ? $", {Words.Counted(result.Pictures, "picture")} turned into PNG" : "";
        work.Log.Log($"Imported {_impSource} to {_impPath}: {Words.Counted(result.Maps, "map")}, {Words.Counted(result.Files, "other file")}{pictures}.");
        foreach (string name in result.Failed) work.Log.LogWarning($"Could not turn {name} to PNG, so it was copied unchanged.");
        _folder = _impPath;
        work.OpenGame(_impPath);
    }
}
