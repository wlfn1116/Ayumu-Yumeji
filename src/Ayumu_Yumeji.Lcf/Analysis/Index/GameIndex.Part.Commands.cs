using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    private sealed partial class Part
    {
        public void Scan(EventCommand[] commands, int map, int ev, int page, int x, int y, bool root)
        {
            Commands += commands.Length;
            Begin(commands);
            _branches.Clear();
            _guardIds.Clear();
            _version++;
            (_moved, _away, _followed) = (false, 0, 0);
            for (int line = 0; line < commands.Length; line++)
            {
                var at = new CommandPlace(map, ev, page, line);
                var c = Entered(commands, line);
                if (c.RawText.Length > 0)
                {
                    texts.Add(at, c.Code, c.RawText);
                    CommandTexts++;
                }
                Uses(c, at);
                if (c.PartyTarget is { } to) Links.Add(new MapLink(at, x, y, to.Map, to.X, to.Y, GuardId(to.Map)));
                else if (c.PartyMapVariable > 0)
                {
                    VariableLinks.Add(at);
                    var (variable, maps, toX, toY) = Destination(c);
                    VariableTeleports.Add(new VariableTeleport(at, variable, maps, toX, toY, GuardId(maps != null && maps.Single(out int one) ? one : 0, Picks(c.PartyMapVariable))));
                }
                else if (root && c.Code == Cmd.CallEvent) Call(c, at, 1);
                if (c.Code == Cmd.BreakLoop && CommandRules.BreakExit(commands, line) is var exit && exit.Misses(false)) LoopBreaks.Add(new LoopBreak(at, exit));
                if (c.Code == Cmd.Weather) Weathers.Add(new WeatherUse(at, Weather.Of(c), Need.SetBeside(commands, line)));
                Track(c, at);
            }
        }

        private EventCommand Entered(EventCommand[] commands, int line)
        {
            var c = commands[line];
            Land(line);
            if (_branches.Count > 0 || c.Code == Cmd.Branch) Nest(c);
            return c;
        }

        private (int Variable, Numbers? Maps, int X, int Y) Destination(EventCommand c)
        {
            var (maps, variable) = Held(c.PartyMapVariable);
            bool recall = c.Code == Cmd.RecallLocation;
            int Fixed(int held) => held > 0 && Held(held).Maps is { } numbers && numbers.Single(out int number) ? number : -1;
            return (variable, maps?.Copy(), Fixed(recall ? c.Arg(1) : c.Arg(3)), Fixed(recall ? c.Arg(2) : c.Arg(4)));
        }

        private const int Equips = 2, Reads = 2, Sets = 3;

        private void Uses(EventCommand c, CommandPlace at)
        {
            switch (c.Code)
            {
                case Cmd.Switch:
                    if (c.Arg(0) == 0) Add(Switches, c.Arg(1), at, UseKind.Write, c.Arg(3));
                    else if (c.Arg(0) == 1) SwitchRanges.Add(new RangeUse(at, c.Arg(1), c.Arg(2), UseKind.Write, (byte)c.Arg(3)));
                    else Add(Variables, c.Arg(1), at, UseKind.Pointer);
                    break;
                case Cmd.Variable: VariableUses(c, at); break;
                case Cmd.Branch: BranchUses(c, at); break;
                case Cmd.BattleBranch when c.Arg(0) is 0 or 1: BranchUses(c, at); break;
                case Cmd.OpenShop:
                    for (int i = 4; i < c.Args.Length; i++) Add(Items, c.Arg(i), at, UseKind.Sale);
                    break;
                case Cmd.MoveEvent: RouteUses(MoveRoute.Switches(c), at); break;
                default: FormUses(c, at); break;
            }
            if (c.Code == Cmd.EscapeTarget) PointMaps.Add(c.Arg(0));
            else if (c.Code == Cmd.TeleportTargets && c.Arg(0) == 0) PointMaps.Add(c.Arg(1));
            else if (c.Code == Cmd.ShowStringPicture) StringPictureUses(c, at);
            else if (c.Code == Cmd.Script) ScriptResultUses(c, at);
            else if (c.Code == Cmd.ControlStrings) NameUses(c, at);
            if (at.Map > 0 && c.ShownPictureNumber is > 0 and var picture) MapPictures.Add(picture);
            TextUses(c, at);
            foreach (var uses in CommandExpressions.Of(c)) Expression(uses, at);
        }

        private void RouteUses(MoveStep[] switches, CommandPlace at)
        {
            foreach (var step in switches) Add(Switches, step.A, at, UseKind.Write, step.Code - MoveStep.SwitchOn);
        }

        private void VariableUses(EventCommand c, CommandPlace at)
        {
            int value = c.Arg(4) == 0 ? c.Arg(5) : int.MinValue;
            switch (c.Arg(0))
            {
                case 0: Add(Variables, c.Arg(1), at, UseKind.Write, c.Arg(3), value); break;
                case 1: VariableRanges.Add(new RangeUse(at, c.Arg(1), c.Arg(2), UseKind.Write, (byte)c.Arg(3), value)); break;
                case 2: Add(Variables, c.Arg(1), at, UseKind.Pointer); break;
                case 3:
                    Add(Variables, c.Arg(1), at, UseKind.Pointer);
                    Add(Variables, c.Arg(2), at, UseKind.Pointer);
                    break;
            }
            VariableOperand(c, at);
        }

        private void BranchUses(EventCommand c, CommandPlace at)
        {
            switch (c.Arg(0))
            {
                case 0: Add(Switches, c.Arg(1), at, UseKind.Read, c.Arg(2)); break;
                case 1:
                    Add(Variables, c.Arg(1), at, UseKind.Read, c.Arg(4), c.Arg(2) == 0 ? c.Arg(3) : int.MinValue);
                    ValueRead(c.Arg(2), c.Arg(3), at);
                    break;
                case 4: Named(Items, c.Arg(3), c.Arg(1), at); break;
                case 5:
                    Named(Actors, c.Arg(4), c.Arg(1), at);
                    if (c.Arg(2) == 5) Add(Items, c.Arg(3), at, UseKind.Read);
                    else if (c.Arg(2) == 4) Add(Skills, c.Arg(3), at, UseKind.Read);
                    else if (c.Arg(2) == 6) Add(States, c.Arg(3), at, UseKind.Read);
                    break;
                case 6: ValueRead(c.Arg(3), c.Arg(1), at); break;
                case 13: Add(Variables, c.Arg(1), at, UseKind.Pointer); break;
                case 14:
                    Add(Variables, c.Arg(1), at, UseKind.Pointer);
                    ValueRead(c.Arg(2), c.Arg(3), at);
                    break;
                case 15:
                    if ((c.Arg(1) & 15) == 0) Add(Strings, c.Arg(2), at, UseKind.Read);
                    else Add(Variables, c.Arg(2), at, UseKind.Pointer);
                    if ((c.Arg(1) >> 4 & 15) == 1) Add(Strings, c.Arg(3), at, UseKind.Read);
                    else if ((c.Arg(1) >> 4 & 15) == 2) Add(Variables, c.Arg(3), at, UseKind.Pointer);
                    break;
            }
        }

        private void Named(List<Entry> table, int mode, int id, CommandPlace at)
        {
            if (mode == 0) Add(table, id, at, UseKind.Read);
            else ValueRead(mode, id, at);
        }

        private void ValueRead(int mode, int id, CommandPlace at)
        {
            if (mode == 1) Add(Variables, id, at, UseKind.Read);
            else if (mode == 2) Add(Variables, id, at, UseKind.Pointer);
        }

        private void Expression(ExpressionUses uses, CommandPlace at)
        {
            foreach (int id in uses.ReadVariables) Add(Variables, id, at, UseKind.Read);
            foreach (int id in uses.WriteVariables) Add(Variables, id, at, UseKind.Write);
            foreach (int id in uses.ReadSwitches) Add(Switches, id, at, UseKind.Read, Reads);
            foreach (int id in uses.ReadItems) Add(Items, id, at, UseKind.Read);
            foreach (int id in uses.ReadActors) Add(Actors, id, at, UseKind.Read);
            foreach (int id in uses.WriteSwitches) Add(Switches, id, at, UseKind.Write, Sets);
        }

        private void VariableOperand(EventCommand c, CommandPlace at)
        {
            int A(int i) => c.Arg(i);
            void Nibbles(int word, params int[] ids)
            {
                for (int i = 0; i < ids.Length; i++) ValueRead(A(word) >> i * 4 & 15, A(ids[i]), at);
            }
            switch (A(4))
            {
                case 1: Add(Variables, A(5), at, UseKind.Read); break;
                case 2: Add(Variables, A(5), at, UseKind.Pointer); break;
                case 3: Nibbles(7, 5, 6); break;
                case 4: Named(Items, A(7), A(5), at); break;
                case 5: Named(Actors, A(7) & 15, A(5), at); break;
                case 6 or 8 or 9 or 12: Nibbles(7, 5); break;
                case 10:
                    if (A(6) == 0) Add(Switches, A(5), at, UseKind.Read, Reads);
                    else Add(Variables, A(5), at, UseKind.Pointer);
                    break;
                case 11 or 16 or 17: Nibbles(7, 5, 6); break;
                case 13 or 14: Nibbles(7, 5, 8); break;
                case 15: Nibbles(8, 5, 6); break;
                case 18: Nibbles(6, 5); break;
                case 19: Nibbles(8, 6, 7); break;
                case 20: Nibbles(10, 6, 7, 8, 9); break;
                case 22: Nibbles(5, 6, 7, 8, 9); break;
                case 23 or 24 or 25:
                    Named(Variables, A(5) & 15, A(6), at);
                    ValueRead(A(5) >> 4 & 15, A(7), at);
                    break;
            }
        }

        private void FormUses(EventCommand c, CommandPlace at)
        {
            if (CommandForms.Of(c.Code, c.Args, is2003) is not { } def) return;
            foreach (var param in def.Naming)
            {
                if (!param.Used(c.Args) || c.Code == Cmd.ShowPicture && param.Index == 19 && !ResourceUses.ReplacesName(c)) continue;
                int id = param.Read(c.Args);
                switch (param.Kind)
                {
                    case ParamKind.Item: Add(Items, id, at, UseKind.Write, c.Code == Cmd.Equipment ? Equips : c.Arg(0)); break;
                    case ParamKind.Skill: Add(Skills, id, at, UseKind.Write, c.Arg(2)); break;
                    case ParamKind.State: Add(States, id, at, UseKind.Write, c.Arg(c.Code == Cmd.ChangeEnemyState ? 1 : 2)); break;
                    case ParamKind.Actor when c.Code is Cmd.GetBattleInfo or Cmd.GetGameInfo or Cmd.BattleBranch: Add(Actors, id, at, UseKind.Read); break;
                    case ParamKind.Actor: Add(Actors, id, at, UseKind.Write, c.Code == Cmd.Party ? c.Arg(0) + 1 : 0); break;
                    case ParamKind.CommonEvent: Add(Calls, id, at, UseKind.Read, 0, !at.InBattle && shared.Transfers(id) ? GuardId(-id) : int.MinValue); break;
                    case ParamKind.Switch: NumberUses(c, at, param, id, Switches, SwitchRanges); break;
                    case ParamKind.Variable: NumberUses(c, at, param, id, Variables, VariableRanges); break;
                    case ParamKind.StringVariable: NumberUses(c, at, param, id, Strings, StringRanges); break;
                }
            }
        }

        private void NumberUses(EventCommand c, CommandPlace at, ParamDef param, int id, List<Entry> table, List<RangeUse> ranges)
        {
            if (param.Points || param.Through) Add(table, id, at, UseKind.Pointer);
            else if (!param.Writes) Add(table, id, at, UseKind.Read, param.Kind == ParamKind.Switch ? Reads : 0);
            else if (param.Until >= 0 && id > 0) ranges.Add(new RangeUse(at, Math.Min(id, c.Arg(param.Until)), Math.Max(id, c.Arg(param.Until)), UseKind.Write));
            else if (param.Run > 1 && id > 0) ranges.Add(new RangeUse(at, id, id + param.Run - 1, UseKind.Write));
            else Add(table, id, at, UseKind.Write, param.Kind == ParamKind.Switch ? Turned(c) : 0);
        }

        private static int Turned(EventCommand c) => c.Code switch
        {
            Cmd.TeleportTargets or Cmd.EscapeTarget => 0,
            Cmd.AddMoveRoute when (c.Arg(0) >> 8 & 15) == 0 && c.Arg(3) is 0 or 1 => 1 - c.Arg(3),
            _ => Sets,
        };

        private void TextUses(EventCommand c, CommandPlace at)
        {
            if (TextCodes.Expanded(c, encoding) is not { } text) return;
            foreach (Match code in TextCodes.Number().Matches(text))
            {
                if (!int.TryParse(code.Groups[1].ValueSpan, out int id)) continue;
                switch (text[code.Index + 1])
                {
                    case 'N' or 'n': Add(Actors, id, at, UseKind.Name); break;
                    case 'T' or 't': Add(Strings, id, at, UseKind.Read); break;
                    default: Add(Variables, id, at, TextCodes.Points(text, code.Index) ? UseKind.Pointer : UseKind.Read); break;
                }
            }
        }

        private void ScriptResultUses(EventCommand c, CommandPlace at)
        {
            foreach (var (type, id) in CommandWrites.ScriptResults(c))
                switch (type)
                {
                    case 0: Add(Switches, id, at, UseKind.Write, Sets); break;
                    case 2: Add(Variables, id, at, UseKind.Write); break;
                    case 4: Add(Strings, id, at, UseKind.Write); break;
                    default: Add(Variables, id, at, UseKind.Pointer); break;
                }
        }

        private void NameUses(EventCommand c, CommandPlace at)
        {
            if ((c.Arg(3) & 0xFF) > 1 || (c.Arg(3) >> 8 & 0xFF) is not (3 or 4) || (c.Arg(0) >> 8 & 15) != 0) return;
            List<Entry>? table = c.Arg(4) switch { 0 => Actors, 1 => Skills, 2 => Items, 7 => States, 10 => Switches, 11 => Variables, 12 => Strings, _ => null };
            if (table != null) Add(table, c.Arg(5), at, UseKind.Name);
        }

        private void StringPictureUses(EventCommand c, CommandPlace at)
        {
            var (modes, texts) = TextPieces.Split(encoding.GetString(c.RawText));
            foreach (var (_, mode, id) in TextPieces.References(modes, texts, c.Arg(TextPieces.FirstReference)))
            {
                if (mode == 1) Add(Strings, id, at, UseKind.Read);
                else Add(Variables, id, at, UseKind.Pointer);
            }
        }
    }
}
