namespace Ayumu_Yumeji.GUI;

internal readonly record struct PaneSize(float Shown, float Least, float Most)
{
    public static PaneSize Of(float picked, float least, float most) => new(Math.Clamp(picked, least, MathF.Max(least, most)), least, most);

    public float Moved(float by) => Of(Shown + by, Least, Most).Shown;
}
