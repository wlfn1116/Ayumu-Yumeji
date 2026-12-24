using Tomlyn.Model;

namespace Ayumu_Yumeji.Config;

internal readonly record struct ThemeColors(string Background, string Text, string Accent);

internal sealed partial class AppSettings
{
    public static readonly (string Name, ThemeColors Colors)[] ReadyThemes =
    [
        ("Dark", new("#15171D", "#DFE2E8", "#388BD9")),
        ("Black", new("#08080A", "#DFE2E8", "#388BD9")),
        ("Light", new("#F0F2F5", "#20232A", "#2676C8")),
        ("Purple", new("#1A1523", "#E4DEEE", "#9668E0")),
        ("Pink", new("#22161D", "#F0E0E8", "#E05C96")),
        ("Red", new("#221516", "#F0DFE0", "#D9474C")),
        ("Green", new("#121A16", "#DCE8E0", "#3AA068")),
        ("Brown", new("#211B16", "#EBE1D2", "#D0863C")),
    ];

    public string Theme = ReadyThemes[0].Name;
    public readonly SortedDictionary<string, ThemeColors> OwnThemes = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<string> ThemeNames => ReadyThemes.Select(theme => theme.Name).Where(name => !OwnThemes.ContainsKey(name)).Concat(OwnThemes.Keys);

    public ThemeColors Colors => Find(Theme)!.Value;

    private ThemeColors? Find(string name)
    {
        if (OwnThemes.TryGetValue(name, out var own)) return own;
        foreach (var (ready, colors) in ReadyThemes)
            if (ready.Equals(name, StringComparison.OrdinalIgnoreCase)) return colors;
        return null;
    }

    public void AddTheme() => Keep("My theme", Colors);

    public void RenameTheme(string name)
    {
        var colors = Colors;
        OwnThemes.Remove(Theme);
        Keep(name, colors);
    }

    public void DeleteTheme()
    {
        OwnThemes.Remove(Theme);
        Theme = ReadyThemes[0].Name;
    }

    private void Keep(string wanted, ThemeColors colors)
    {
        Theme = wanted;
        for (int number = 2; Find(Theme) != null; number++) Theme = $"{wanted} {number}";
        OwnThemes[Theme] = colors;
    }

    private void LoadThemes(TomlTable themes)
    {
        foreach (var (name, value) in themes)
            if (value is TomlArray { Count: 3 } colors && colors.OfType<string>().Where(IsColour).ToArray() is [var background, var text, var accent])
                OwnThemes[name] = new ThemeColors(background, text, accent);
    }
}
