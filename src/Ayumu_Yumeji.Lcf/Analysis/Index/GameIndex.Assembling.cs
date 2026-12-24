using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed record PartInfo(int Map, bool Failed, int Teleports, int Called, int Assignments, int CommandTexts, TextPart? Text,
                                   int Events, int Commands, Guard[] Guards, int[] Arrived, int[] PointMaps, int[] BattleCalls, int[] MapPictures);

    private readonly record struct Slot(int Map, Part? Fresh, int Old);

    private sealed class Assembler
    {
        private readonly GameIndex _index = new();
        private readonly GameIndex? _before;
        private readonly PartInfo[]? _old;
        private readonly Slot[] _slots;
        private readonly PartInfo[] _infos;
        private readonly bool[] _gone;
        private readonly GuardTable _guards = new();
        private readonly int[][] _numbers;
        private readonly int[]? _moved;

        public Assembler(Slot[] slots, GameIndex? before)
        {
            (_slots, _before, _old) = (slots, before, before?._kept?.Parts);
            _infos = [.. slots.Select(slot => slot.Fresh?.Info(slot.Map) ?? _old![slot.Old])];
            _gone = Gone();
            (_numbers, _moved) = NumberGuards();
        }

        private bool[] Gone()
        {
            if (_old == null) return [];
            bool[] gone = new bool[Math.Max(_old[^1].Map, _slots[^1].Map) + 1];
            foreach (var info in _old) gone[info.Map] = true;
            foreach (var slot in _slots)
                if (slot.Fresh == null) gone[slot.Map] = false;
            return gone;
        }

        private (int[][] Numbers, int[]? Moved) NumberGuards()
        {
            int[][] numbers = new int[_slots.Length][];
            var used = new GuardTable();
            int[] moved = new int[_before?.Guards.Length ?? 0];
            Array.Fill(moved, -1);
            foreach (var guard in _before?.Guards ?? []) used.Id(guard);
            for (int i = 0; i < numbers.Length; i++)
            {
                var guards = _infos[i].Guards;
                numbers[i] = [.. guards.Select(_guards.Id)];
                if (_slots[i].Fresh != null) continue;
                for (int k = 1; k < guards.Length; k++) moved[used.Id(guards[k])] = numbers[i][k];
            }
            for (int guard = 0; guard < moved.Length; guard++)
                if (moved[guard] >= 0 && moved[guard] != guard) return (numbers, moved);
            return (numbers, null);
        }

        public GameIndex Assemble(Kept? basis)
        {
            Parallel.Invoke(Workers.Options(),
                () => Join(index => index.Switches, part => part.Switches),
                () => Join(index => index.Variables, part => part.Variables),
                () => Join(index => index.Strings, part => part.Strings),
                () => Join(index => index.Items, part => part.Items),
                () => Join(index => index.Actors, part => part.Actors),
                () => Join(index => index.Skills, part => part.Skills),
                () => Join(index => index.States, part => part.States),
                () => Join(index => index.CommonEventCalls, part => part.Calls, guarded: true),
                () => Join(index => index.SwitchRanges, part => part.SwitchRanges, range => range.At),
                () => Join(index => index.VariableRanges, part => part.VariableRanges, range => range.At),
                () => Join(index => index.StringRanges, part => part.StringRanges, range => range.At),
                () => Join(index => index.Links, part => part.Links, link => link.At, (link, numbers) => link.Guard == 0 ? link : link with { Guard = Number(numbers, link.Guard) }),
                () => Join(index => index.VariableLinks, part => part.VariableLinks, at => at),
                () => Join(index => index.LoopBreaks, part => part.LoopBreaks, loop => loop.At),
                () => Join(index => index.Weathers, part => part.Weathers, weather => weather.At),
                () => Chain(index => index.VariableTeleports, part => part.VariableTeleports, info => info.Teleports,
                            (teleport, numbers) => teleport.Guard == 0 ? teleport : teleport with { Guard = Number(numbers, teleport.Guard) }),
                () => Chain(index => index.CalledTeleports, part => part.Called, info => info.Called,
                            (called, numbers) => called.Guard == 0 ? called : called with { Guard = Number(numbers, called.Guard) }),
                () => Chain(index => index.Assignments, part => part.Assignments, info => info.Assignments),
                AddTotals,
                AddMaps);
            _index.MapCount = _slots.Length - 1 - _index.Failed.Count;
            _index.Guards = _guards.ToArray();
            _index.TextParts = [.. _infos.Select(info => info.Text).OfType<TextPart>()];
            if (basis != null) _index._kept = basis with { Parts = _infos };
            return _index;
        }

        private void Join(Func<GameIndex, Dictionary<int, List<Use>>> of, Func<Part, List<Entry>> held, bool guarded = false)
        {
            var counts = new Dictionary<int, (int Count, Use Last)>();
            foreach (var slot in _slots)
                if (slot.Fresh is { } part)
                    foreach (var (id, use) in held(part))
                    {
                        ref var so = ref CollectionsMarshal.GetValueRefOrAddDefault(counts, id, out _);
                        if (so.Count == 0 || so.Last != use) so = (so.Count + 1, use);
                    }
            var fresh = new Dictionary<int, List<Use>>(counts.Count);
            foreach (var (id, (count, _)) in counts) fresh[id] = new List<Use>(count);
            for (int i = 0; i < _slots.Length; i++)
                if (_slots[i].Fresh is { } part)
                    foreach (var (id, use) in held(part))
                    {
                        var list = fresh[id];
                        var numbered = guarded && use.Value > 0 ? use with { Value = _numbers[i][use.Value] } : use;
                        if (list.Count == 0 || list[^1] != numbered) list.Add(numbered);
                    }
            JoinUses(of(_index), _before == null ? null : of(_before), fresh, _gone, guarded ? _moved : null);
        }

        private void Join<T>(Func<GameIndex, List<T>> of, Func<Part, List<T>> held, Func<T, CommandPlace> placeOf, Func<T, int[], T>? renumber = null)
        {
            var fresh = new List<T>(_slots.Sum(slot => slot.Fresh is { } part ? held(part).Count : 0));
            for (int i = 0; i < _slots.Length; i++)
                if (_slots[i].Fresh is { } part)
                    foreach (var item in held(part)) fresh.Add(renumber == null ? item : renumber(item, _numbers[i]));
            of(_index).AddRange(JoinSorted(_before == null ? null : of(_before), placeOf, _gone, fresh, renumber == null || _moved == null ? null : item => renumber(item, _moved)));
        }

        private void Chain<T>(Func<GameIndex, List<T>> of, Func<Part, List<T>> held, Func<PartInfo, int> count, Func<T, int[], T>? renumber = null)
        {
            var (to, before) = (of(_index), _before == null ? null : of(_before));
            int[] start = _old == null ? [] : Starts(_old, count);
            to.EnsureCapacity(_infos.Sum(count));
            for (int i = 0; i < _slots.Length; i++)
                if (_slots[i].Fresh is { } part)
                    foreach (var item in held(part)) to.Add(renumber == null ? item : renumber(item, _numbers[i]));
                else
                    foreach (var item in CollectionsMarshal.AsSpan(before).Slice(start[_slots[i].Old], count(_infos[i])))
                        to.Add(renumber == null || _moved == null ? item : renumber(item, _moved));
        }

        private static int[] Starts(PartInfo[] parts, Func<PartInfo, int> count)
        {
            var start = new int[parts.Length + 1];
            for (int i = 0; i < parts.Length; i++) start[i + 1] = start[i] + count(parts[i]);
            return start;
        }

        private void AddTotals()
        {
            foreach (var info in _infos)
            {
                _index.BattleCalls.UnionWith(info.BattleCalls);
                _index.PointMaps.UnionWith(info.PointMaps);
                _index.MapPictures.UnionWith(info.MapPictures);
                _index.EventCount += info.Events;
                _index.CommandCount += info.Commands;
                _index.CommandTexts += info.CommandTexts;
                if (info.Failed) _index.Failed.Add(info.Map);
            }
        }

        private void AddMaps()
        {
            foreach (var slot in _slots)
                if (slot.Fresh is { } part)
                {
                    foreach (var (map, events, width, height) in part.Sizes) _index.MapSizes[map] = (events, width, height);
                    foreach (var (map, chipset) in part.Chipsets) _index.MapChipsets[map] = chipset;
                }
                else
                {
                    if (_before!.MapSizes.TryGetValue(slot.Map, out var size)) _index.MapSizes[slot.Map] = size;
                    if (_before.MapChipsets.TryGetValue(slot.Map, out int chipset)) _index.MapChipsets[slot.Map] = chipset;
                }
        }

        private static int Number(int[] ids, int guard) => ids[guard] >= 0 ? ids[guard] : throw new InvalidOperationException("A guard of a part that is gone.");

        private static void JoinUses(Dictionary<int, List<Use>> into, Dictionary<int, List<Use>>? before, Dictionary<int, List<Use>> fresh, bool[] gone, int[]? remap)
        {
            var keys = new List<int>(fresh.Keys);
            if (before != null)
                foreach (int id in before.Keys)
                    if (!fresh.ContainsKey(id)) keys.Add(id);
            keys.Sort();
            Func<Use, Use>? mend = remap == null ? null : use => use.Value > 0 ? use with { Value = Number(remap, use.Value) } : use;
            foreach (int id in keys)
            {
                fresh.TryGetValue(id, out var add);
                if (before == null || !before.TryGetValue(id, out var was))
                {
                    into[id] = add!;
                    continue;
                }
                bool changes = add != null;
                for (int i = 0; i < was.Count && !changes; i++)
                    changes = gone[was[i].At.Part] || (remap != null && was[i].Value > 0 && remap[was[i].Value] != was[i].Value);
                if (!changes)
                {
                    into[id] = was;
                    continue;
                }
                var joined = JoinSorted(was, use => use.At, gone, add ?? [], mend);
                if (joined.Count > 0) into[id] = joined;
            }
        }

        private static List<T> JoinSorted<T>(List<T>? before, Func<T, CommandPlace> placeOf, bool[] gone, List<T> fresh, Func<T, T>? mend)
        {
            if (before == null) return fresh;
            var joined = new List<T>(before.Count + fresh.Count);
            int next = 0;
            foreach (var item in before)
            {
                var at = placeOf(item);
                if (gone[at.Part]) continue;
                while (next < fresh.Count && placeOf(fresh[next]).CompareTo(at) < 0) joined.Add(fresh[next++]);
                joined.Add(mend == null ? item : mend(item));
            }
            while (next < fresh.Count) joined.Add(fresh[next++]);
            return joined;
        }
    }
}
