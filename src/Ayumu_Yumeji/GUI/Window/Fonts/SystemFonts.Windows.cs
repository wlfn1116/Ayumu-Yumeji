namespace Ayumu_Yumeji.GUI;

internal static class SystemFonts
{
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");

    private static FontFile? Of(string name) => Path.Combine(Folder, name) is var path && File.Exists(path) ? new(path) : null;

    private static FontFile? First(params ReadOnlySpan<string> names)
    {
        foreach (string name in names)
            if (Of(name) is { } font) return font;
        return null;
    }

    public static FontFile? Text() => First("YuGothM.ttc", "YuGothR.ttc", "meiryo.ttc", "msgothic.ttc", "msmincho.ttc", "segoeui.ttf");

    public static FontFile? Latin() => Of("segoeui.ttf");

    public static IEnumerable<FontFile> Fallbacks() => new[] { "segoeui.ttf", "seguisym.ttf", "malgun.ttf", "msyh.ttc" }.Select(Of).OfType<FontFile>();

    public static FontFile? Fixed() => Of("msgothic.ttc");

    public static FontFile? FixedLatin() => Of("consola.ttf");

    public static FontFile? Icons() => First("SegoeIcons.ttf", "segmdl2.ttf");
}
