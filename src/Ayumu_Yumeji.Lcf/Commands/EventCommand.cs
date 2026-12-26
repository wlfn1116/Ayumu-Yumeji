using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class EventCommand(int code, int indent, byte[] text, int[] args)
{
    public int Code { get; } = code;
    public int Indent { get; } = indent;
    public byte[] RawText { get; } = text;
    public int[] Args { get; } = args;

    public string Text(Encoding encoding) => RawText.Length == 0 ? "" : encoding.GetString(RawText);

    public bool Same(EventCommand other) =>
        ReferenceEquals(this, other) ||
        (Code == other.Code && Indent == other.Indent && RawText.AsSpan().SequenceEqual(other.RawText) && Args.AsSpan().SequenceEqual(other.Args));

    public int Arg(int index) => (uint)index < (uint)Args.Length ? Args[index] : 0;

    public int DepthAt(int line) => Math.Clamp(Indent, 0, line);

    internal EventCommand With(int[] args) => new(Code, Indent, RawText, args);

    internal bool TurnsOrTests => Code is Cmd.Switch or Cmd.Branch or Cmd.End or Cmd.EndBranch;

    internal int TakenItem => Code == Cmd.Item && Arg(0) == 1 && Arg(1) == 0 ? Arg(2) : 0;

    internal int GivenItem => Code == Cmd.Item && Arg(0) == 0 && Arg(1) == 0 ? Arg(2) : 0;

    internal int EarnedMoney => Code == Cmd.Gold && Arg(0) == 0 && Arg(1) == 0 ? Arg(2) : 0;

    internal int ShownPictureNumber => Code == Cmd.ShowPicture ? Arg(0) : Code == Cmd.ShowStringPicture ? Arg(1) : 0;

    internal bool TurnsOff => Code == Cmd.Switch && Arg(3) == 1;

    internal bool Calls(int commonEvent) => Code == Cmd.CallEvent && Arg(0) == 0 && Arg(1) == commonEvent;

    internal bool Animates(int ev) => Code == Cmd.BattleAnimation && Arg(1) == ev;

    internal int RandomNumbers => Code == Cmd.Variable && Arg(4) == 3 && (Arg(7) & 0xFF) == 0 ? (int)Math.Min(int.MaxValue, Math.Abs((long)Arg(6) - Arg(5)) + 1) : 0;

    internal bool Toggles => Code == Cmd.Switch && Arg(3) == 2;

    public bool SetsVariableToNumber => Code == Cmd.Variable && Arg(0) == 0 && Arg(3) == 0 && Arg(4) == 0;

    internal bool Resets => TurnsOff || SetsVariableToNumber && Arg(5) == 0;

    internal int ReadsPlace => Code == Cmd.Variable && Arg(4) == Operand.OfEvent && Arg(6) is Operand.MapX or Operand.MapY or Operand.ScreenX or Operand.ScreenY ? Arg(5) : 0;

    internal int CopiedVariable => Code == Cmd.Variable && Arg(0) == 0 && Arg(3) == 0 && Arg(4) == 1 ? Arg(5) : 0;

    public bool MovesPartyAsVehicle => Code == Cmd.SetVehicleLocation && Arg(0) == -1;

    public (int Map, int X, int Y)? PartyTarget =>
        Code == Cmd.Teleport ? (Arg(0), Arg(1), Arg(2))
        : MovesPartyAsVehicle && Arg(1) == 0 ? (Arg(2), Arg(3), Arg(4))
        : null;

    public int PartyMapVariable =>
        Code == Cmd.RecallLocation ? Arg(0) : MovesPartyAsVehicle && Arg(1) != 0 ? Arg(2) : 0;

    [ThreadStatic] private static List<EventCommand>? _reading;

    public static EventCommand[] ReadList(ReadOnlyMemory<byte>? data)
    {
        if (data is not { Length: > 0 } bytes) return [];
        var list = _reading ??= [];
        list.Clear();
        var span = bytes.Span;
        int pos = 0;
        while (pos < span.Length)
        {
            if (!Ber.TryRead(span, ref pos, out int code) || pos >= span.Length || !Ber.TryRead(span, ref pos, out int indent) ||
                !Ber.TryRead(span, ref pos, out int length) || (uint)length > (uint)(span.Length - pos)) break;
            byte[] text = span.Slice(pos, length).ToArray();
            pos += length;
            if (!Ber.TryRead(span, ref pos, out int count) || (uint)count > (uint)(span.Length - pos)) break;
            var args = count == 0 ? Array.Empty<int>() : new int[count];
            bool whole = true;
            for (int i = 0; whole && i < count; i++) whole = Ber.TryRead(span, ref pos, out args[i]);
            if (!whole) break;
            list.Add(new EventCommand(code, indent, text, args));
        }
        var commands = list.ToArray();
        list.Clear();
        return commands;
    }

    public EventCommand Moved(int depth) => depth == 0 ? this : new(Code, Indent + depth, RawText, Args);

    public static ArraySegment<EventCommand> Body(EventCommand[] commands) =>
        new(commands, 0, commands is [.., { Code: Cmd.EmptyLine, Indent: 0 }] ? commands.Length - 1 : commands.Length);

    public static EventCommand[] Ended(EventCommand[] commands) =>
        commands is [.., { Code: Cmd.EmptyLine, Indent: 0 }] ? commands : [.. commands, new EventCommand(Cmd.EmptyLine, 0, [], [])];

    public static byte[] WriteList(IEnumerable<EventCommand> commands)
    {
        using var ms = new MemoryStream();
        foreach (var c in commands)
        {
            Ber.Write(ms, c.Code);
            Ber.Write(ms, c.Indent);
            Ber.Write(ms, c.RawText.Length);
            ms.Write(c.RawText);
            Ber.Write(ms, c.Args.Length);
            foreach (int a in c.Args) Ber.Write(ms, a);
        }
        return ms.ToArray();
    }
}
