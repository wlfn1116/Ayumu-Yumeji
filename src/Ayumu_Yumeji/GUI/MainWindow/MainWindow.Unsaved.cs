using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    internal bool Closing { get; private set; }

    internal bool Unsaved => !Closing && (UI.Editing || _work.UnsavedMaps() > 0);

    private readonly List<string> _unsavedFiles = [], _whyUnsaved = [];
    private List<string> _saveProblems = [];
    private readonly List<string> _changedFiles = [];

    internal void AskToClose()
    {
        if (_work.AfterUnsaved == null && UI.DialogOpen) return;
        UI.TakeTyped();
        _work.Guard(() => Closing = true);
    }

    private const string UnsavedPopup = "Unsaved changes";

    private void DrawUnsavedMaps()
    {
        if (_work.AfterUnsaved != null && !ImGui.IsPopupOpen(UnsavedPopup))
        {
            _saveProblems = [];
            ImGui.OpenPopup(UnsavedPopup);
        }
        if (!UI.BeginDialog(UnsavedPopup)) return;
        if (_work.AfterUnsaved is not { } then)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        bool Asked(ITab tab) => _work.UnsavedTab == null || tab.Title == _work.UnsavedTab;
        FillUnsaved(Asked);
        int count = _unsavedFiles.Count;
        if (count == 0)
        {
            Go();
            ImGui.EndPopup();
            return;
        }
        ImGui.TextUnformatted(count == 1 ? "1 file has unsaved changes:" : $"{count} files have unsaved changes:");
        UI.DialogList(_unsavedFiles);
        UI.ProblemLines(_whyUnsaved);
        UI.ProblemLines(_saveProblems);
        ImGui.Spacing();
        void Go()
        {
            _work.AfterUnsaved = null;
            ImGui.CloseCurrentPopup();
            then();
        }
        if (!_work.ReadOnly && Theme.PrimaryButton(count == 1 ? "Save###save_unsaved" : "Save all###save_unsaved", UI.DialogButton))
        {
            _saveProblems = _work.ProblemsOf(() =>
            {
                foreach (var tab in _tabs)
                    if (Asked(tab)) tab.SaveAll();
            });
            if (!Array.Exists(_tabs, tab => Asked(tab) && tab.Unsaved > 0)) Go();
        }
        if (!_work.ReadOnly) ImGui.SameLine();
        if (ImGui.Button("Discard changes"))
        {
            foreach (var tab in _tabs)
                if (Asked(tab)) tab.Discard();
            Go();
        }
        ImGui.SameLine();
        if (UI.CancelButton()) _work.AfterUnsaved = null;
        DrawChanged();
        ImGui.EndPopup();
    }

    private void FillUnsaved(Func<ITab, bool> asked)
    {
        _unsavedFiles.Clear();
        _whyUnsaved.Clear();
        foreach (var tab in _tabs)
            if (asked(tab))
            {
                _unsavedFiles.AddRange(tab.UnsavedFiles);
                _whyUnsaved.AddRange(tab.WhyUnsaved);
            }
    }

    private const string ChangedPopup = "File changed";

    private void DrawChanged()
    {
        var changes = _work.Changed;
        if (changes.Count == 0) return;
        if (!ImGui.IsPopupOpen(ChangedPopup)) ImGui.OpenPopup(ChangedPopup);
        if (!UI.BeginDialog(ChangedPopup)) return;
        int over = 0;
        bool backed = true;
        _changedFiles.Clear();
        foreach (var (change, _, kept) in changes)
        {
            string name = Path.GetFileName(change.FilePath);
            _changedFiles.Add(change.Deleted ? $"{name} (deleted)" : name);
            if (change.Deleted) continue;
            over++;
            backed &= kept;
        }
        bool one = changes.Count == 1, deleted = over < changes.Count;
        if (one) ImGui.TextUnformatted(changes.Peek().Change.Message);
        else
        {
            ImGui.TextUnformatted($"{changes.Count} files were {(over == 0 ? "deleted" : deleted ? "changed or deleted" : "changed")} by another program after they were opened here:");
            UI.DialogList(_changedFiles);
        }
        ImGui.TextUnformatted(over == 0 ? (one ? "Save it again?" : "Save them again?") : !deleted ? (one ? "Save over it?" : "Save over them?") : "Save them anyway?");
        if (backed && over > 0) UI.ColoredText(UI.Gray, over == 1 ? "The other program's version is kept as a backup." : "The other program's versions are kept as backups.");
        ImGui.Spacing();
        Action[]? then = null;
        bool answered = false;
        string save = over == 0 ? "Save" : !deleted ? (one ? "Save over it" : "Save over them") : "Save anyway";
        if (Theme.DangerButton(save, new Vector2(MathF.Max(UI.DialogButton.X, UI.ButtonWidth(save)), 0f)))
            (then, answered) = ([.. changes.Select(change => change.Overwrite)], true);
        ImGui.SameLine();
        answered |= UI.CancelButton();
        ImGui.SetItemDefaultFocus();
        if (answered)
        {
            changes.Clear();
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
        if (then != null)
            foreach (var overwrite in then) overwrite();
    }
}
