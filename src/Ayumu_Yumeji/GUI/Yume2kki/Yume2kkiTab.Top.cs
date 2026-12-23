using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Yume2kkiTab
{
    private void DrawTop()
    {
        var style = ImGui.GetStyle();
        var row = new OptionRow();
        if (row.Radio("Tracker", !work.Settings.Yume2kkiUnlocker)) work.Settings.Yume2kkiUnlocker = false;
        Tip("Shows progress. The save is not changed.");
        if (row.Radio("Unlocker", work.Settings.Yume2kkiUnlocker)) work.Settings.Yume2kkiUnlocker = true;
        Tip("Changes the save: quick changes and unlocks.");
        float all = Unlocking ? MathF.Max(Glyphs.Width("Unlock all", Glyph.Unlock), Glyphs.Width("Lock all", Glyph.Lock)) : 0f;
        float right = Glyphs.Width("Refresh", Glyph.Refresh, name: false) + (Unlocking ? style.ItemSpacing.X + all : 0f);
        if (_tally is { Total: > 0 } tally)
        {
            ImGui.SameLine(0, OptionGap);
            InlineLabel("Completion");
            ImGui.ProgressBar((float)tally.Got / tally.Total, new Vector2(-(right + OptionGap), 0f), _percent);
        }
        row.Right(right);
        RefreshButton();
        if (!Unlocking) return;
        ImGui.SameLine();
        bool unlock = _unlockAll;
        ImGui.BeginDisabled(!Changeable || !_canAll);
        if (Glyphs.Button(unlock ? "Unlock all" : "Lock all", unlock ? Glyph.Unlock : Glyph.Lock, filled: true, width: all)) Change(null, locking: !unlock);
        ImGui.EndDisabled();
        Tip(work.ReadOnly ? "The game is open read-only." : unlock ? "Unlocks everything the game counts." : "Locks everything the game counts.", disabled: true);
    }

    private void RefreshButton()
    {
        ImGui.BeginDisabled(Busy);
        if (Glyphs.Button("Refresh", Glyph.Refresh, name: false)) _refresh = true;
        ImGui.EndDisabled();
    }

    private void DrawFilter()
    {
        var style = ImGui.GetStyle();
        float ticks = (Viewing ? Glyphs.Width("Refresh", Glyph.Refresh, name: false) : OptionRow.ControlWidth("Only missing", null)) + OptionGap +
                      OptionRow.ControlWidth("Show where", null) + OptionGap;
        ImGui.SetNextItemWidth(MathF.Max(Em(8f), ImGui.GetContentRegionAvail().X - ClearButtonSize - style.ItemInnerSpacing.X - ticks));
        InputHint("##y2_filter", FittingHint("Filter by name or number", "Filter"), ref _filter);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_y2_filter", "Clear the filter", ref _filter);
        if (!Viewing)
        {
            ImGui.SameLine(0, OptionGap);
            ImGui.Checkbox("Only missing", ref work.Settings.Yume2kkiOnlyMissing);
        }
        ImGui.SameLine(0, OptionGap);
        ImGui.Checkbox("Show where", ref work.Settings.Yume2kkiShowWhere);
        Tip("Shows what each entry needs and where.");
        if (!Viewing) return;
        ImGui.SameLine(0, OptionGap);
        RefreshButton();
    }
}
