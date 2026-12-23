namespace Ayumu_Yumeji.Lcf;

public sealed class MapInfo : ITreeEntry
{
    internal const int AsParent = 0, OwnMusic = 2, Disabled = 2;

    public int Id { get; init; }
    public string Name { get; internal set; } = "";
    public int Parent { get; internal set; }
    public int Type { get; init; }
    public int MusicType { get; internal set; }
    public string Music { get; internal set; } = "";
    public ChunkList MusicSound { get; internal set; } = [];
    public int MusicFadeIn => MusicSound.Int(2);
    public int MusicVolume => MusicSound.Int(3, 100);
    public int MusicTempo => MusicSound.Int(4, 100);
    public int MusicBalance => MusicSound.Int(5, 50);
    public int Teleport { get; internal set; }
    public int Escape { get; internal set; }
    public int Save { get; internal set; }
    public int BackgroundType { get; internal set; }
    public string Background { get; internal set; } = "";
    public IReadOnlyList<int> Encounters { get; internal set; } = [];
    public int EncounterSteps { get; internal set; }
    public (int Left, int Top, int Right, int Bottom) Area { get; internal set; }
    public List<int> Children { get; } = [];
    public ChunkList Raw { get; init; } = [];

    public bool IsMap => Type == 1;
    public bool IsArea => Type == 2;
}
