namespace Ayumu_Yumeji.Lcf;

public static partial class ManiacExpression
{
    private sealed class UseCollector
    {
        private readonly SortedSet<int> readVariables = [];
        private readonly SortedSet<int> readSwitches = [];
        private readonly SortedSet<int> readItems = [];
        private readonly SortedSet<int> readActors = [];
        private readonly SortedSet<int> readEvents = [];
        private readonly SortedSet<int> writeVariables = [];
        private readonly SortedSet<int> writeSwitches = [];
        private readonly SortedSet<ExpressionKind> byNumber = [];
        private readonly SortedSet<ExpressionKind> writtenByNumber = [];
        private readonly List<ExpressionRun> runs = [];

        public ExpressionUses Result() =>
            new(readVariables.ToArray(), readSwitches.ToArray(), readItems.ToArray(), readActors.ToArray(), readEvents.ToArray(), writeVariables.ToArray(),
                writeSwitches.ToArray(), byNumber.ToArray(), writtenByNumber.ToArray(), runs.ToArray());

        public void Visit(Node node)
        {
            var kids = node.Kids;
            switch (node.Op)
            {
                case Op.Var:
                    Indexed(kids[0], ExpressionKind.Variable, readVariables);
                    break;
                case Op.Switch:
                    Indexed(kids[0], ExpressionKind.Switch, readSwitches);
                    break;
                case Op.VarIndirect or Op.SwitchIndirect:
                    Indexed(kids[0], ExpressionKind.Variable, readVariables);
                    byNumber.Add(node.Op == Op.VarIndirect ? ExpressionKind.Variable : ExpressionKind.Switch);
                    break;
                case var assign when IsAssignment(assign):
                    VisitTarget(kids[0], assign != Op.AssignInplace);
                    Visit(kids[1]);
                    return;
                case Op.Function when node.Value >= FirstArrayFunction && node.Value < Functions.Length:
                    if (Known(kids[0]) is { } first && Known(kids[1]) is { } length and > 0) Run(ExpressionKind.Variable, first, (int)Math.Min(int.MaxValue, first + length - 1L), readVariables, false);
                    byNumber.Add(ExpressionKind.Variable);
                    break;
                case Op.Function when node.Value == ItemFunction:
                    Indexed(kids[0], ExpressionKind.Item, readItems);
                    break;
                case Op.Function when node.Value == EventFunction:
                    Take(kids[0], ExpressionKind.Event, readEvents, false);
                    break;
                case Op.Function when node.Value == ActorFunction:
                    Indexed(kids[0], ExpressionKind.Actor, readActors);
                    break;
            }
            foreach (var kid in kids) Visit(kid);
        }

        public void VisitTarget(Node target, bool alsoRead)
        {
            var (index, picked) = (target.Kids[0], target.Op is Op.Var or Op.VarIndirect ? ExpressionKind.Variable : ExpressionKind.Switch);
            var (written, read) = picked == ExpressionKind.Variable ? (writeVariables, readVariables) : (writeSwitches, readSwitches);
            if (target.Op is Op.VarIndirect or Op.SwitchIndirect)
            {
                Indexed(index, ExpressionKind.Variable, readVariables);
                byNumber.Add(picked);
                writtenByNumber.Add(picked);
            }
            else if (!Indexed(index, picked, written, write: true)) writtenByNumber.Add(picked);
            else if (alsoRead) Indexed(index, picked, read);
            Visit(index);
        }

        private bool Indexed(Node index, ExpressionKind kind, SortedSet<int> ids, bool write = false)
        {
            if (!IsPlain(index)) byNumber.Add(kind);
            return Take(index, kind, ids, write);
        }

        private bool Take(Node index, ExpressionKind kind, SortedSet<int> ids, bool write)
        {
            if (index.Op == Op.Array) return index.Kids.Aggregate(true, (all, kid) => Take(kid, kind, ids, write) && all);
            if (index.Op == Op.Range && Known(index.Kids[0]) is { } first && Known(index.Kids[1]) is { } last) Run(kind, Math.Min(first, last), Math.Max(first, last), ids, write);
            else if (Known(index) is { } id) Run(kind, id, id, ids, write);
            else return false;
            return true;
        }

        private void Run(ExpressionKind kind, int first, int last, SortedSet<int> ids, bool write)
        {
            if (first < last && kind is ExpressionKind.Variable or ExpressionKind.Switch) runs.Add(new ExpressionRun(kind, first, last, write));
            else
                for (long id = Math.Max(first, 1); id <= Math.Min(last, FileLimits.MostNames); id++) ids.Add((int)id);
        }

        private static int? Known(Node node) => IsLiteral(node.Op) ? node.Value : node is { Op: Op.Array, Kids: [var only] } ? Known(only) : null;
    }
}
