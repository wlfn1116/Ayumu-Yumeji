using System.Numerics;

namespace Ayumu_Yumeji.GUI;

internal sealed class ThemeColor
{
    private readonly Vector3 _dark;
    private readonly bool _mixed, _legible;
    private ThemePalette? _palette;
    private Vector4 _shown, _onCanvas;

    private ThemeColor(int r, int g, int b, bool mixed, bool legible) => (_dark, _mixed, _legible) = (new Vector3(r, g, b) / 255f, mixed, legible);

    public static ThemeColor Surface(int r, int g, int b) => new(r, g, b, mixed: true, legible: false);

    public static ThemeColor Ink(int r, int g, int b) => new(r, g, b, mixed: true, legible: true);

    public static ThemeColor Hue(int r, int g, int b) => new(r, g, b, mixed: false, legible: true);

    public static ThemeColor Of(int r, int g, int b) => r == g && g == b ? Ink(r, g, b) : Hue(r, g, b);

    public Vector4 OnCanvas => Renewed()._onCanvas;

    public static implicit operator Vector4(ThemeColor color) => color.Renewed()._shown;

    private ThemeColor Renewed()
    {
        var now = Theme.Palette;
        if (_palette == now) return this;
        (_shown, _onCanvas) = (In(now), In(now.OnCanvas));
        _palette = now;
        return this;
    }

    private Vector4 In(ThemePalette palette)
    {
        var color = _mixed ? palette.Mixed(_dark) : _dark;
        return new Vector4(_legible ? palette.Legible(color, _dark) : color, 1f);
    }
}
