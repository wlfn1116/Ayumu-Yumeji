namespace Ayumu_Yumeji.Lcf;

public sealed class Chipset
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string File { get; init; } = "";
    public short[] Terrain { get; init; } = [];
    public byte[] PassLower { get; init; } = [];
    public byte[] PassUpper { get; init; } = [];
    public int AnimationType { get; init; }
    public int AnimationSpeed { get; init; }

    public int Ground =>
        Array.FindIndex(PassLower, pass => (pass & (Pass.Any | Pass.Above | Pass.Wall | Pass.Counter)) == Pass.Any) is > 0 and var kind ? TileId.OfLowerKind(kind) : 0;

    public bool Same(Chipset other) =>
        (File, AnimationType, AnimationSpeed) == (other.File, other.AnimationType, other.AnimationSpeed) && Terrain.AsSpan().SequenceEqual(other.Terrain) &&
        PassLower.AsSpan().SequenceEqual(other.PassLower) && PassUpper.AsSpan().SequenceEqual(other.PassUpper);
}
