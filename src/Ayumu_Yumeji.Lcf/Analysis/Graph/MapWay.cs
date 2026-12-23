namespace Ayumu_Yumeji.Lcf;

public enum WayKind : byte { Free, Chance, Conditional, Uncertain }

public readonly record struct WayTeleport(CommandPlace At, int X, int Y, int Through, int Guard, bool Several, int Times = 1)
{
    public WayKind Kind(Guard[] guards) => KindOf(guards, Guard, Several);

    public static WayKind KindOf(Guard[] guards, int guard, bool several) =>
        guards[guard].Odds.Chance ? WayKind.Chance
        : several || !guards[guard].Checkable ? WayKind.Uncertain : guards[guard].Any ? WayKind.Conditional : WayKind.Free;
}

public readonly record struct MapWay(int Count, WayKind Kind, WayTeleport[] Teleports)
{
    public bool Any => Count > 0;
    public WayTeleport First => Teleports[0];
}

public readonly record struct MapPair(int A, int B, MapWay Forth, MapWay Back)
{
    public bool Any => Forth.Any || Back.Any;
    public bool TwoWay => Forth.Any && Back.Any;

    public int Other(int node) => node == A ? B : A;

    public MapWay From(int node) => node == A ? Forth : Back;
    public MapWay To(int node) => node == A ? Back : Forth;
}
