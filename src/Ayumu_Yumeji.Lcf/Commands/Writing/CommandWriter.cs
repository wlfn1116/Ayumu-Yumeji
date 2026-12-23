using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class CommandWriter(Encoding encoding, bool is2003, int leader = 1)
{
    private readonly List<EventCommand> _lines = [];
    private int _depth;

    public CommandWriter(Database db) : this(db.Encoding, db.Is2003, db.Leader) { }

    public int Count => _lines.Count;

    public EventCommand[] Lines => [.. _lines];

    public EventCommand[] Commands => EventCommand.Ended(Lines);

    public void Add(int code, params ReadOnlySpan<int> args) => Add(code, "", args);

    public void Add(int code, string text, params ReadOnlySpan<int> args) =>
        _lines.Add(new EventCommand(code, _depth, encoding.GetBytes(text), args.ToArray()));

    public void Add(EventCommand[] block)
    {
        foreach (var line in EventCommand.Body(block)) _lines.Add(line.Moved(_depth));
    }

    private void Block(Action write)
    {
        _depth++;
        write();
        Add(Cmd.End);
        _depth--;
    }

    public void If(Test test, Action then, Action? otherwise = null)
    {
        Add(Cmd.Branch, test.Args(otherwise != null));
        Block(then);
        if (otherwise != null)
        {
            Add(Cmd.Else);
            Block(otherwise);
        }
        Add(Cmd.EndBranch);
    }

    public void Loop(Action body)
    {
        Add(Cmd.Loop);
        Block(body);
        Add(Cmd.EndLoop);
    }

    public void Turn(int @switch, bool on) => Add(Cmd.Switch, 0, @switch, @switch, on ? 0 : 1);

    public static EventCommand TurnsOn(int @switch) => new(Cmd.Switch, 0, [], [0, @switch, @switch, 0]);

    public void Toggle(int @switch) => Add(Cmd.Switch, 0, @switch, @switch, 2);

    private void Change(int variable, int how, Operand by) => Add(Cmd.Variable, 0, variable, variable, how, by.Kind, by.X, by.Y);

    public void Set(int variable, Operand to) => Change(variable, 0, to);

    public void Raise(int variable, Operand by) => Change(variable, 1, by);

    public void Lower(int variable, Operand by) => Change(variable, 2, by);

    public void Give(int item) => Add(Cmd.Item, 0, 0, item, 0, 1);

    public void Take(int item) => Add(Cmd.Item, 1, 0, item, 0, 1);

    public void Learn(int skill, bool learns) => Add(Cmd.Skills, 0, 0, learns ? 0 : 1, 0, skill);

    public void Call(int commonEvent) => Add(Cmd.CallEvent, 0, commonEvent, 0);

    public void Wait(int tenths) => Add(Cmd.Wait, tenths);

    public void Play(Sound sound)
    {
        if (sound.Plays) Add(Cmd.PlaySound, sound.Name, sound.Volume, sound.Tempo, sound.Balance);
    }

    public void PlayMusic(Sound music) => Add(Cmd.PlayBgm, music.Name, music.FadeIn, music.Volume, music.Tempo, music.Balance);

    public void Note(string text) => Add(Cmd.Comment, text);

    public void Animate(int animation, bool wait)
    {
        if (animation > 0) Add(Cmd.BattleAnimation, animation, MapEvent.Player, wait ? 1 : 0, 0);
    }

    public void Look(string graphic, int place) => Add(Cmd.HeroSprite, graphic, leader, place, 0);

    public void Face(string faceset, int place) => Add(Cmd.HeroFace, faceset, leader, place);

    internal void Move(params ReadOnlySpan<int> steps) => Add(Cmd.MoveEvent, [MapEvent.Player, 8, 0, 0, .. steps]);

    internal void Climb(params ReadOnlySpan<int> steps)
    {
        Move([MoveStep.ThroughOn, MoveStep.Slower, .. steps, MoveStep.Faster, MoveStep.ThroughOff]);
        Add(Cmd.ProceedWithMovement);
    }

    public void ShakeHead() =>
        Move(MoveStep.TurnLeft, MoveStep.Pause, MoveStep.TurnAround, MoveStep.Pause, MoveStep.TurnAround, MoveStep.Pause, MoveStep.TurnAround, MoveStep.Pause, MoveStep.TurnLeft);

    public void Walk(int speed) => Move(WalkingSpeed.Steps(speed));

    private void Picture(int code, string name, int number, int x, int y, params ReadOnlySpan<(int At, int Value)> more)
    {
        int[] args = [.. CommandEdit.NewCommand(code, is2003)[0].Args];
        (args[0], args[2], args[3]) = (number, x, y);
        foreach (var (at, value) in more) args[at] = value;
        Add(code, name, args);
    }

    public void ShowPicture(int number, string name, int x, int y) => Picture(Cmd.ShowPicture, name, number, x, y);

    public void MovePicture(int number, int x, int y, int tenths) => Picture(Cmd.MovePicture, "", number, x, y, (14, tenths), (15, 0));

    public void Tint(int light, int tenths) => Add(Cmd.TintScreen, light, light, light, 100, tenths, 1);

    public void HideScreen() => Add(Cmd.EraseScreen, -1);

    public void ShowScreen() => Add(Cmd.ShowScreen, -1);

    public void Teleport(int map, int x, int y, int direction = -1) => Add(Cmd.Teleport, direction >= 0 ? [map, x, y, direction] : [map, x, y]);

    public void FadeTo(int map, int x, int y, int direction = -1)
    {
        HideScreen();
        Teleport(map, x, y, direction);
        ShowScreen();
    }

    public void ReadKey(int variable, int key, bool waits = true) => Add(Cmd.KeyInput, GameKeys.Reading(variable, key, is2003, waits));

    public void Say(string text)
    {
        int shown = 0;
        foreach (string typed in text.ReplaceLineEndings("\n").TrimEnd().Split('\n'))
        {
            if (typed.Length == 0) shown = 0;
            for (string rest = typed; rest.Length > 0;)
            {
                int fits = GameText.FitsInBox(rest);
                (string line, rest) = fits == rest.Length ? (rest, "") : Words.Broken(rest, fits);
                Add(shown == 0 ? Cmd.ShowMessage : Cmd.MessageLine, line);
                shown = (shown + 1) % GameText.BoxLines;
            }
        }
    }
}
