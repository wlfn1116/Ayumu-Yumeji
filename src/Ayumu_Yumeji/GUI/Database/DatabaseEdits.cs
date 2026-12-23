using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class DatabaseEdits(Workspace work)
{
    public const string ReadOnly = "The game is open read-only.";
    private const string RevertTitle = "Revert database";

    private readonly UndoList<List<RecordEdit>> _steps = new();
    private Database? _of;
    private uint _editing;

    public void Watch(Database db)
    {
        if (!ReferenceEquals(_of, db))
        {
            (_of, _editing) = (db, 0);
            _steps.Clear();
        }
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right)) Keep(db);
        db.SetRecording(true);
    }

    public void Settle(Database db)
    {
        db.SetRecording(false);
        uint active = ImGuiP.GetActiveID();
        if (db.Recorded && active != 0 && (_editing == 0 || _editing == active)) _editing = active;
        else Keep(db);
    }

    private void Keep(Database db)
    {
        _editing = 0;
        if (!db.Recorded) return;
        var step = db.TakeEdits();
        if (step.Count > 0) _steps.Add(step, work.Settings.UndoSteps);
    }

    public List<RecordEdit> Apart(Database db, Action change)
    {
        Keep(db);
        db.SetRecording(true);
        try { change(); }
        catch
        {
            db.SetRecording(false);
            foreach (var edit in db.TakeEdits()) edit.Apply(db, again: false);
            throw;
        }
        db.SetRecording(false);
        return db.TakeEdits();
    }

    public void WhenLeft(Database db, bool left, Action<bool> take) => UI.WhenLeft(left, gone =>
    {
        if (!gone) take(false);
        else if (Apart(db, () => take(true)) is { Count: > 0 } step) _steps.Add(step, work.Settings.UndoSteps);
    });

    public int Keys()
    {
        if (SavePressed()) work.SaveDatabase();
        return work.ReadOnly || AnyPopup ? 0 : UndoPressed();
    }

    public static float Width(bool names = true) =>
        Glyphs.UndoWidth(names) + ImGui.GetStyle().ItemSpacing.X + Glyphs.Width("Save database", Glyph.Save) + InnerGap + Glyphs.Width("Revert", Glyph.Revert);

    public int Buttons(Database db, bool names = true)
    {
        int pressed = Glyphs.UndoButtons(!work.ReadOnly && (_steps.Next(again: false) != null || db.Recorded), !work.ReadOnly && _steps.Next(again: true) != null, names);
        ImGui.SameLine();
        ImGui.BeginDisabled(!db.Dirty || work.ReadOnly);
        if (Glyphs.Button("Save database", Glyph.Save, filled: db.Dirty)) work.SaveDatabase();
        Tip(work.ReadOnly ? ReadOnly : $"Saves {db.File.Name} and keeps a backup of the old file. Ctrl+S", disabled: true);
        ImGui.SameLine(0, InnerGap);
        if (Glyphs.Button("Revert", Glyph.Revert)) ImGui.OpenPopup(RevertTitle);
        Tip("Discards every change since the database was last saved.", disabled: true);
        ImGui.EndDisabled();
        if (!BeginDialog(RevertTitle)) return pressed;
        ImGui.TextUnformatted("Discard every change to the database since it was last saved?");
        if (DangerButtons("Revert")) work.ReloadDatabase();
        ImGui.EndPopup();
        return pressed;
    }

    public (DbSection Section, int Id)? TakeBack(Database db, int way)
    {
        if (way == 0) return null;
        bool again = way > 0;
        Keep(db);
        if (_steps.Next(again) is not { } step) return null;
        string name = string.Join(" and ", step.Select(Named));
        if (!step.TrueForAll(edit => edit.Holds(db, after: !again)))
        {
            work.Log.LogWarning($"Can't {(again ? "redo" : "undo")} the change to {name}: it has been changed since.");
            return null;
        }
        db.SetRecording(false);
        foreach (var edit in step) edit.Apply(db, again);
        db.SetRecording(true);
        _steps.Move(again);
        db.Refresh();
        work.GameChanged();
        work.Log.Log($"{(again ? "Redid" : "Undid")} the change to {name}.");
        return (step[0].Section, step[0].Ids[0]);
    }

    private static string Named(RecordEdit edit) =>
        !edit.Section.IsTable ? edit.Section.Label
        : edit.Ids is [var id] ? $"{edit.Section.Label} {id:0000}"
        : $"{edit.Ids.Length} records in {edit.Section.Label}";
}
