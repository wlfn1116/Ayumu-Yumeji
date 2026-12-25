using System.Diagnostics;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Playtest
{
    public const string GetPlayer = "Put Player.exe in the game folder, or choose it in Settings under Game files.", PlayerTypes = "*.exe";
    public const string PlayerHelp = "Plays the games that don't have EasyRPG Player's Player.exe in their own folder. A game's own Player.exe is still used first.";
    public const bool RunsRpgRt = true;

    public static string? Problem(string path) => File.Exists(path) ? null : MainWindow.NoSuchFile;

    public static string? Player(Workspace work, Game game)
    {
        string own = Path.Combine(game.Folder, "Player.exe"), chosen = OnDisk.Typed(work.Settings.EasyRpgPlayer);
        return File.Exists(own) ? own : chosen.Length > 0 && File.Exists(chosen) ? chosen : null;
    }

    public static void Start(ProcessStartInfo start, Workspace work) => Process.Start(start)?.Dispose();
}
