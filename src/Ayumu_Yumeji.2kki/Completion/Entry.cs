using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public enum GroupKind { Wallpapers, SoundRoom, Puzzles, Worlds, Effects, MenuTypes, SoundEffects, ScreenBgm, Endings, Masks, List, Other }

public enum OtherKind { None, Event, PlaceReached, Item, MapRecorded, MapVisited, Hostile, OutOfReach, MapOutOfReach }

public enum NeedKind { Switch, Variable, Visit, Nights, Skill, Item, Hp, Effects, AllEffects, Puzzles, Nothing, Other }

public enum Stat { PlayTime, FirstClear, Slept, Steps, Kills }

public sealed class Need
{
    public NeedKind Kind { get; init; }
    public int Id { get; init; }
    public int Value { get; init; }
    public int Op { get; init; } = 1;
    public bool On { get; init; } = true;
    internal EventCommand? Branch { get; init; }
    internal bool Want { get; init; } = true;
}

public sealed record Place(int Map, int X, int Y, int Event);

public sealed record Art(string Folder, string Name, bool Keyed);

public sealed record Tune(string Folder, string Name, int Volume, int Tempo, int Balance);

public sealed class Entry
{
    public GroupKind Group { get; init; }
    public OtherKind Other { get; init; }
    public int Number { get; init; }
    public int Variant { get; init; }
    public int Weight { get; init; } = 1;
    public string Name { get; init; } = "";
    public string Detail { get; init; } = "";
    public bool Done { get; init; }
    public bool Wanted { get; init; } = true;
    public IReadOnlyList<Need> Needs { get; internal set; } = [];
    public bool Unlockable { get; internal set; }
    public bool Lockable { get; internal set; }
    public Place? Place { get; internal set; }
    public IReadOnlyList<Art> Pictures { get; init; } = [];
    public Tune? Tune { get; init; }
    public string Key { get; init; } = "";
}
