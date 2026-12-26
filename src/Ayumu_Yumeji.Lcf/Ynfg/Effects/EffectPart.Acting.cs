namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectPart
{
    public Ability Ability => _system.Abilities.Of(AbilitySwitch);

    internal int AbilitySwitch => Held(Slot.Ability)?.Arg(1) ?? 0;

    internal bool ActsDirectly => _part is not { } part || !Array.Exists(_list[part.From..part.To], c => c.Indent > part.Depth && SlotOf(c) == Slot.Ability);

    public int Lasts => _part is { } part && Ending(part) is var ending && ending < part.To ? _list[ending].Arg(0) : 0;

    private bool Ends(int line) => _list[line].Code == Cmd.Wait && _system.Abilities.Of(_list[line + 1]) != Ability.None && _list[line + 1].TurnsOff;

    private int Ending(CommandPart part)
    {
        for (int line = part.From; line < part.To - 1; line++)
            if (_list[line].Indent == part.Depth && Ends(line)) return line;
        return part.To;
    }

    internal void TurnOn(int ability) => Put(Slot.Ability, _ => ability > 0, to => to.Turn(ability, true));

    internal void Act(int ability, int lasts, Action<CommandWriter>? look)
    {
        if (_part is not { } part) return;
        var (first, last) = (new CommandWriter(_db), new CommandWriter(_db));
        if (ability > 0 && lasts > 0)
        {
            first.Turn(ability, true);
            last.Wait(lasts);
            last.Turn(ability, false);
            look?.Invoke(last);
        }
        else if (ability > 0) first.Toggle(ability);
        look?.Invoke(first);
        bool Looks(EventCommand[] step) => Test.Of(step[0])?.OnSwitch is > 0 and var shown && _system.Abilities.Of(shown) != Ability.None &&
                                           Array.TrueForAll(step, c => c.Code is Cmd.Branch or Cmd.HeroSprite or Cmd.Else or Cmd.End or Cmd.EndBranch);
        var kept = new List<EventCommand>();
        foreach (var (from, next, _) in part.Steps(_list))
            if (_system.Abilities.Of(_list[from]) == Ability.None && !(next < part.To && Ends(from)) && !Looks(_list[from..next])) kept.AddRange(_list[from..next]);
        _db.SetCommands(CommonEvent, [.. _list[..part.From], .. first.Lines.Select(c => c.Moved(part.Depth)), .. kept, .. last.Lines.Select(c => c.Moved(part.Depth)), .. _list[part.To..]]);
    }

    public (int Map, int X, int Y) Teleport
    {
        get => Held(Slot.Teleport) is { } c ? (c.Arg(0), c.Arg(1), c.Arg(2)) : default;
        set
        {
            var (map, x, y) = value;
            int line = Line(Slot.Teleport);
            if (line < 0)
            {
                Put(Slot.Teleport, _ => map > 0, to => to.FadeTo(map, x, y, resets: true));
                _db.SetCommands(CommonEvent, GameWeather.Kept(_system, _db.Commands(CommonEvent), 0).List);
            }
            else if (map > 0) _db.SetCommand(CommonEvent, line, _list[line].With([map, x, y, .. _list[line].Args.Skip(3)]));
            else
            {
                int shows = Array.FindIndex(_list, line + 1, c => c.Code is not (Cmd.Weather or Cmd.TintScreen or Cmd.PanScreen) && _system.Weather?.Notes([c]) != true);
                bool fades = line > 0 && shows > 0 && _list[line - 1].Code == Cmd.EraseScreen && _list[shows].Code == Cmd.ShowScreen;
                _db.SetCommands(CommonEvent, fades ? [.. _list[..(line - 1)], .. _list[(shows + 1)..]] : CommandEdit.Remove(_list, line));
            }
        }
    }
}
