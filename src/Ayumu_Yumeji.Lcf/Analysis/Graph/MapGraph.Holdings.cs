using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapGraph
{
    private sealed class Holdings
    {
        private readonly List<Assignment> _all, _runs = [], _pointed = [];
        private readonly Dictionary<int, (int First, int Last)> _single = [];
        private readonly int[] _next;
        private readonly Dictionary<int, Numbers> _held = [];
        private readonly Func<CommandPlace, bool> _counts;
        private readonly int _mostPointed;

        public Holdings(GameIndex index, Func<CommandPlace, bool> counts, int mostPointed)
        {
            (_all, _next, _counts, _mostPointed) = (index.Assignments, new int[index.Assignments.Count], counts, mostPointed);
            var all = CollectionsMarshal.AsSpan(_all);
            for (int i = 0; i < all.Length; i++)
            {
                ref readonly var a = ref all[i];
                if (a.ByPointer) _pointed.Add(a);
                else if (a.First != a.Last) _runs.Add(a);
                else
                {
                    ref var chain = ref CollectionsMarshal.GetValueRefOrAddDefault(_single, a.First, out bool known);
                    if (known) _next[chain.Last] = i;
                    else chain.First = i;
                    (chain.Last, _next[i]) = (i, -1);
                }
            }
        }

        public Numbers Of(int variable)
        {
            if (!_held.TryGetValue(variable, out var numbers)) _held[variable] = numbers = new Numbers();
            return numbers;
        }

        public IReadOnlyDictionary<int, Numbers> Settled => _held;

        private Numbers Written(Assignment a)
        {
            if (a.Op != 0) return Numbers.Any();
            switch (a.Operand)
            {
                case 0: return Numbers.Of(a.X, a.X);
                case 3: return Numbers.Of(a.X, a.Y);
                case 1: return Of(a.X);
                case 2:
                    var pointer = Of(a.X);
                    if (pointer.Anything || pointer.Size > _mostPointed) return Numbers.Any();
                    var all = new Numbers();
                    foreach (var (from, to) in pointer.Runs.ToArray())
                        for (int variable = from; variable <= to; variable++) all.Add(Of(variable));
                    return all;
                case Assignment.Here: return new Numbers();
                default: return Numbers.Any();
            }
        }

        public void Settle()
        {
            for (int round = 0; ; round++)
            {
                if (round == 100)
                {
                    foreach (var numbers in _held.Values) numbers.Add(Numbers.Any());
                    return;
                }
                bool changed = false;
                int known = _held.Count;
                foreach (var (variable, numbers) in _held.ToArray())
                {
                    if (numbers.Anything) continue;
                    if (_single.TryGetValue(variable, out var chain))
                        for (int i = chain.First; i >= 0; i = _next[i])
                            if (_counts(_all[i].At)) changed |= numbers.Add(Written(_all[i]));
                    foreach (var a in _runs)
                        if (Math.Min(a.First, a.Last) <= variable && variable <= Math.Max(a.First, a.Last) && _counts(a.At)) changed |= numbers.Add(Written(a));
                    foreach (var a in _pointed)
                        if ((a.First < 0 || Of(a.First).Contains(variable)) && _counts(a.At)) changed |= numbers.Add(Written(a));
                }
                if (!changed && _held.Count == known) return;
            }
        }
    }
}
