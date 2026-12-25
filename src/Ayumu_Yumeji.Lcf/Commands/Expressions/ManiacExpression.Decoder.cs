namespace Ayumu_Yumeji.Lcf;

public static partial class ManiacExpression
{
    private sealed class Decoder(byte[] data)
    {
        private int at;

        public List<Node> Read(bool many)
        {
            var nodes = new List<Node>();
            if (data.Length == 0) return nodes;
            do nodes.Add(ReadNode(0));
            while (many && at < data.Length && data[at] != 0);
            for (int i = at; i < data.Length; i++)
                if (data[i] != 0) throw new Failure("There is more data after the expression");
            return nodes;
        }

        private byte Next()
        {
            if (at >= data.Length) throw new Failure("The expression ends too early");
            return data[at++];
        }

        private int Number(int count)
        {
            uint value = 0;
            for (int i = 0; i < count; i++) value |= (uint)Next() << (8 * i);
            return (int)value;
        }

        private Node ReadNode(int depth)
        {
            if (depth > MaxDepth) throw new Failure("The expression is nested too deeply");
            var op = (Op)Next();
            switch (op)
            {
                case Op.Null:
                    return new Node(op, 0, NoKids);
                case Op.U8 or Op.UX8:
                    return new Node(op, Number(1), NoKids);
                case Op.U16 or Op.UX16:
                    return new Node(op, Number(2), NoKids);
                case Op.S32 or Op.SX32:
                    return new Node(op, Number(4), NoKids);
                case Op.Var or Op.Switch or Op.VarIndirect or Op.SwitchIndirect or Op.Negate or Op.Not or Op.Flip:
                    return new Node(op, ReadNode(depth + 1));
                case Op.Array:
                    return new Node(op, 0, Elements(ArrayCount(), depth));
                case Op.Ternary:
                    return new Node(op, 0, Elements(3, depth));
                case Op.Subscript or Op.Range:
                    return new Node(op, 0, Elements(2, depth));
                case Op.Function:
                    return ReadFunction(depth);
                case var inplace when IsAssignment(inplace):
                    return ReadAssignment(inplace, depth);
                case var binary when BinaryByOp.ContainsKey(binary):
                    return new Node(op, 0, Elements(2, depth));
                default:
                    throw new Failure($"Operation {(byte)op} is not one the Maniac Patch has");
            }
        }

        private Node[] Elements(int count, int depth)
        {
            var kids = new Node[count];
            for (int i = 0; i < count; i++) kids[i] = ReadNode(depth + 1);
            return kids;
        }

        private int ArrayCount()
        {
            int count = Next();
            if ((count & LongArray) == 0) return count;
            count = Number(4);
            if (count < 0 || count > data.Length - at) throw new Failure("The array has more values than the data holds");
            return count;
        }

        private Node ReadAssignment(Op op, int depth)
        {
            var target = ReadNode(depth + 1);
            if (!IsTarget(target.Op)) throw new Failure("Only a variable or switch can be assigned to");
            return new Node(op, 0, [target, ReadNode(depth + 1)]);
        }

        private Node ReadFunction(int depth)
        {
            int id = Next();
            int count = Next();
            if ((count & LongArray) != 0) throw new Failure("A function with that many values isn't supported");
            if (id < Functions.Length && Functions[id].Args != count)
                throw new Failure($"{Functions[id].Name} takes {Words.Counted(Functions[id].Args, "value")}, not {count}");
            return new Node(Op.Function, id, Elements(count, depth));
        }
    }
}
