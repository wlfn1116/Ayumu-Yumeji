using Tomlyn;
using Tomlyn.Model;
using static Ayumu_Yumeji.Config.ConfigToml;

namespace Ayumu_Yumeji.Config;

internal sealed class SettingsFile(string file, string loaded)
{
    private static readonly (string Name, string[]? Keys)[] Kept =
    [
        ("game", ["recent", "code_page", "rtp_2000_folder", "rtp_2003_folder", "easyrpg_player", "sound_font"]),
        ("options", null), ("performance", null), ("experimental", null), ("updates", null), ("themes", null),
        ("yume2kki", ["ask_unlocks"]),
    ];

    private static readonly string[] Lists = ["recent", "off", "log_levels", "debug_areas"];

    private string _written = loaded;
    private string? _alone = Lcf.LcfIO.Readable(() => OwnFile.Read(file));

    public void Write(string path, string text)
    {
        string? stored = OwnFile.Read(path);
        AppSettings.Write(path, stored == _alone || string.IsNullOrWhiteSpace(stored) ? text : WithOthers(stored, text));
        _written = _alone = text;
    }

    private string WithOthers(string stored, string text)
    {
        if (Model(stored).Held is not { } there) return text;
        var (before, now) = (Toml.ToModel(_written), Toml.ToModel(text));
        foreach (var (name, keys) in Kept) TakeIn(Section(before, name), Section(there, name), Section(now, name), keys);
        return Toml.FromModel(now);
    }

    private static void TakeIn(TomlTable before, TomlTable there, TomlTable now, string[]? keys)
    {
        foreach (string key in keys ?? [.. before.Keys.Union(there.Keys)])
        {
            if (Same(before, there, key)) continue;
            if (Lists.Contains(key))
            {
                var (was, own) = (StrList(before, key), StrList(now, key));
                now[key] = StringArray(own.Except(was).Union(StrList(there, key).Except(was.Except(own))));
            }
            else if (!Same(before, now, key)) continue;
            else if (there.TryGetValue(key, out var value)) now[key] = value;
            else now.Remove(key);
        }
    }

    private static bool Same(TomlTable one, TomlTable other, string key) =>
        one.TryGetValue(key, out var value) == other.TryGetValue(key, out var held) &&
        (value is TomlArray values && held is TomlArray all ? values.SequenceEqual(all) : Equals(value, held));
}
