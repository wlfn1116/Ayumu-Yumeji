using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class SoundFonts
{
    private static readonly string[] Folders = ["/usr/share/soundfonts", "/usr/share/sounds/sf2", "/usr/local/share/soundfonts"];

    private static string? _found;

    public static string Chosen { get; set; } = "";

    public static string? Found()
    {
        if (Chosen.Length > 0) return File.Exists(Chosen) ? Chosen : null;
        if (OperatingSystem.IsMacOS()) return null;
        return _found ??= Folders.Prepend(AppContext.BaseDirectory).Where(Directory.Exists)
            .Select(folder => Directory.EnumerateFiles(folder, "*.sf2", OnDisk.AnyCase).Order().FirstOrDefault()).FirstOrDefault(file => file != null);
    }
}
