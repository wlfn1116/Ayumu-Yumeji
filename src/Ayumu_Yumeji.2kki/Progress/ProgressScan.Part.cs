using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public sealed partial class ProgressScan
{
    private struct Frame
    {
        public int Indent, Then, Else, Var, Value;
        public bool ThenDead, ElseDead, InElse;

        public readonly bool Dead => InElse ? ElseDead : ThenDead;
    }

    private sealed class PageTravel
    {
        public int Event, Page;
        public readonly List<(int Line, int Variable, int Value)> Sets = [];
        public readonly List<(int Line, int Variable, int[] Guard, bool FromCaller)> Uses = [];
        public readonly List<(int Line, int Event, int[] Guard)> Calls = [];
        public readonly HashSet<int> Written = [];
    }

    private sealed class Part(ScanOptions options, IReadOnlySet<int> mapIds, Dictionary<int, HashSet<int>> travelsBy, bool[] scratch)
    {
        public readonly List<Fact> Facts = [];
        public readonly List<Pickup> Pickups = [];
        public readonly int[] Writes = new int[scratch.Length], TravelUses = new int[scratch.Length];
        public readonly Dictionary<int, Dictionary<int, HashSet<int>>> Named = [], Stepped = [];
        public readonly Dictionary<int, int> EventCounts = [];
        public readonly List<(int Map, int Event, int X, int Y)> Squares = [];
        public readonly Dictionary<int, CommandPlace> FirstWrite = [];
        public readonly HashSet<int> Replays = [];
        public bool Whole = true;

        private static readonly int[] NoGuard = [];
        private readonly List<Frame> _stack = [];
        private int[] _pageGuard = NoGuard;
        private int[]? _guard;
        private PageTravel _page = new();
        private readonly List<PageTravel> _pages = [];
        private readonly HashSet<int> _asked = [];
        private readonly List<int> _atoms = [];
        private int _events;

        private static int SwitchAtom(int id) => Math.Max(id, 0);

        private static int ItemAtom(int id) => -Math.Max(id, 0);

        public void Scan(CommonEvent ce)
        {
            Scan(ce.Commands, 0, ce.Id, 0, ce.UsesSwitch && ce.Trigger != 5 ? [SwitchAtom(ce.SwitchId)] : []);
            End(0, ce.Id);
        }

        public void Scan(int id, Map map)
        {
            foreach (var ev in map.Events.Values)
            {
                _events++;
                if (Skipped(ev.Name)) continue;
                foreach (var page in ev.Pages)
                    if (PageGuard(page.Condition) is { } guard) Scan(page.Commands, id, ev.Id, page.Number, guard);
                Squares.Add((id, ev.Id, ev.X, ev.Y));
                NoteReplays(ev);
            }
        }

        private bool Skipped(string name)
        {
            foreach (string part in options.SkipEventNames)
                if (name.Contains(part, StringComparison.Ordinal)) return true;
            return false;
        }

        private int[]? PageGuard(PageCondition cond)
        {
            bool a = (cond.Flags & PageCondition.UsesSwitchA) != 0, b = (cond.Flags & PageCondition.UsesSwitchB) != 0, item = (cond.Flags & PageCondition.UsesItem) != 0;
            if ((a && cond.SwitchA == options.DebugSwitch) || (b && cond.SwitchB == options.DebugSwitch) || (item && cond.Item == options.DebugItem)) return null;
            if (!a && !b && !item) return NoGuard;
            _atoms.Clear();
            foreach (int atom in (ReadOnlySpan<int>)[a ? SwitchAtom(cond.SwitchA) : 0, b ? SwitchAtom(cond.SwitchB) : 0, item ? ItemAtom(cond.Item) : 0])
                if (atom != 0 && !_atoms.Contains(atom)) _atoms.Add(atom);
            return [.. _atoms];
        }

        private int[] Guard()
        {
            if (_guard != null) return _guard;
            List<int>? atoms = null;
            foreach (var frame in _stack)
            {
                int atom = frame.InElse ? frame.Else : frame.Then;
                if (atom == 0 || Array.IndexOf(_pageGuard, atom) >= 0 || atoms?.Contains(atom) == true) continue;
                (atoms ??= [.. _pageGuard]).Add(atom);
            }
            return _guard = atoms == null ? _pageGuard : [.. atoms];
        }

        private Frame Open(EventCommand c)
        {
            var frame = new Frame { Indent = c.Indent };
            bool first = c.Arg(2) == 0;
            switch (c.Arg(0))
            {
                case 0 when c.Arg(1) == options.DebugSwitch:
                case 4 when c.Arg(1) == options.DebugItem:
                    if (first) frame.ThenDead = true;
                    else frame.ElseDead = true;
                    break;
                case 0:
                    if (first) frame.Then = SwitchAtom(c.Arg(1));
                    else frame.Else = SwitchAtom(c.Arg(1));
                    break;
                case 4:
                    if (first) frame.Then = ItemAtom(c.Arg(1));
                    else frame.Else = ItemAtom(c.Arg(1));
                    break;
                case 1 when c.Arg(2) == 0 && c.Arg(4) == 0:
                    (frame.Var, frame.Value) = (c.Arg(1), c.Arg(3));
                    break;
            }
            return frame;
        }

        private int Known(int variable)
        {
            for (int i = _stack.Count - 1; i >= 0; i--)
                if (!_stack[i].InElse && _stack[i].Var == variable) return _stack[i].Value;
            return 0;
        }

        private void Scan(EventCommand[] commands, int map, int ev, int page, int[] pageGuard)
        {
            _stack.Clear();
            (_pageGuard, _guard, _page.Event, _page.Page) = (pageGuard, null, ev, page);
            _page.Sets.Clear();
            _page.Written.Clear();
            _asked.Clear();
            foreach (int atom in pageGuard)
                if (atom > 0 && _asked.Add(atom)) Facts.Add(new Fact(Kind.SwitchAsked, atom, 0, NoGuard, new CommandPlace(map, ev, page, -1)));

            for (int line = 0; line < commands.Length; line++)
            {
                var c = commands[line];
                Leave(c);
                if (c.Code is Cmd.Else or Cmd.EndBranch) continue;
                bool dead = false;
                foreach (var frame in _stack) dead |= frame.Dead;
                var at = new CommandPlace(map, ev, page, line);
                if (c.Code == Cmd.Branch)
                {
                    if (!dead && c.Arg(0) == 0 && c.Arg(1) != options.DebugSwitch && _asked.Add(c.Arg(1))) Facts.Add(new Fact(Kind.SwitchAsked, c.Arg(1), 0, Guard(), at));
                    _stack.Add(dead ? new Frame { Indent = c.Indent, ThenDead = true, ElseDead = true } : Open(c));
                    _guard = null;
                }
                else if (!dead) Read(commands, c, at);
            }
            if (_page.Uses.Count == 0 && _page.Calls.Count == 0) return;
            _pages.Add(_page);
            _page = new PageTravel();
        }

        private void Leave(EventCommand c)
        {
            while (_stack.Count > 0)
            {
                var top = _stack[^1];
                if (c.Indent > top.Indent) return;
                _guard = null;
                if (c.Code == Cmd.Else && c.Indent == top.Indent && !top.InElse)
                {
                    top.InElse = true;
                    _stack[^1] = top;
                    return;
                }
                _stack.RemoveAt(_stack.Count - 1);
            }
        }

        private void Read(EventCommand[] commands, EventCommand c, CommandPlace at)
        {
            if (c.PartyTarget is { } to) Facts.Add(new Fact(Kind.Teleport, to.Map, 0, Guard(), at));
            else if (c.PartyMapVariable is > 0 and int by) TravelBy(by, at.Line);
            switch (c.Code)
            {
                case Cmd.Switch when c.Arg(0) <= 1 && c.Arg(1) > 0:
                    int last = c.Arg(0) == 1 ? c.Arg(2) : c.Arg(1);
                    if (c.Arg(3) != 1) Facts.Add(new Fact(Kind.SwitchOn, c.Arg(1), last, Guard(), at));
                    if (c.Arg(3) != 0) Facts.Add(new Fact(Kind.SwitchOff, c.Arg(1), last, Guard(), at));
                    break;
                case Cmd.Item when c.Arg(1) == 0 && c.Arg(2) != options.DebugItem:
                    Facts.Add(new Fact(c.Arg(0) == 0 ? Kind.ItemAdd : Kind.ItemRemove, c.Arg(2), 0, Guard(), at));
                    if (c.Arg(0) == 0) FindPickup(commands, at.Line, at);
                    break;
                case Cmd.Skills when c.Arg(0) != 2:
                    int skill = c.Arg(3) == 0 ? c.Arg(4) : Known(c.Arg(4));
                    if (skill > 0) Facts.Add(new Fact(c.Arg(2) == 0 ? Kind.Learn : Kind.Forget, c.Arg(0) == 1 ? c.Arg(1) : 0, skill, Guard(), at));
                    break;
                case Cmd.CallEvent when c.Arg(0) == 0:
                    Facts.Add(new Fact(Kind.Call, c.Arg(1), 0, Guard(), at));
                    if (travelsBy.TryGetValue(c.Arg(1), out var variables))
                        foreach (int variable in variables) TravelBy(variable, at.Line);
                    break;
                case Cmd.CallEvent when c.Arg(0) == 1 && at.Map != 0:
                    _page.Calls.Add((at.Line, c.Arg(1) == MapEvent.This ? at.Event : c.Arg(1), Guard()));
                    break;
                case Cmd.Variable when c.Arg(0) == 0 && c.Arg(1) > 0 && c.Arg(1) < Writes.Length:
                    Write(c, at);
                    break;
            }
        }

        private void TravelBy(int variable, int line)
        {
            if (variable < TravelUses.Length) TravelUses[variable]++;
            _page.Uses.Add((line, variable, Guard(), !_page.Written.Contains(variable)));
        }

        private void Write(EventCommand c, CommandPlace at)
        {
            int target = c.Arg(1);
            Writes[target]++;
            if (at.Map != 0) FirstWrite[target] = FirstWrite.TryGetValue(target, out var known) ? Earlier(known, at) : at;
            _page.Written.Add(target);
            if (c.Arg(4) != 0) return;
            bool noted = at.Map != 0 && !scratch[target];
            if (c.Arg(3) == 0 && mapIds.Contains(c.Arg(5)))
            {
                _page.Sets.Add((at.Line, target, c.Arg(5)));
                if (noted) Note(Named, at.Map, target, c.Arg(5));
            }
            else if (noted && c.Arg(3) is 1 or 2 && c.Arg(5) is >= 1 and <= 20) Note(Stepped, at.Map, target, c.Arg(3) == 1 ? c.Arg(5) : -c.Arg(5));
        }

        private static void Note(Dictionary<int, Dictionary<int, HashSet<int>>> into, int map, int variable, int value)
        {
            if (!into.TryGetValue(map, out var byVariable)) into[map] = byVariable = [];
            if (!byVariable.TryGetValue(variable, out var values)) byVariable[variable] = values = [];
            values.Add(value);
        }

        private void NoteReplays(MapEvent ev)
        {
            for (int i = 1; i < ev.Pages.Count; i++)
            {
                var cond = ev.Pages[i].Condition;
                if ((cond.Flags & PageCondition.UsesSwitchA) != 0) Note(cond.SwitchA, i);
                if ((cond.Flags & PageCondition.UsesSwitchB) != 0) Note(cond.SwitchB, i);
            }

            void Note(int id, int before)
            {
                for (int i = 0; i < before; i++)
                    if (ev.Pages[i] is { Trigger: EventPage.Autorun } page && !Asks(page.Condition, id)) Replays.Add(id);
            }

            static bool Asks(PageCondition cond, int id) =>
                ((cond.Flags & PageCondition.UsesSwitchA) != 0 && cond.SwitchA == id) || ((cond.Flags & PageCondition.UsesSwitchB) != 0 && cond.SwitchB == id);
        }

        private void FindPickup(EventCommand[] commands, int line, CommandPlace at)
        {
            int found = 0, distance = int.MaxValue, actor = 0, indent = commands[line].Indent;
            for (int i = Math.Max(0, line - 3); i < Math.Min(commands.Length, line + 5); i++)
            {
                var c = commands[i];
                if (c.Indent != indent || i == line) continue;
                if (c.Code == Cmd.Switch && c.Arg(0) == 0 && c.Arg(3) == 0 && Math.Abs(i - line) < distance)
                    (found, distance) = (c.Arg(1), Math.Abs(i - line));
                else if (c.Code == Cmd.Level && c.Arg(0) == 1 && c.Arg(2) == 0 && c.Arg(3) == 0 && c.Arg(4) == 1) actor = c.Arg(1);
            }
            if (found > 0 && actor > 0) Pickups.Add(new Pickup(commands[line].Arg(2), found, actor, at));
        }

        public void End(int map, int commonEvent)
        {
            if (map != 0) EventCounts[map] = _events;
            _events = 0;
            if (_pages.Count == 0) return;
            var byEvent = new Dictionary<int, HashSet<int>>();
            void Note(int ev, int variable)
            {
                if (!byEvent.TryGetValue(ev, out var set)) byEvent[ev] = set = [];
                set.Add(variable);
            }
            foreach (var page in _pages)
                foreach (var use in page.Uses)
                    if (use.FromCaller) Note(page.Event, use.Variable);
            for (int round = 0; round < 3; round++)
                foreach (var page in _pages)
                    foreach (var call in page.Calls)
                    {
                        if (!byEvent.TryGetValue(call.Event, out var theirs)) continue;
                        foreach (int variable in theirs.ToArray())
                        {
                            if (page.Uses.Any(u => u.Line == call.Line && u.Variable == variable)) continue;
                            bool fromCaller = !page.Written.Contains(variable);
                            page.Uses.Add((call.Line, variable, call.Guard, fromCaller));
                            if (fromCaller) Note(page.Event, variable);
                        }
                    }
            foreach (var page in _pages)
                foreach (var use in page.Uses)
                    foreach (var set in page.Sets)
                        if (set.Variable == use.Variable && set.Line < use.Line && set.Value != map)
                            Facts.Add(new Fact(Kind.Teleport, set.Value, 0, use.Guard, new CommandPlace(map, map == 0 ? commonEvent : page.Event, page.Page, use.Line)));
            _pages.Clear();
        }
    }
}
