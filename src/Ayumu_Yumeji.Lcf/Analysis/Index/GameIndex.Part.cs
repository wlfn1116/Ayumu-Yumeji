using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private readonly record struct Entry(int Id, Use Use);

    private sealed partial class Part(Encoding encoding, bool is2003, Shared shared, TextPart.Collector texts)
    {
        public readonly List<Entry> Switches = [], Variables = [], Strings = [], Items = [], Actors = [], Skills = [], States = [], Calls = [];
        public readonly List<RangeUse> SwitchRanges = [], VariableRanges = [], StringRanges = [];
        public readonly List<MapLink> Links = [];
        public readonly List<CommandPlace> VariableLinks = [];
        public readonly List<LoopBreak> LoopBreaks = [];
        public readonly List<WeatherUse> Weathers = [];
        public readonly List<VariableTeleport> VariableTeleports = [];
        public readonly List<CalledTeleport> Called = [];
        public readonly GuardTable Guards = new();
        public readonly List<Assignment> Assignments = [];
        public readonly List<int> BattleCalls = [];
        public readonly List<int> PointMaps = [];
        public readonly HashSet<int> MapPictures = [];
        public readonly List<(int Map, int Events, int Width, int Height)> Sizes = [];
        public readonly List<(int Map, int Chipset)> Chipsets = [];
        public int Events, Commands, CommandTexts;
        public bool Failed;
        public HashSet<int>? ArrivedIds;
        private TextPart? _text;

        public void Finish()
        {
            foreach (var table in Tables) InOrder(table, entry => entry.Use.At);
            InOrder(SwitchRanges, range => range.At);
            InOrder(VariableRanges, range => range.At);
            InOrder(StringRanges, range => range.At);
            InOrder(Links, link => link.At);
            InOrder(VariableLinks, at => at);
            InOrder(LoopBreaks, loop => loop.At);
            InOrder(Weathers, weather => weather.At);
            _text = texts.Take();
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

        public PartInfo Info(int map) =>
            new(map, Failed, VariableTeleports.Count, Called.Count, Assignments.Count, CommandTexts, _text, Events, Commands, Guards.ToArray(),
                ArrivedIds == null ? [] : [.. ArrivedIds.Order()], [.. PointMaps.Distinct()], [.. BattleCalls.Distinct()], [.. MapPictures]);

        public void Name(int map, int ev, string name)
        {
            if (name.Length > 0) texts.Add(new CommandPlace(map, ev, 0, -1), EventName, encoding.GetBytes(name));
        }

        private List<Entry>[] Tables => [Switches, Variables, Strings, Items, Actors, Skills, States, Calls];

        public void Take(Part from)
        {
            foreach (var (held, into) in from.Tables.Zip(Tables)) into.AddRange(held);
            SwitchRanges.AddRange(from.SwitchRanges);
            VariableRanges.AddRange(from.VariableRanges);
            StringRanges.AddRange(from.StringRanges);
            LoopBreaks.AddRange(from.LoopBreaks);
            CommandTexts += from.CommandTexts;
        }

        public void Add(List<Entry> to, int id, CommandPlace at, UseKind kind, int op = 0, int value = int.MinValue)
        {
            if (id > 0) to.Add(new Entry(id, new Use(at, kind, (byte)op, value)));
        }

        public void Scan(Map map)
        {
            Sizes.Add((map.Id, map.Events.Count, map.Width, map.Height));
            Chipsets.Add((map.Id, map.ChipsetId));
            Events += map.Events.Count;
            _map = map;
            Alongside(map);
            _callWrites.Clear();
            foreach (var ev in map.Events.Values)
            {
                Name(map.Id, ev.Id, ev.Name);
                (_event, _eventPages) = (ev.Id, null);
                for (int i = 0; i < ev.Pages.Count; i++)
                {
                    var page = ev.Pages[i];
                    var at = new CommandPlace(map.Id, ev.Id, page.Number, -1);
                    PageUses(page, at);
                    _along = page.Trigger != 4;
                    Array.Clear(_on);
                    Page(ev.Pages, i);
                    Scan(page.Commands, map.Id, ev.Id, page.Number, ev.X, ev.Y, root: true);
                }
            }
            (_along, _map) = (false, null);
            _switched.Clear();
            _always.Clear();
            _starts.Clear();
            _startsBy.Clear();
            _callWrites.Clear();
            Page(null, 0);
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
