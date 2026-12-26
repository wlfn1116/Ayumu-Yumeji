using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class DatabaseEdits(Workspace work)
{
    public const string ReadOnly = "The game is open read-only.";
    private const string RevertTitle = "Revert database";

    private sealed record Step(List<RecordEdit> Records, List<TermEdit> Terms, (DbSection Section, int Id)? Page = null);

    private readonly UndoList<Step> _steps = new();
    private Database? _of;
    private PoFile? _termsOf;
    private uint _editing;
    private (DbSection Section, int Id)? _page;

    private PoFile? Terms => work.Translation?.Terms;

    private bool Recorded(Database db) => db.Recorded || Terms is { Recorded: true };

    private void Follow(Database db)
    {
        if (ReferenceEquals(_of, db) && (_termsOf == null || ReferenceEquals(_termsOf, Terms))) return;
        (_of, _termsOf, _editing) = (db, null, 0);
        _steps.Clear();
    }

    public void Watch(Database db)
    {
        Follow(db);
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right)) Keep(db);
        db.SetRecording(true);
    }

    public void Settle(Database db, (DbSection Section, int Id)? page = null)
    {
        db.SetRecording(false);
        if (_editing == 0) _page = page;
        uint active = ImGuiP.GetActiveID();
        if (Recorded(db) && active != 0 && (_editing == 0 || _editing == active)) _editing = active;
        else Keep(db);
    }

    private void Keep(Database db)
    {
        _editing = 0;
        if (!Recorded(db)) return;
        var step = new Step(db.TakeEdits(), Terms?.TakeEdits() ?? [], _page);
        if (step.Terms.Count > 0) _termsOf = Terms;
        if (step.Records.Count + step.Terms.Count > 0) _steps.Add(step, work.Settings.UndoSteps);
    }

    public List<RecordEdit> Apart(Database db, Action change)
    {
        Follow(db);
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

    public void Do(Database db, Action change)
    {
        if (Apart(db, change) is { Count: > 0 } records) _steps.Add(new Step(records, []), work.Settings.UndoSteps);
    }

    public void WhenLeft(Database db, bool left, Action<bool> take) => UI.WhenLeft(left, gone =>
    {
        if (!gone) take(false);
        else Do(db, () => take(true));
    });

    private void Save(PoFile? terms)
    {
        work.SaveDatabase();
        if (terms is { Dirty: true }) work.TranslationEdits.Save(terms);
    }

    public int Keys(PoFile? terms = null)
    {
        if (SavePressed()) Save(terms);
        return work.ReadOnly || AnyPopup ? 0 : UndoPressed();
    }

    private static string SaveName(PoFile? terms) => terms == null ? "Save database" : "Save";

    public static float Width(bool names = true, PoFile? terms = null) =>
        Glyphs.UndoWidth(names) + ImGui.GetStyle().ItemSpacing.X + Glyphs.Width(SaveName(terms), Glyph.Save) + InnerGap + Glyphs.Width("Revert", Glyph.Revert);

    public int Buttons(Database db, bool names = true, PoFile? terms = null)
    {
        int pressed = Glyphs.UndoButtons(!work.ReadOnly && (_steps.Next(again: false) != null || Recorded(db)), !work.ReadOnly && _steps.Next(again: true) != null, names);
        bool unsaved = db.Dirty || terms is { Dirty: true };
        ImGui.SameLine();
        ImGui.BeginDisabled(!unsaved || work.ReadOnly);
        if (Glyphs.Button(SaveName(terms), Glyph.Save, filled: unsaved)) Save(terms);
        ImGui.EndDisabled();
        Tip(work.ReadOnly ? ReadOnly
            : terms == null ? $"Saves {db.File.Name}{(work.KeepsBackups(db.File.Path) ? " and keeps a backup of the old file" : "")}. Ctrl+S"
            : $"Saves {db.File.Name} and its {work.Translation!.Code} translation{(work.KeepsBackups(db.File.Path) ? ", and keeps backups of the old files" : "")}. Ctrl+S", disabled: true);
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(!unsaved || work.ReadOnly);
        if (Glyphs.Button("Revert", Glyph.Revert)) ImGui.OpenPopup(RevertTitle);
        Tip($"Discards every change since the database {(terms == null ? "was" : $"and its {work.Translation!.Code} translation were")} last saved.", disabled: true);
        ImGui.EndDisabled();
        if (!BeginDialog(RevertTitle)) return pressed;
        ImGui.TextUnformatted(terms == null ? "Discard every change to the database since it was last saved?"
            : $"Discard every change to the database and its {work.Translation!.Code} translation since they were last saved?");
        if (DangerButtons("Revert"))
        {
            if (db.Dirty) work.ReloadDatabase();
            if (terms is { Dirty: true })
            {
                work.TranslationEdits.Discard(terms);
                work.Log.Log($"Reverted {terms.File.Name} to its saved file.");
            }
        }
        ImGui.EndPopup();
        return pressed;
    }

    public List<(DbSection Section, int Id)> TakeBack(Database db, int way)
    {
        if (way == 0) return [];
        bool again = way > 0;
        Keep(db);
        if (_steps.Next(again) is not { } step) return [];
        var (records, terms, page) = step;
        string name = records.Count > 0 ? string.Join(" and ", records.Select(edit => Named(edit.Section, edit.Ids)))
            : $"the translation of {Named(terms[0].Place.Section, [.. terms.Select(edit => edit.Place.Id).Distinct()])}";
        if (!records.TrueForAll(edit => edit.Holds(db, after: !again)) || !terms.TrueForAll(edit => _termsOf!.Holds(edit, after: !again)))
        {
            work.Log.LogWarning($"Can't {(again ? "redo" : "undo")} the change to {name}: it has been changed since.");
            return [];
        }
        db.SetRecording(false);
        foreach (var edit in records) edit.Apply(db, again);
        db.SetRecording(true);
        foreach (var edit in terms) _termsOf!.Apply(edit, again);
        if (terms.Count > 0) work.TranslationEdits.Edited(work.Translation!, _termsOf!);
        _steps.Move(again);
        db.Refresh();
        work.GameChanged();
        work.Log.Log($"{(again ? "Redid" : "Undid")} the change to {name}.");
        List<(DbSection Section, int Id)> changed = [.. records.SelectMany(edit => edit.Ids.Select(id => (edit.Section, id))), .. terms.Select(edit => (edit.Place.Section, edit.Place.Id))];
        if (page is { } made && !changed.Exists(place => place.Section == made.Section)) changed.Insert(0, made);
        return changed;
    }

    private static string Named(DbSection section, int[] ids) =>
        !section.IsTable ? section.Label
        : ids is [var id] ? $"{section.Label} {id:0000}"
        : $"{ids.Length} records in {section.Label}";
}
