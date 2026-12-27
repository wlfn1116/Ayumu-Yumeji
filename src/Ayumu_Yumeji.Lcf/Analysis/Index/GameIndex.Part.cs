using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private readonly record struct Entry(int Id, Use Use);

    private sealed class Tables(TextPart.Collector? texts = null)
    {
        public readonly TextPart.Collector Texts = texts ?? new();
        public readonly List<Entry> Switches = [], Variables = [], Strings = [], Items = [], Actors = [], Skills = [], States = [], Calls = [], CommonNames = [];
        public readonly List<Assignment> Assignments = [];
    }

    private sealed record Findings(PartInfo Info, Entry[] Switches, Entry[] Variables, Entry[] Strings, Entry[] Items, Entry[] Actors, Entry[] Skills, Entry[] States, Entry[] Calls,
                                   Entry[] CommonNames, List<Assignment> Assignments, List<RangeUse> SwitchRanges, List<RangeUse> VariableRanges, List<RangeUse> StringRanges,
                                   List<MapLink> Links, List<PickedCall> PickedCalls, List<LoopBreak> LoopBreaks, List<WeatherUse> Weathers,
                                   List<VariableTeleport> VariableTeleports, List<CalledTeleport> Called,
                                   List<(int Map, int Events, int Width, int Height)> Sizes, List<(int Map, int Chipset)> Chipsets);

    private sealed partial class Part(Encoding encoding, bool is2003, Shared shared, Tables tables)
    {
        public readonly List<Entry> Switches = tables.Switches, Variables = tables.Variables, Strings = tables.Strings, Items = tables.Items,
                                    Actors = tables.Actors, Skills = tables.Skills, States = tables.States, Calls = tables.Calls, CommonNames = tables.CommonNames;
        public readonly List<RangeUse> SwitchRanges = [], VariableRanges = [], StringRanges = [];
        public readonly List<MapLink> Links = [];
        public readonly List<PickedCall> PickedCalls = [];
        public readonly List<LoopBreak> LoopBreaks = [];
        public readonly List<WeatherUse> Weathers = [];
        public readonly List<VariableTeleport> VariableTeleports = [];
        public readonly List<CalledTeleport> Called = [];
        public readonly GuardTable Guards = new();
        public readonly List<Assignment> Assignments = tables.Assignments;
        public readonly List<int> BattleCalls = [];
        public readonly List<int> PointMaps = [];
        public readonly HashSet<int> MapPictures = [];
        public readonly HashSet<DbSection> ByVariable = [];
        public readonly List<(int Map, int Events, int Width, int Height)> Sizes = [];
        public readonly List<(int Map, int Chipset)> Chipsets = [];
        public int Events, Commands, CommandTexts;
        public bool Failed;
        public HashSet<int>? ArrivedIds;

        public Findings Finish(int map)
        {
            foreach (var table in UseLists) InOrder(table, entry => entry.Use.At);
            InOrder(SwitchRanges, range => range.At);
            InOrder(VariableRanges, range => range.At);
            InOrder(StringRanges, range => range.At);
            InOrder(Links, link => link.At);
            InOrder(PickedCalls, call => call.At);
            InOrder(LoopBreaks, loop => loop.At);
            InOrder(Weathers, weather => weather.At);
            var info = new PartInfo(map, Failed, VariableTeleports.Count, Called.Count, Assignments.Count, CommandTexts, tables.Texts.Take(), Events, Commands, Guards.ToArray(),
                                    ArrivedIds == null ? [] : [.. ArrivedIds.Order()], [.. PointMaps.Distinct()], [.. BattleCalls.Distinct()], [.. MapPictures], [.. ByVariable]);
            var found = new Findings(info, [.. Switches], [.. Variables], [.. Strings], [.. Items], [.. Actors], [.. Skills], [.. States], [.. Calls],
                                     [.. CommonNames], [.. Assignments], SwitchRanges, VariableRanges, StringRanges, Links, PickedCalls, LoopBreaks, Weathers, VariableTeleports, Called, Sizes, Chipsets);
            foreach (var table in UseLists) table.Clear();
            Assignments.Clear();
            return found;
        }

        private static void InOrder<T>(List<T> list, Func<T, CommandPlace> placeOf)
        {
            bool ordered = true;
            for (int i = 1; i < list.Count && ordered; i++) ordered = placeOf(list[i - 1]).CompareTo(placeOf(list[i])) <= 0;
            if (ordered) return;
            var sorted = list.OrderBy(placeOf).ToList();
            list.Clear();
            list.AddRange(sorted);
        }

        public void Name(int map, int ev, string name)
        {
            if (name.Length > 0) tables.Texts.Add(new CommandPlace(map, ev, 0, -1), EventName, encoding.GetBytes(name));
        }

        private List<Entry>[] UseLists => [Switches, Variables, Strings, Items, Actors, Skills, States, Calls, CommonNames];

        public void Take(Part from)
        {
            foreach (var (held, into) in from.UseLists.Zip(UseLists)) into.AddRange(held);
            SwitchRanges.AddRange(from.SwitchRanges);
            VariableRanges.AddRange(from.VariableRanges);
            StringRanges.AddRange(from.StringRanges);
            PickedCalls.AddRange(from.PickedCalls);
            LoopBreaks.AddRange(from.LoopBreaks);
            ByVariable.UnionWith(from.ByVariable);
            CommandTexts += from.CommandTexts;
        }

        public void Add(List<Entry> to, int id, CommandPlace at, UseKind kind, int op = 0, int value = int.MinValue)
        {
            if (id > 0) to.Add(new Entry(id, new Use(at, kind, (byte)op, value)));
            if (kind == UseKind.Pointer) ByVariable.UnionWith(Numbered);
        }

        public void Scan(Map map)
        {
            Sizes.Add((map.Id, map.Events.Count, map.Width, map.Height));
            Chipsets.Add((map.Id, map.ChipsetId));
            Events += map.Events.Count;
            (_map, _pageCalls) = (map, null);
            Alongside(map);
            _callWrites.Clear();
            foreach (var ev in map.Events.Values)
            {
                Name(map.Id, ev.Id, ev.Name);
                (_ev, _event, _pages) = (ev, ev.Id, []);
                for (_page = 0; _page < ev.Pages.Count; _page++)
                {
                    var page = ev.Pages[_page];
                    var at = new CommandPlace(map.Id, ev.Id, page.Number, -1);
                    PageUses(page, at);
                    _along = page.Trigger != 4;
                    Array.Clear(_on);
                    Scan(page.Commands, at, ev.X, ev.Y, root: true);
                }
            }
            AddLandings();
            (_along, _map, _ev, _pages, _pageCalls, _frame, _switchesBeside) = (false, null, null, [], null, null, null);
            _switched.Clear();
            _always.Clear();
            _starts.Clear();
            _startsBy.Clear();
            _callWrites.Clear();
            _pageWrites.Clear();
            _switchesBy.Clear();
            _scenes.Clear();
            _unrun.Clear();
        }

        public void Uses(Map map)
        {
            foreach (var ev in map.Events.Values)
                foreach (var page in ev.Pages)
                {
                    var at = new CommandPlace(map.Id, ev.Id, page.Number, -1);
                    PageUses(page, at);
                    Uses(page.Commands, at);
                }
        }

        public void Uses(EventCommand[] commands, CommandPlace at)
        {
            for (int line = 0; line < commands.Length; line++) Uses(commands[line], at with { Line = line });
        }

        private void PageUses(EventPage page, CommandPlace at)
        {
            var cond = page.Condition;
            int shows = (cond.Flags & (PageCondition.UsesSwitchA | PageCondition.UsesSwitchB)) != 0 ? (int)page.Shows() : 0;
            if ((cond.Flags & PageCondition.UsesSwitchA) != 0) Add(Switches, cond.SwitchA, at, UseKind.PageCondition, shows);
            if ((cond.Flags & PageCondition.UsesSwitchB) != 0) Add(Switches, cond.SwitchB, at, UseKind.PageCondition, shows);
            if ((cond.Flags & PageCondition.UsesVariable) != 0) Add(Variables, cond.Variable, at, UseKind.PageCondition, 1, cond.Value);
            if ((cond.Flags & PageCondition.UsesItem) != 0) Add(Items, cond.Item, at, UseKind.PageCondition);
            if ((cond.Flags & PageCondition.UsesActor) != 0) Add(Actors, cond.Actor, at, UseKind.PageCondition);
            RouteUses(page.RouteSwitches, at);
        }
    }
}
