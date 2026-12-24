namespace Ayumu_Yumeji.Lcf;

public enum NpcAnswer { Nothing, Jumps, Spins, StepsBack, Flashes, Disappears }

public sealed record NpcTalk
{
    private const int Whole = 31, FlashTime = 5, SpinFrequency = 6, Turns = 8;

    public Sound Voice = Sound.None;
    public NpcAnswer Answer;
    public int Runs;

    internal NpcTalk Turned() => new() { Voice = Voice.Turned(), Answer = Answer == NpcAnswer.Spins ? NpcAnswer.Flashes : NpcAnswer.Spins, Runs = Runs + 1 };

    internal static (NpcTalk Talk, EventCommand[] Own) In(Database db, EventCommand[] commands)
    {
        var (talk, list) = (new NpcTalk(), EventCommand.Body(commands).ToArray());
        int from = 0, to = list.Length;
        if (list is [{ Code: Cmd.PlaySound } first, ..]) (talk.Voice, from) = (Sound.Of(first, db.Encoding), 1);
        foreach (var answer in Enum.GetValues<NpcAnswer>())
        {
            var shown = new CommandWriter(db);
            Show(shown, answer);
            bool erases = answer == NpcAnswer.Disappears;
            if (shown.Count == 0 || !CommandEdit.StandsAt(list, from, shown.Lines) || erases && list[^1].Code != Cmd.EraseEvent) continue;
            (talk.Answer, from, to) = (answer, from + shown.Count, erases ? to - 1 : to);
            break;
        }
        if (to > from && list[to - 1] is { Code: Cmd.CallEvent, Indent: 0 } call && call.Arg(0) == 0) (talk.Runs, to) = (call.Arg(1), to - 1);
        var own = EventCommand.Ended(list[from..to]);
        return CommandEdit.StandsAt(list, 0, EventCommand.Body(talk.With(db, own, moves: true)).ToArray()) ? (talk, own) : (new NpcTalk(), commands);
    }

    internal EventCommand[] With(Database db, EventCommand[] own, bool moves)
    {
        var to = new CommandWriter(db);
        to.Play(Voice);
        if (moves || Answer is NpcAnswer.Flashes or NpcAnswer.Disappears) Show(to, Answer);
        to.Add(own);
        if (Runs > 0) to.Call(Runs);
        if (Answer == NpcAnswer.Disappears) to.Add(Cmd.EraseEvent);
        return to.Commands;
    }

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
