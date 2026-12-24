namespace Ayumu_Yumeji.Lcf;

public enum NpcAnswer { Nothing, Jumps, Spins, StepsBack, Flashes, Disappears }

public sealed class NpcTalk
{
    private const int Whole = 31, FlashTime = 5, SpinFrequency = 6, Turns = 8;

    public Sound Voice = Sound.None;
    public NpcAnswer Answer;
    public int Runs;

    public bool Any => Voice.Plays || Answer != NpcAnswer.Nothing || Runs > 0;

    internal EventCommand[] With(Database db, EventCommand[] own, bool moves)
    {
        var to = new CommandWriter(db);
        int voice = own is [{ Code: Cmd.PlaySound }, ..] ? 1 : 0, from = Answer != NpcAnswer.Nothing && voice < own.Length && Answers(db, own[voice]) ? voice + 1 : voice;
        if (Voice.Plays) to.Play(Voice);
        else to.Add(own[..voice]);
        if (moves || Answer is NpcAnswer.Flashes or NpcAnswer.Disappears) Show(to, Answer);
        to.Add(own[from..]);
        if (Runs > 0) to.Call(Runs);
        if (Answer == NpcAnswer.Disappears) to.Add(Cmd.EraseEvent);
        return to.Commands;
    }

    private static bool Answers(Database db, EventCommand c) => Array.Exists(Enum.GetValues<NpcAnswer>(), answer =>
    {
        var to = new CommandWriter(db);
        Show(to, answer);
        return to.Lines is [var line] && line.Same(c);
    });

    private static void Show(CommandWriter to, NpcAnswer answer)
    {
        switch (answer)
        {
            case NpcAnswer.Jumps: to.Route(MapEvent.This, CommandWriter.Quickest, MoveStep.FacePlayer, MoveStep.Jump, MoveStep.Land); break;
            case NpcAnswer.Spins: to.Route(MapEvent.This, SpinFrequency, [.. Enumerable.Repeat(MoveStep.TurnRight, Turns)]); break;
            case NpcAnswer.StepsBack:
                to.Route(MapEvent.This, CommandWriter.Quickest, MoveStep.FacePlayer, MoveStep.DirectionFixOn, MoveStep.FromPlayer, MoveStep.DirectionFixOff);
                break;
            case NpcAnswer.Flashes: to.Add(Cmd.FlashSprite, MapEvent.This, Whole, Whole, Whole, Whole, FlashTime, 0); break;
            case NpcAnswer.Disappears: to.FadeOut(MapEvent.This); break;
        }
    }
}
