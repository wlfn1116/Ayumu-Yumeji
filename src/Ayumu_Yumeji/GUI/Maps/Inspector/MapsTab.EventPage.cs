using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private EventPage? _factsOf;
    private string _showsWhen = "", _startsBy = "", _graphic = "";
    private (Map Map, MapEvent Event, EventPage Page)? _commandsOn;
    private (int Map, int Event, int Page) _commandsAt;
    private readonly Dictionary<(int Map, int Event, int Page), ListPlace> _commandPlaces = [];
    private (int Map, int Event, int Page) _settingsInto;

    private readonly List<(int Id, string Name)> _eventNames = [];

    private IReadOnlyList<(int Id, string Name)> EventNames()
    {
        _eventNames.Clear();
        if (Map is { } map)
            foreach (var ev in map.Events.Values) _eventNames.Add((ev.Id, ev.Name));
        return _eventNames;
    }

    private void TurnCommandsTo((int Map, int Event, int Page) page)
    {
        if (page == _commandsAt) return;
        _commandPlaces[_commandsAt] = _commands.Place;
        _commands.Place = _commandPlaces.GetValueOrDefault(page, ListPlace.Top);
        _commandsAt = page;
    }

    private void ApplyCommands(EventCommand[] list)
    {
        if (Locked || _commandsOn is not { } on || !on.Event.Pages.Contains(on.Page)) return;
        var before = on.Event.Clone();
        on.Page.Commands = list;
        Commit(on.Map, on.Event, before, merge: false);
    }

    private void ShowPage(Game game, MapEvent ev, EventPage page)
    {
        var (shown, instead, always) = work.Pages.Show(ev, page, game.Database.Is2003);
        if (shown != null)
        {
            work.Pages = shown;
            return;
        }
        _pageWhy = instead == null ? $"Page {page.Number} can't show."
            : !instead.Condition.Any ? $"Page {instead.Number} would show instead: it has no conditions."
            : always ? $"Page {instead.Number} would show instead: its conditions are met whenever page {page.Number}'s are."
            : $"Page {instead.Number} would show instead.";
        ImGui.OpenPopup("##page_why");
    }

    private void AddPage(Map map, MapEvent ev, EventPage? after, EventPage page)
    {
        var before = ev.Clone();
        _selectedPage = map.AddPage(ev, after, page).Number;
        Commit(map, ev, before, merge: false);
    }

    private static bool ConditionRow(string label, int bit, ref int flags)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        bool on = (flags & bit) != 0, clicked = ImGui.Checkbox(label, ref on);
        if (clicked) flags = on ? flags | bit : flags & ~bit;
        ImGui.TableNextColumn();
        ImGui.BeginDisabled(!on);
        return clicked;
    }

    private static readonly string[] Comparisons =
        ["Equal to", "Greater than or equal to", "Less than or equal to", "Greater than", "Less than", "Not equal to"];
    private static readonly string[] Frequencies = ["1", "2", "3", "4", "5", "6", "7", "8"];

    private void PastePage(Map map, MapEvent ev, EventPage after, EventClip clip)
    {
        if (work.Game is not { } game) return;
        if (work.Unpacked(game, "page", Page, out var lost, out var lacks) is not { } pasted) return;
        AddPage(map, ev, after, pasted);
        work.LogPasted("page", lost, lacks);

        EventPage? Page(Game of, ICollection<string> unfit, ICollection<string> missing) => clip.For(of, unfit, missing) is [{ Pages: [var page, ..] }, ..] ? page : null;
    }

    private static void Trailing(string text)
    {
        ImGui.SameLine(0, InnerGap);
        ImGui.TextUnformatted(text);
    }

    private void DrawPageSettings(Game game, Map map, MapEvent ev, EventPage page)
    {
        ImGui.BeginChild("##page_settings", new Vector2(0, 0));
        TypeInto(ref _settingsInto, (map.Id, ev.Id, page.Number));
        ImGui.BeginDisabled(Locked);
        DrawPageConditions(game, map, ev, page);
        DrawPageOptions(game, map, ev, page);
        ImGui.EndDisabled();
        DrawRouteDialog(game, map, ev, page);
        ImGui.BeginDisabled(Locked);
        DrawPageGraphic(map, ev, page);
        ImGui.EndDisabled();
        ImGui.EndChild();
    }

    private void DrawPageConditions(Game game, Map map, MapEvent ev, EventPage page)
    {
        var db = game.Database;
        float inner = InnerGap;
        GroupTitle("Conditions");
        float after = -(MathF.Max(TextWidth("is ON"), TextWidth("exists")) + inner);
        var c = page.Condition;
        int flags = c.Flags, switchA = c.SwitchA, switchB = c.SwitchB, variable = c.Variable, value = c.Value, item = c.Item,
            actor = c.Actor, timer = c.Timer, timer2 = c.Timer2, comparison = c.Operator;
        bool changed = false;
        var switches = work.Records(DbSections.Switches);
        if (ImGui.BeginTable("##conditions", 2, ImGuiTableFlags.SizingFixedFit))
        {
            ImGui.TableSetupColumn("##what", ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableSetupColumn("##which", ImGuiTableColumnFlags.WidthStretch);

            changed |= ConditionRow("Switch##a", PageCondition.UsesSwitchA, ref flags);
            changed |= NamePicker.Number("##switch_a", ref switchA, switches, after);
            Trailing("is ON");
            ImGui.EndDisabled();

            changed |= ConditionRow("Switch##b", PageCondition.UsesSwitchB, ref flags);
            changed |= NamePicker.Number("##switch_b", ref switchB, switches, after);
            Trailing("is ON");
            ImGui.EndDisabled();

            changed |= ConditionRow("Variable", PageCondition.UsesVariable, ref flags);
            changed |= NamePicker.Number("##variable", ref variable, work.Records(DbSections.Variables), after);
            Trailing("is");
            var compared = new OptionRow(inner);
            compared.Place(NumberWidth);
            ImGui.SetNextItemWidth(NumberWidth);
            changed |= NumberInput("##value", ref value, game.Runtime.Note(Measure.Variable, value));
            if (db.Is2003)
            {
                compared.Place(NumberWidth);
                ImGui.SetNextItemWidth(Fill);
                changed |= Dropdown("##comparison", ref comparison, Comparisons);
            }
            else Trailing("or higher");
            ImGui.EndDisabled();

            changed |= ConditionRow("Item", PageCondition.UsesItem, ref flags);
            changed |= NamePicker.Number("##item", ref item, work.Records(DbSections.Items), after);
            Trailing("exists");
            ImGui.EndDisabled();

            changed |= ConditionRow("Actor", PageCondition.UsesActor, ref flags);
            changed |= NamePicker.Number("##actor", ref actor, work.Records(DbSections.Actors), after);
            Trailing("exists");
            ImGui.EndDisabled();

            changed |= ConditionRow(db.Is2003 ? "Timer 1" : "Timer", PageCondition.UsesTimer, ref flags);
            changed |= Seconds("##timer", ref timer);
            ImGui.EndDisabled();

            if (db.Is2003)
            {
                changed |= ConditionRow("Timer 2", PageCondition.UsesTimer2, ref flags);
                changed |= Seconds("##timer2", ref timer2);
                ImGui.EndDisabled();
            }
            ImGui.EndTable();
        }
        if (!changed) return;
        _selectedPage = page.Number;
        var before = ev.Clone();
        page.Condition = new PageCondition(flags, switchA, switchB, variable, value, item, actor, Math.Max(0, timer), Math.Max(0, timer2), comparison);
        Commit(map, ev, before);
    }

    private void DrawPageOptions(Game game, Map map, MapEvent ev, EventPage page)
    {
        GroupTitle("Options");
        int trigger = page.Trigger, layer = page.Layer, animation = page.AnimationType, moveType = page.MoveType, speed = page.MoveSpeed, frequency = page.MoveFrequency;
        bool noOverlap = page.NoOverlap, set = false;
        if (BeginFacts("##page_form", PageLabel))
        {
            FactName("Movement type", framed: true);
            ImGui.SetNextItemWidth(Fill);
            set |= Dropdown("##move_type", ref moveType, EventPage.MoveTypeNames);
            FactName("Frequency", framed: true);
            bool beside = ImGui.GetContentRegionAvail().X >= NumberWidth + ImGui.GetStyle().ItemSpacing.X + ButtonWidth("Set custom route...");
            ImGui.SetNextItemWidth(NumberWidth);
            set |= Dropdown("##frequency", ref frequency, Frequencies, first: 1);
            if (page.MoveType == EventPage.CustomRoute)
            {
                if (beside) ImGui.SameLine();
                else FactName("", framed: true);
                ImGui.EndDisabled();
                bool route = ImGui.Button("Set custom route...");
                ImGui.BeginDisabled(Locked);
                if (route)
                {
                    var own = page.Route(game.Encoding);
                    _routeDraft = new MoveRoute { Steps = [.. own.Steps], Repeats = own.Repeats, Skips = own.Skips };
                    _pageRoute.Reset();
                    _openRoute = true;
                }
            }
            FactName("Trigger", framed: true);
            ImGui.SetNextItemWidth(Fill);
            set |= Dropdown("##trigger", ref trigger, EventPage.TriggerNames);
            FactName("Priority", framed: true);
            ImGui.SetNextItemWidth(Fill);
            set |= Dropdown("##layer", ref layer, EventPage.LayerNames);
            FactName("", framed: true);
            set |= ImGui.Checkbox("Forbid event overlap", ref noOverlap);
            FactName("Animation type", framed: true);
            ImGui.SetNextItemWidth(Fill);
            set |= Dropdown("##animation", ref animation, EventPage.AnimationNames);
            FactName("Movement speed", framed: true);
            ImGui.SetNextItemWidth(Fill);
            set |= Dropdown("##speed", ref speed, EventPage.SpeedNames, first: 1);
            EndFacts();
        }
        if (!set) return;
        var before = ev.Clone();
        (page.Trigger, page.Layer, page.NoOverlap, page.AnimationType, page.MoveType) = (trigger, layer, noOverlap, animation, moveType);
        (page.MoveSpeed, page.MoveFrequency) = (speed, frequency);
        Commit(map, ev, before);
    }

    private void DrawPageGraphic(Map map, MapEvent ev, EventPage page)
    {
        GroupTitle("Graphic");
        string charSet = page.CharSet;
        bool translucent = page.Translucent;
        ImGui.SetNextItemWidth(Fill);
        if (NamePicker.File("##charset", ref charSet, work, "CharSet", "(Tileset)", work.Previews.CharSetNote(work.Game!, charSet)))
        {
            var before = ev.Clone();
            if (charSet.Length == 0 || page.CharSet.Length == 0) page.CharIndex = 0;
            page.CharSet = work.Stored(charSet);
            Commit(map, ev, before, merge: false);
        }
        if (GraphicPreview(page)) _focusGraphic = true;
        ImGui.SameLine();
        if (ImGui.Checkbox("Transparent", ref translucent))
        {
            var before = ev.Clone();
            page.Translucent = translucent;
            Commit(map, ev, before);
        }
        if (_scene is { } inline) DrawGraphicPicker(inline, map, ev, page,
            new Vector2(ImGui.GetContentRegionAvail().X - (ImGui.GetScrollMaxY() > 0f ? 0f : ImGui.GetStyle().ScrollbarSize), float.MaxValue));
    }

    private void DrawRouteDialog(Game game, Map map, MapEvent ev, EventPage page)
    {
        OpenAsked("Move route", ref _openRoute);
        if (!BeginGrowing("Move route", "move_route", out var grown)) return;
        if (_routeDraft is not { } draft)
        {
            ImGui.CloseCurrentPopup();
            EndGrowing("move_route", grown);
            ImGui.EndPopup();
            return;
        }
        bool repeats = draft.Repeats, skips = draft.Skips;
        _pageRoute.Draw("##page_route", draft.Steps, game, work, ref repeats, ref skips, grown);
        (draft.Repeats, draft.Skips) = (repeats, skips);
        ImGui.Spacing();
        ImGui.BeginDisabled(Locked);
        bool apply = Theme.PrimaryButton("OK", DialogButton);
        ImGui.EndDisabled();
        if (apply || !Locked && EnterInBox())
        {
            var before = ev.Clone();
            page.SetRoute(draft, game.Encoding);
            Commit(map, ev, before, merge: false);
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        CancelButton();
        EndGrowing("move_route", grown);
        ImGui.EndPopup();
    }

    private static bool Seconds(string id, ref int seconds)
    {
        int minutes = seconds / 60, rest = seconds % 60;
        float inner = InnerGap;
        ImGui.PushID(id);
        var row = new OptionRow(inner);
        row.Place(ShortNumberWidth + inner + TextWidth("min"));
        ImGui.SetNextItemWidth(ShortNumberWidth);
        bool changed = WholeNumber("##min", ref minutes);
        Trailing("min");
        row.Place(ShortNumberWidth + inner + TextWidth("sec or less"));
        ImGui.SetNextItemWidth(ShortNumberWidth);
        changed |= WholeNumber("##sec", ref rest);
        ImGui.SameLine(0, inner);
        TextFitted("sec or less");
        ImGui.PopID();
        return changed && Changes(ref seconds, PlayerLimits.Seconds(minutes, rest));
    }
}
