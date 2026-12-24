namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private string[] _paletteOf = [];
    private int _paletteVersion;
    private uint[] _stops = [];
    private uint _unreached;

    private static uint Hex(int rgb, float alpha = 1f) =>
        (uint)(rgb >> 16 & 0xFF | (rgb >> 8 & 0xFF) << 8 | (rgb & 0xFF) << 16) | (uint)MathF.Round(Math.Clamp(alpha, 0f, 1f) * 255f) << 24;

    private static uint Faded(uint color, float alpha) => color & 0x00FFFFFF | (uint)MathF.Round((color >> 24) * alpha) << 24;

    private static readonly uint Plain = Hex(0x9AA3B2), Apart = Hex(0x6B7280), Empty = Hex(0x1A1C23),
                                 Line = Hex(0x8C95A6), Lit = Hex(0xFFFFFF), NameText = Hex(0xD0D5DE);
    private static readonly uint[] RouteColours = [Hex(0xFFFD00), Hex(0xFF4FD8), Hex(0x2FE6FF), Hex(0xFF6A3D), Hex(0xA98BFF), Hex(0x9BFF4A)];
    private static readonly uint[] Hues = [Hex(0x338CED), Hex(0xE76624), Hex(0x00A888)];

    private static uint Backing => Faded(GameArt.Back, 0.82f);

    private uint RouteColour(int number)
    {
        if (number < RouteColours.Length) return RouteColours[number];
        float hue = (0.13f + number * 0.618034f) % 1f * 6f, fall = hue - MathF.Floor(hue);
        const float high = 1f, low = 0.35f;
        var (r, g, b) = Lcf.Picture.OfHue((int)hue, high, ((int)hue & 1) == 0 ? low + (high - low) * fall : high - (high - low) * fall, low);
        return Hex((int)(r * 255f) << 16 | (int)(g * 255f) << 8 | (int)(b * 255f));
    }

    private void ReadPalette()
    {
        var settings = work.Settings;
        string[] now = [.. settings.ExplorerGradient, settings.ExplorerUnreachedColour];
        if (_paletteOf.AsSpan().SequenceEqual(now)) return;
        (_paletteOf, _paletteVersion) = (now, _paletteVersion + 1);
        _stops = [.. settings.ExplorerGradient.Select(c => Hex(Convert.ToInt32(c[1..], 16)))];
        _unreached = Hex(Convert.ToInt32(settings.ExplorerUnreachedColour[1..], 16));
    }

    private uint Shade(float along)
    {
        if (_stops.Length < 2) return _stops.Length == 1 ? _stops[0] : Plain;
        float at = Math.Clamp(along, 0f, 1f) * (_stops.Length - 1);
        int from = Math.Min((int)at, _stops.Length - 2);
        float mix = at - from;
        uint a = _stops[from], b = _stops[from + 1];
        uint Channel(int shift) => (uint)MathF.Round((a >> shift & 0xFF) * (1f - mix) + (b >> shift & 0xFF) * mix) << shift;
        return Channel(0) | Channel(8) | Channel(16) | 0xFF000000u;
    }
}
