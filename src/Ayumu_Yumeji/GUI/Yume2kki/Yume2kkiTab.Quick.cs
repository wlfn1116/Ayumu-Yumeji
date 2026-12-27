using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;
using Ayumu_Yumeji.Yume2kki;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Yume2kkiTab
{
    private const int Bank = 2925;

    private static bool Named(Game game, int id, string word) => game.Database.VariableName(id).Contains(word, StringComparison.Ordinal);

    private void DrawQuick(Game game, SaveFile save, float width)
    {
        if (BeginCard("##y2_quick", width, "Quick changes", "Save", Glyph.Save, save.Dirty && !work.ReadOnly)) work.WriteSave();
        var stats = _completion?.Stats;
        int[]? Found(Stat stat) => stats != null && stats.TryGetValue(stat, out var ids) ? ids : null;
        var row = new OptionRow(OptionGap);
        ImGui.BeginDisabled(work.ReadOnly);
        if (Found(Stat.PlayTime) is { } played) Clock(ref row, game, save, "Play time", played, "Excludes time spent in menu screens.");
        if (Found(Stat.FirstClear) is { } cleared) Clock(ref row, game, save, "First clear", cleared, "The play time of the first clear.");
        if (Found(Stat.Slept) is [var slept] && slept == Yume2kkiGame.Profile.NightsVariable) DrawNights(ref row, game, save, slept);
        if (Found(Stat.Steps) is [var millions, var rest]) DrawSteps(ref row, game, save, millions, rest);
        if (Found(Stat.Kills) is [var kills])
            Counter(ref row, game, save, "Kill count", "##kills", kills,
                    "The game never lowers it. A wallpaper needs 250; from 444 a chaser appears, and from 666 a clown that steals money.");
        DrawMoney(ref row, game, save);
        if (Named(game, Bank, "銀行"))
            Counter(ref row, game, save, "Dream bank", "##bank", Bank, "Money in the bank. From 100000 up, the vault shows every pile of gold.");
        ImGui.Spacing();
        DrawDebugItem(save);
        ImGui.EndDisabled();
        if (Named(game, Yume2kkiGame.Profile.ShortcutVariables.Map, "ショトカ")) DrawShortcut(save);
        EndCard();
    }

    private static void Field(ref OptionRow row, string label, float wide)
    {
        row.Place(LabelCol + wide + HelpMarkerWidth);
        float start = ImGui.GetCursorPosX();
        InlineLabel(label, 0);
        ImGui.SetCursorPosX(start + LabelCol);
    }

    private static void Number(ref OptionRow row, string label, float wide = 0f)
    {
        Field(ref row, label, MathF.Max(wide, NumberWidth));
        ImGui.SetNextItemWidth(MathF.Max(wide, NumberWidth));
    }

    private void Counter(ref OptionRow row, Game game, SaveFile save, string label, string id, int variable, string help)
    {
        Number(ref row, label);
        int count = save.Variable(variable);
        if (NumberInput(id, ref count, game.Runtime.Note(Measure.Variable, count), least: 0))
        {
            save.SetVariable(variable, count);
            work.SaveChanged();
        }
        HelpMarker(help);
    }

    private static float QuickWidth => LabelCol + ClockWidths().All + HelpMarkerWidth + ImGui.GetStyle().WindowPadding.X * 2f;

    private static (float Hours, float Box, float All) ClockWidths()
    {
        var style = ImGui.GetStyle();
        float box = TextWidth("000000") + style.FramePadding.X * 2f, hours = NumberFits(box, 0, PlayerLimits.MostInt);
        return (hours, box, hours + box * 2f + style.ItemSpacing.X * 2f + style.ItemInnerSpacing.X * 3f + TextWidth("h") + TextWidth("m") + TextWidth("s"));
    }

    private void Clock(ref OptionRow row, Game game, SaveFile save, string label, int[] ids, string help)
    {
        var (hours, box, all) = ClockWidths();
        Field(ref row, label, all);
        ImGui.PushID(label);
        for (int part = 0; part < 3; part++)
        {
            if (part > 0) ImGui.SameLine();
            ImGui.SetNextItemWidth(part == 0 ? hours : box);
            int value = save.Variable(ids[part]);
            if (NumberInput(Id("##", Units[part]), ref value, game.Runtime.Note(Measure.Variable, value), 0, part == 0 ? PlayerLimits.MostInt : 59))
            {
                save.SetVariable(ids[part], value);
                work.SaveChanged();
            }
            ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
            ImGui.TextUnformatted(Units[part]);
        }
        ImGui.PopID();
        HelpMarker(help);
    }

    private void DrawNights(ref OptionRow row, Game game, SaveFile save, int slept)
    {
        if (_nightsSave != work.SaveVersion)
        {
            _nightsSave = work.SaveVersion;
            _nights = save.Variable(slept);
        }
        Number(ref row, "Times slept");
        string? note = game.Runtime.Note(Measure.Variable, _nights);
        if (WasTyping("##nights")) _nights = save.Variable(slept);
        NumberInput("##nights", ref _nights, note);
        if (TypedIn(out bool left)) TakeNights(game, save, _nights, left);
        HelpMarker("Also sets the season and the nightly rotation, as going to bed does.");
    }

    private void TakeNights(Game game, SaveFile save, int nights, bool left) => WhenLeft(left, _ =>
    {
        foreach (var (variable, value) in Yume2kkiRules.Nights(game.Database.VariableName, Math.Max(0, nights))) save.SetVariable(variable, value);
        work.SaveChanged();
    });

    private void DrawSteps(ref OptionRow row, Game game, SaveFile save, int millions, int rest)
    {
        const long most = PlayerLimits.MostInt * 1000000L + 999999;
        Number(ref row, "Steps taken", NumberFits(0f, 0, most));
        double was = save.Variable(millions) * 1000000d + save.Variable(rest), steps = was;
        string? note = game.Runtime.Note(Measure.Variable, save.Variable(millions));
        BeginNote(note);
        bool typed = ImGui.InputDouble("##steps", ref steps, 0d, 0d, "%.0f");
        EndNote(note);
        long taken = (long)Math.Clamp(Math.Round(steps), 0d, most);
        if (typed && taken != was)
        {
            save.SetVariable(millions, (int)(taken / 1000000));
            save.SetVariable(rest, (int)(taken % 1000000));
            work.SaveChanged();
        }
        HelpMarker("Counts up to 999999999999.");
    }

    private void DrawMoney(ref OptionRow row, Game game, SaveFile save)
    {
        Number(ref row, "Money");
        int gold = save.Gold;
        if (NumberInput("##gold", ref gold, game.Runtime.Note(Measure.Money, gold), least: 0))
        {
            save.SetGold(gold);
            work.SaveChanged();
        }
        HelpMarker("The wallet holds up to 999999.");
    }

    private void DrawDebugItem(SaveFile save)
    {
        bool debug = save.ItemCount(Yume2kkiGame.Profile.DebugItem) > 0;
        var row = new OptionRow();
        bool wanted = debug;
        row.Checkbox("Debug item", ref wanted, "Also turns on the debug switch, which opens the debug menu and the debug room.");
        if (wanted != debug)
        {
            save.SetItem(Yume2kkiGame.Profile.DebugItem, wanted ? 1 : 0);
            save.SetSwitch(Yume2kkiGame.Profile.DebugSwitch, wanted);
            work.SaveChanged();
        }
    }

    private void DrawShortcut(SaveFile save)
    {
        var shortcut = Yume2kkiGame.Profile.ShortcutVariables;
        int map = save.Variable(shortcut.Map);
        FormLabel("Phone shortcut", LabelCol);
        if (map <= 0) ColoredText(Gray, "not set");
        else
        {
            int x = save.Variable(shortcut.X), y = save.Variable(shortcut.Y);
            TextFitted($"{work.Text!.MapName(map)} at ({x}, {y})", ImGui.GetStyle().ItemSpacing.X + ButtonWidth("Show on map") + HelpMarkerWidth);
            ImGui.SameLine();
            if (ImGui.SmallButton("Show on map")) work.OpenMap(new MapTarget(map, x, y));
        }
        HelpMarker("Where the phone in Urotsuki's Dream Apartments leads. To set it, right-click a square in the Editor.");
    }
}
