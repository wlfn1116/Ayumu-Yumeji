namespace Ayumu_Yumeji.Lcf;

public static class NpcSettings
{
    public static readonly Setting<Npc>
        Kind = new((to, from) => to.Kind = from.Kind),
        Seeing = new((to, from) => to.Seeing = from.Seeing, npc => !npc.Chases),
        FearsWeapons = new((to, from) => to.FearsWeapons = from.FearsWeapons, npc => !npc.Chases && npc.Dies),
        Kill = To(Ability.Kill), Scare = To(Ability.Scare), Call = To(Ability.Call), Stop = To(Ability.Stop), Hide = To(Ability.Hide),
        Voice = new((to, from) => to.Talk.Voice = from.Talk.Voice, npc => npc.Talks),
        Answer = new((to, from) => to.Talk.Answer = from.Talk.Answer, npc => npc.Talks),
        TalkRuns = new((to, from) => to.Talk.Runs = from.Talk.Runs, npc => npc.Talks),
        Animation = new((to, from) => to.Death.Animation = from.Death.Animation, npc => npc.Struck),
        Scream = new((to, from) => to.Death.Sound = from.Death.Sound, npc => npc.Struck),
        Money = new((to, from) => (to.Death.Money, to.Death.OneIn) = (from.Death.Money, from.Death.OneIn), npc => npc.Dies),
        MoneyAnimation = new((to, from) => to.Death.MoneyAnimation = from.Death.MoneyAnimation, npc => npc.Dies && npc.Death.Money > 0),
        DeathRuns = new((to, from) => to.Death.Runs = from.Death.Runs, npc => npc.Dies),
        Stays = new((to, from) => to.Death.Stays = from.Death.Stays, npc => npc.Dies),
        Revives = new((to, from) => to.Death.Wakes = from.Death.Wakes, npc => npc.Dies && npc.Death.Stays == StaysDead.ThisDream),
        Body = new((to, from) => (to.Death.Body, to.Death.BodyPlace) = (from.Death.Body, from.Death.BodyPlace), npc => npc.Dies && npc.Death.Stays != StaysDead.ThisVisit),
        Start = new((to, from) => to.Chase.Start = from.Chase.Start, npc => npc.Kind == NpcKind.Docile),
        After = new((to, from) => to.Chase.After = from.Chase.After, npc => npc is { Kind: NpcKind.Docile, Chase.Start: ChaseStart.EventUsed }),
        Notices = Chasing((to, from) => to.Notices = from.Notices),
        Distance = Chasing((to, from) => to.Distance = from.Distance, chase => chase.Notices == ChaseNotices.Near),
        Facing = Chasing((to, from) => to.Facing = from.Facing),
        Keeps = Chasing((to, from) => to.Keeps = from.Keeps, chase => chase.Notices != ChaseNotices.Always || chase.Facing),
        Stops = Chasing((to, from) => to.Stops = from.Stops),
        Speed = Chasing((to, from) => to.Speed = from.Speed),
        Noticing = Chasing((to, from) => to.Noticing = from.Noticing),
        Catching = Chasing((to, from) => to.Catching = from.Catching),
        Holds = Chasing((to, from) => to.Holds = from.Holds),
        OwnCommands = Chasing((to, from) => to.OwnCommands = from.OwnCommands),
        CaughtRuns = Chasing((to, from) => to.Runs = from.Runs),
        Catch = Chasing((to, from) => to.Catch = from.Catch),
        Wakes = Chasing((to, from) => to.Wakes = from.Wakes, chase => chase.Catch == ChaseCatch.WakeUp),
        Place = Chasing((to, from) => to.To = from.To, chase => chase.Catch == ChaseCatch.Transfer);

    public static readonly Setting<Npc>[]
        Talking = [Voice, Answer, TalkRuns],
        Struck = [Animation, Scream],
        Dying = [Money, MoneyAnimation, DeathRuns, Stays, Revives, Body],
        Chased = [Notices, Distance, Facing, Keeps, Stops, Speed, Noticing],
        Caught = [Catching, Holds, OwnCommands, CaughtRuns, Catch, Wakes, Place],
        All = [Kind, Seeing, FearsWeapons, Kill, Scare, Call, Stop, Hide, .. Talking, .. Struck, .. Dying, Start, After, .. Chased, .. Caught];

    internal static readonly Setting<Npc>[]
        Lying = [Stays, Revives, Body],
        Watching = [Start, After, Notices, Distance, Facing, Keeps, Stops, Noticing];

    private static Setting<Npc> To(Ability ability) => new((to, from) => to.Let(ability, from.To(ability)));

    private static Setting<Npc> Chasing(Action<Chase, Chase> take, Predicate<Chase>? used = null) => new((to, from) => take(to.Chase, from.Chase), npc => npc.Chases && used?.Invoke(npc.Chase) != false);
}
