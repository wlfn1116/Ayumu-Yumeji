namespace Ayumu_Yumeji.Lcf;

public readonly record struct CommandPart(int From, int To, int Depth)
{
    public static CommandPart Whole(EventCommand[] list) => new(0, EventCommand.Body(list).Count, 0);

    public static (CommandPart Then, CommandPart? Otherwise) Of(EventCommand[] list, int branch)
    {
        int depth = list[branch].Indent, end = CommandEdit.End(list, branch), last = end;
        while (last > branch + 1 && list[last - 1].Code == Cmd.EndBranch && list[last - 1].Indent == depth) last--;
        int otherwise = Array.FindIndex(list, branch, last - branch, c => c.Code == Cmd.Else && c.Indent == depth);
        CommandPart Inside(int from, int to) => new(from, to > from && list[to - 1].Code == Cmd.End && list[to - 1].Indent == depth + 1 ? to - 1 : to, depth + 1);
        return otherwise < 0 ? (Inside(branch + 1, last), null) : (Inside(branch + 1, otherwise), Inside(otherwise + 1, last));
    }

    public static (int Branch, CommandPart Part, bool Otherwise)? Holding(EventCommand[] list, int line)
    {
        int depth = list[line].Indent - 1, opens = Array.FindLastIndex(list, line, c => c.Indent == depth && c.Code != Cmd.Else);
        if (opens < 0 || list[opens].Code != Cmd.Branch) return null;
        var (then, otherwise) = Of(list, opens);
        return otherwise is { } other && line >= other.From ? (opens, other, true) : (opens, then, false);
    }

    public static CommandPart? Around(EventCommand[] list, int line) => Holding(list, line)?.Part;

    public bool Holds(int line) => line >= From && line < To;

    public ReadOnlySpan<EventCommand> In(EventCommand[] list) => list.AsSpan(From, To - From);

    public IEnumerable<CommandPart> Steps(EventCommand[] list)
    {
        for (int at = From, next; at < To; at = next)
        {
            next = CommandEdit.End(list, at);
            yield return new(at, next, Depth);
        }
    }
}
