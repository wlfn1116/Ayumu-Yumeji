namespace Ayumu_Yumeji.Lcf;

public enum NpcKind { Normal, Docile, Aggressive }

public enum NpcWitness { Nothing, RunsAway, Stares }

public sealed record Npc : ISettings<Npc>
{
    private int _to;

    public NpcKind Kind;
    public NpcWitness Seeing;
    public bool FearsWeapons;
    public NpcTalk Talk = new();
    public NpcDeath Death = new();
    public Chase Chase = new();

    public bool To(Ability ability) => (_to >> (int)ability & 1) != 0;

    public void Let(Ability ability, bool on) => _to = on ? _to | 1 << (int)ability : _to & ~(1 << (int)ability);

    public Npc Copy() => this with { Talk = Talk with { }, Death = Death with { }, Chase = Chase with { } };

    public Npc Turned() => new()
    {
        _to = ~_to, Kind = Chases ? NpcKind.Normal : NpcKind.Aggressive, Seeing = Seeing == NpcWitness.Stares ? NpcWitness.RunsAway : NpcWitness.Stares, FearsWeapons = !FearsWeapons,
        Talk = Talk.Turned(), Death = Death.Turned(), Chase = Chase.Turned(),
    };

    public bool Chases => Kind != NpcKind.Normal;

    public bool Dies => To(Ability.Kill);

    public bool Struck => Dies || Provoked;

    public bool Talks => Kind != NpcKind.Aggressive || Chase.Watches;

    public bool Sees => !Chases && Seeing != NpcWitness.Nothing;

    internal bool Watched => Kind == NpcKind.Docile || Kind == NpcKind.Aggressive && Chase.Watches;

    internal bool ByAlarm => Kind == NpcKind.Docile && Chase.Start == ChaseStart.AnyAttacked;

    internal bool Provoked => Kind == NpcKind.Docile && Chase.Start != ChaseStart.EventUsed;

    internal bool Hides(EventPage usual) => Kind == NpcKind.Aggressive && !Watched || Kind == NpcKind.Normal && usual.Follows();

    internal bool Wants(EventPage usual, Ability ability) => To(ability) && (ability != Ability.Hide || Hides(usual));

    internal int SwitchesNeeded(EventPage usual) => Watched || Sees ? Dies ? 2 : 1 : Dies || Array.Exists(NpcEvents.Others, ability => Wants(usual, ability)) ? 1 : 0;

    public string? Problem =>
        (Dies ? Death.Problem : null) ?? (Chases ? Chase.Problem : null) ??
        (Kind == NpcKind.Docile && Chase is { Start: ChaseStart.EventUsed, After: 0 } ? "Pick the event that sets it off." : null);
}
