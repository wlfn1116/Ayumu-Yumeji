namespace Ayumu_Yumeji.GUI;

internal readonly record struct PackedFile(string Name, byte[] Data, UnixFileMode Mode = default)
{
    public const string Damaged = "The download is damaged.";
}
