namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        private IEnumerable<Assignment> Written(EventCommand c, CommandPlace at)
        {
            foreach (var param in CommandForms.Of(c.Code, c.Args, true)?.Naming ?? [])
            {
                if (param.Kind != ParamKind.Variable || !(param.Writes || param.Through) || !param.Used(c.Args)) continue;
                int id = param.Read(c.Args);
                if (param.Through) yield return Assignment.ToAny(at);
                else if (id > 0) yield return Assignment.To(id, Last(id, Count(c, param) ?? int.MaxValue), at, c.Code == Cmd.MemorizeLocation && param.Index == 0 ? Assignment.Here : Assignment.Unknown);
            }
            foreach (var (type, id) in c.Code == Cmd.Script ? CommandWrites.ScriptResults(c) : [])
                if (type == 2 && id > 0) yield return Assignment.To(id, at);
                else if (type == 3) yield return Assignment.ToAny(at);
            if (c.Code == Cmd.CallCommand || c.Code == Cmd.ProcessJson && (c.Arg(0) != 0 || c.Arg(4) != 0)) yield return Assignment.ToAny(at);
        }

        private bool GivenUses(EventCommand c, CommandPlace at)
        {
            if (Mode(c, 0, 1) != 3) return false;
            var given = c.Args.AsSpan(Math.Min(5, c.Args.Length));
            given = given[..Math.Clamp(c.Arg(3), 0, given.Length)];
            bool known = Mode(c, 0, 0) == 0 && Mode(c, 0, 3) == 0 && c.Arg(1) != Cmd.CallCommand;
            for (int i = 0; i < given.Length; i++)
            {
                int mode = Mode(c, c.Arg(2) + i / 4, i % 4);
                ValueRead(mode, given[i], at);
                known &= mode == 0;
            }
            if (known) Uses(new EventCommand(c.Arg(1), c.Indent, c.RawText, given.ToArray()), at);
            return known;
        }

        private void ArrayUses(List<Entry> table, List<RangeUse> ranges, int first, int? count, CommandPlace at, UseKind kind, int op = 0)
        {
            if (count is not > 1) Add(table, first, at, kind, op);
            else if (first > 0) ranges.Add(new RangeUse(at, first, Last(first, count.Value), kind, (byte)op));
        }

        private static int Last(int first, int count) => (int)Math.Min(int.MaxValue, first + Math.Max(1L, count) - 1);

        private int? Count(EventCommand c, ParamDef param) => (c.Code, param.Index) switch
        {
            _ when param.Run > 1 => param.Run,
            (Cmd.ControlVariableArray, 2) when Mode(c, 1, 0) == 0 => Constant(c, 1, 1, 3),
            (Cmd.ControlVariableArray, 4) when Mode(c, 1, 2) == 0 => Constant(c, 1, 1, 3),
            (Cmd.RewriteMap, 3) when Mode(c, 0, 0) == 0 => Area(c, 6, 7),
            (Cmd.GetPictureInfo, 8) => Area(c, 6, 7),
            (Cmd.GetGameInfo, 7) => Area(c, 5, 6),
            (Cmd.EditPicture or Cmd.EditTile, 6) => Area(c, 4, 5),
            (Cmd.CallCommand, 2) => Constant(c, 0, 2, 3),
            (Cmd.ControlGlobalSave, 3) => Constant(c, 1, 2, 5),
            (Cmd.GetBattleInfo, 4) when param.Run < 0 && (c.Arg(1) == 1 ? shared.Lists.States : shared.Lists.Elements) is > 0 and var listed => listed + 1,
            (Cmd.ControlStrings, 5) when (c.Arg(3) & 0xFF) < 2 && (c.Arg(3) >> 8 & 0xFF) == 10 && Mode(c, 0, 2) is 0 or 2 => Constant(c, 0, 3, 6),
            _ => param.Run < 0 ? null : 1,
        };

        private static int? Area(EventCommand c, int width, int height) =>
            Constant(c, 0, 3, width) is { } w && Constant(c, 0, 4, height) is { } h ? (int)Math.Min(int.MaxValue, Math.Max(0L, w) * Math.Max(0, h)) : null;

        private static int? Constant(EventCommand c, int modes, int nibble, int value) => Mode(c, modes, nibble) == 0 ? c.Arg(value) : null;

        private static int Mode(EventCommand c, int modes, int nibble) => c.Arg(modes) >> nibble * 4 & 15;
    }
}
