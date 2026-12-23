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

        public ExpressionUses Result() =>
            new(readVariables.ToArray(), readSwitches.ToArray(), readItems.ToArray(), readActors.ToArray(), readEvents.ToArray(), writeVariables.ToArray(),
                writeSwitches.ToArray(), byNumber.ToArray());

        public void Visit(Node node)
        {
            var kids = node.Kids;
            switch (node.Op)
            {
                case Op.Var:
                    Add(readVariables, Indexed(kids[0], ExpressionKind.Variable));
                    break;
                case Op.Switch:
                    Add(readSwitches, Indexed(kids[0], ExpressionKind.Switch));
                    break;
                case Op.VarIndirect or Op.SwitchIndirect:
                    Add(readVariables, Indexed(kids[0], ExpressionKind.Variable));
                    byNumber.Add(node.Op == Op.VarIndirect ? ExpressionKind.Variable : ExpressionKind.Switch);
                    break;
                case var assign when IsAssignment(assign):
                    VisitTarget(kids[0], assign != Op.AssignInplace);
                    Visit(kids[1]);
                    return;
                case Op.Function when node.Value >= FirstArrayFunction && node.Value < Functions.Length:
                    Add(readVariables, Block(kids));
                    byNumber.Add(ExpressionKind.Variable);
                    break;
                case Op.Function when node.Value == ItemFunction:
                    Add(readItems, Indexed(kids[0], ExpressionKind.Item));
                    break;
                case Op.Function when node.Value == EventFunction:
                    Add(readEvents, Constants(kids[0]));
                    break;
                case Op.Function when node.Value == ActorFunction:
                    Add(readActors, Indexed(kids[0], ExpressionKind.Actor));
                    break;
            }
            foreach (var kid in kids) Visit(kid);
        }

        private void VisitTarget(Node target, bool alsoRead)
        {
            var ids = Indexed(target.Kids[0], target.Op == Op.Switch ? ExpressionKind.Switch : ExpressionKind.Variable);
            switch (target.Op)
            {
                case Op.Var:
                    Add(writeVariables, ids);
                    if (alsoRead) Add(readVariables, ids);
                    break;
                case Op.Switch:
                    Add(writeSwitches, ids);
                    if (alsoRead) Add(readSwitches, ids);
                    break;
                default:
                    Add(readVariables, ids);
                    byNumber.Add(target.Op == Op.VarIndirect ? ExpressionKind.Variable : ExpressionKind.Switch);
                    break;
            }
            Visit(target.Kids[0]);
        }

        private int[]? Indexed(Node index, ExpressionKind kind)
        {
            if (!IsPlain(index)) byNumber.Add(kind);
            return Constants(index);
        }

        private static void Add(SortedSet<int> set, int[]? ids)
        {
            if (ids is null) return;
            foreach (int id in ids)
                if (id >= 1) set.Add(id);
        }

        private static int[]? Block(Node[] kids)
        {
            if (Constants(kids[0]) is not [int first] || Constants(kids[1]) is not [int length]) return null;
            return length is >= 1 and <= MaxRange ? Enumerable.Range(0, length).Select(i => (long)first + i).Where(id => id <= int.MaxValue).Select(id => (int)id).ToArray() : null;
        }

        private static int[]? Constants(Node node)
        {
            switch (node.Op)
            {
                case var literal when IsLiteral(literal):
                    return [node.Value];
                case Op.Array:
                    var parts = node.Kids.Select(Constants).ToList();
                    return parts.Any(part => part is null) ? null : parts.SelectMany(part => part!).ToArray();
                case Op.Range:
                    if (Constants(node.Kids[0]) is not [int first] || Constants(node.Kids[1]) is not [int last]) return null;
                    long count = Math.Abs((long)last - first) + 1;
                    if (count > MaxRange) return null;
                    return Enumerable.Range(0, (int)count).Select(i => first <= last ? first + i : first - i).ToArray();
                default:
                    return null;
            }
        }
    }
}
