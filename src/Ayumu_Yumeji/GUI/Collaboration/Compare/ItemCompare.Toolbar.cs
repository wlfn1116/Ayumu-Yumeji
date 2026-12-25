using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ItemCompare
{
    private bool DrawToolbar(Comparison of)
    {
        var row = new OptionRow(ImGui.GetStyle().ItemSpacing.X, lines: true);
        float gap = ImGui.GetStyle().ItemSpacing.X, back = Glyphs.Width("Back", Glyph.Back) + gap, beside = (gap + BesideWidth) * 2f;
        float rest = (_map != null ? gap + MapToolsWidth : 0f) + (of.Chooses ? gap + Glyphs.UndoWidth() : 0f);
        float room = ImGui.GetContentRegionAvail().X - back - beside - rest, items = room >= Em(12f) ? MathF.Min(room, Em(20f)) : Em(20f);
        row.Place(back + (_all.Length > 1 ? items + beside : ImGui.CalcTextSize(of.Title).X));
        bool leaves = Glyphs.Button("Back", Glyph.Back);
        if (!Busy) leaves |= ImGui.GetIO().KeyAlt && ImGui.IsKeyPressed(ImGuiKey.LeftArrow, false) || ImGui.IsMouseClicked((ImGuiMouseButton)3);
        ImGui.SameLine();
        if (_all.Length > 1) DrawItems(of, items);
        else
        {
            ImGui.AlignTextToFramePadding();
            ColoredText(Theme.Title, of.Title);
        }
        if (_map != null) DrawMapTools(ref row);
        if (!of.Chooses) return !leaves;
        row.Place(Glyphs.UndoWidth());
        int pressed = Glyphs.UndoButtons(Undoable(again: false) != null, Undoable(again: true) != null, undoes: UndoHelp(again: false), redoes: UndoHelp(again: true));
        if (pressed != 0) TakeBack(again: pressed > 0);
        return !leaves;
    }

    private const string PreviousItem = "Previous";
    private static float BesideWidth => ButtonWidth(PreviousItem);

    private void DrawItems(Comparison of, float width)
    {
        ImGui.SetNextItemWidth(width);
        if (FittedCombo("##items", of.Title))
        {
            for (int i = 0; i < _all.Length; i++)
                if (ComboRow(_all[i].Label, _all[i] == of, i)) _next = _all[i];
            ImGui.EndCombo();
        }
        int at = Array.IndexOf(_all, of);
        bool later = !of.Waits && _all.Skip(at + 1).Any(item => item.Waits), earlier = !of.Waits && !later && _all.Take(at).Any(item => item.Waits);
        DrawBeside(PreviousItem, -1, "Ctrl+Shift+Page Up", earlier);
        DrawBeside("Next", 1, "Ctrl+Shift+Page Down", later);
    }

    private void DrawBeside(string label, int by, string keys, bool waits)
    {
        var (item, size) = (Beside(by), new Vector2(BesideWidth, 0f));
        ImGui.SameLine();
        ImGui.BeginDisabled(item == null);
        if (waits ? Theme.PrimaryButton(label, size) : ImGui.Button(label, size)) _next = item;
        ImGui.EndDisabled();
        if (item != null && HelpHovered()) WrappedTooltip($"Goes to {item.Label}. {Platform.Keys(keys)}");
    }

    private string Counted
    {
        get
        {
            int count = _merge!.Changes.Count, open = _map != null ? _of!.Item?.Open ?? 0 : 0;
            string counted = (_shown.Count < count ? $"{_shown.Count} of " : "") + Words.Counted(count, _of!.Counts);
            return open > 0 ? $"{counted}, {open} to choose" : counted;
        }
    }

    private static float ArrowsWidth => ImGui.GetFrameHeight() * 2f + InnerGap;

    private void DrawArrows()
    {
        float square = ImGui.GetFrameHeight();
        ImGui.BeginDisabled(_rows.Count == 0);
        if (Glyphs.Square("<##previous_change", Glyph.Back, "Previous change. F4", square)) Step(-1);
        ImGui.SameLine(0, InnerGap);
        if (Glyphs.Square(">##next_change", Glyph.Forward, "Next change. F5", square)) Step(1);
        ImGui.EndDisabled();
    }

    private void DrawFilter(float width)
    {
        InlineLabel("Show");
        if (Pick("##view", ref work.Settings.CompareView, _viewNames, _views, width)) Filter();
        if (HelpHovered()) WrappedTooltip($"What the list {(_map != null ? "and the map show" : "shows")}. The selected change stays until you go to another one.");
    }

    private void DrawBulk(bool accept, float width)
    {
        var (standing, changes) = accept ? _accepts : _rejects;
        string label = BulkLabel(accept, standing, changes.Count);
        ImGui.BeginDisabled(changes.Count == 0);
        if (ImGui.Button(Id(label, accept ? "###accept" : "###reject"), new Vector2(width, 0f))) Choose(label, null, () => _merge!.ChooseAll(changes, accept));
        ImGui.EndDisabled();
        if (HelpHovered(disabled: true)) WrappedTooltip(BulkHelp(accept, standing));
    }

    private static float BulkWidth => ButtonWidth(BulkLabel(accept: true, MergeStanding.LeftBefore, 99));

    private static string BulkLabel(bool accept, MergeStanding standing, int count) => (accept ? "Accept " : "Reject ") + standing switch
    {
        MergeStanding.Open => Words.Counted(count, "remaining change"),
        MergeStanding.Rejected => Words.Counted(count, "rejected change"),
        MergeStanding.LeftBefore => Words.Counted(count, "change") + " left out before",
        MergeStanding.Accepted => Words.Counted(count, "accepted change"),
        MergeStanding.Combined => Words.Counted(count, "combined change"),
        _ => "all",
    };

    private string BulkHelp(bool accept, MergeStanding standing) => standing switch
    {
        MergeStanding.Open => $"Uses {(accept ? _merge!.Theirs : "this game")}'s version of everything in the list that is still to choose. What you have chosen stays.",
        MergeStanding.Rejected => "Nothing in the list is left to choose, so this takes the changes you rejected. What you combined stays.",
        MergeStanding.LeftBefore => "Takes the changes in the list that you left out when you merged before.",
        MergeStanding.Accepted => "Nothing in the list is left to choose, so this leaves out the accepted changes. What you combined stays.",
        MergeStanding.Combined => "Keeps only this game's version where you combined both changes or kept both.",
        _ => accept ? "There is nothing in the list to accept." : "There is nothing in the list to reject.",
    };

    private void Filter()
    {
        CountBulk();
        if (_selected != null && !Matches(_selected, View)) _selected = null;
        MakeRows();
        if (_selected == null) Select(_rows.Count > 0 ? _rows[0].Change : null);
    }
}
