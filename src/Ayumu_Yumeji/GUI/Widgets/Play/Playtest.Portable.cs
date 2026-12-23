using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Playtest
{
    public const string GetPlayer = "Install it, or choose it in Settings under Game files.", PlayerTypes = "*";
    public const string PlayerHelp = "EasyRPG Player, which plays the games. When this is empty, an installed one is used.";
    public const bool RunsRpgRt = false;

    private const string Command = "easyrpg-player";

    private static readonly string[] Beside = [Command, "EasyRPG Player.app", "Player.app"];
    private static readonly string[] Installed =
    [
        "/Applications/EasyRPG Player.app", "/opt/homebrew/bin/" + Command, "/usr/local/bin/" + Command, "/usr/bin/" + Command, "/usr/games/" + Command,
        "/var/lib/flatpak/exports/bin/org.easyrpg.player",
    ];

    public static bool IsPlayer(string path) => Program(path) != null;

    public static string? Player(Workspace work, Game game)
    {
        string chosen = OnDisk.Typed(work.Settings.EasyRpgPlayer), home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Beside.Select(name => Path.Combine(game.Folder, name)).Append(chosen).Concat(Installed)
            .Append(Path.Combine(home, "Applications", "EasyRPG Player.app")).Append(Path.Combine(home, ".local/share/flatpak/exports/bin/org.easyrpg.player"))
            .Select(Program).FirstOrDefault(found => found != null);
    }

    private static string? Program(string path)
    {
        if (File.Exists(path)) return path;
        string inside = Path.Combine(path, "Contents", "MacOS");
        return path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(inside) ? Directory.EnumerateFiles(inside).Order().FirstOrDefault() : null;
    }
}
