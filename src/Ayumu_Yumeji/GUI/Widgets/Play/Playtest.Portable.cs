using System.ComponentModel;
using System.Diagnostics;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Playtest
{
    public const string GetPlayer = "Install it, or choose it in Settings under Game files.", PlayerTypes = "*";
    public const string PlayerHelp = "EasyRPG Player, which plays the games. When this is empty, an installed one is used. One in the game folder is still used first.";
    public const bool RunsRpgRt = false;

    private const string Command = "easyrpg-player", App = "EasyRPG Player.app", Flatpak = "org.easyrpg.player";
    private const string NotExecutable = "The file isn't marked as executable. Turn that on in its properties.";
    private const int ForeignProgram = 8, PermissionDenied = 13, CannotRun = 126, CannotLoad = 127;

    private static readonly string[] Beside = [Command, App, "Player.app"];
    private static readonly string[] Usual =
    [
        "/Applications/" + App, "/opt/homebrew/bin/" + Command, "/usr/local/bin/" + Command, "/usr/bin/" + Command, "/usr/games/" + Command,
        "/var/lib/flatpak/exports/bin/" + Flatpak,
    ];

    public static string? Problem(string path) => Program(path) is not { } program ? MainWindow.NoSuchFile : IsExecutable(program) ? null : NotExecutable;

    public static string? Player(Workspace work, Game game)
    {
        var beside = Programs(Beside.Select(name => Path.Combine(game.Folder, name)).Concat(AppImages(game.Folder)));
        if ((beside.Find(IsExecutable) ?? Program(OnDisk.Typed(work.Settings.EasyRpgPlayer))) is { } wanted) return wanted;
        var installed = Programs(Installed());
        return installed.Find(IsExecutable) ?? beside.FirstOrDefault() ?? installed.FirstOrDefault();
    }

    public static void Start(ProcessStartInfo start, Workspace work)
    {
        try
        {
            if (Process.Start(start) is { } player) _ = Follow(player, work);
        }
        catch (Win32Exception ex)
        {
            throw new IOException(ex.NativeErrorCode switch
            {
                PermissionDenied when !IsExecutable(start.FileName) => NotExecutable,
                ForeignProgram => "The file isn't a program for this computer.",
                int error => new Win32Exception(error).Message,
            }, ex);
        }
    }

    private static async Task Follow(Process player, Workspace work)
    {
        using (player)
        {
            string name = Path.GetFileName(player.StartInfo.FileName);
            await player.WaitForExitAsync();
            if (player.ExitCode is CannotRun or CannotLoad)
                work.Log.LogError(work.PlayProblem = $"{name} could not start because something it needs is missing. Start it in a terminal to see what.");
        }
    }

    private static IEnumerable<string> Installed()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] own = [Path.Combine(home, "Applications"), Path.Combine(home, "AppImages"), Path.Combine(home, ".local", "bin")];
        var searched = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Where(Path.IsPathFullyQualified);
        return Usual.Append(Path.Combine(own[0], App)).Append(Path.Combine(home, ".local/share/flatpak/exports/bin", Flatpak))
            .Concat(searched.Concat(own).Select(folder => Path.Combine(folder, Command))).Concat(own.SelectMany(AppImages));
    }

    private static IEnumerable<string> AppImages(string folder) =>
        LcfIO.Readable(() => Directory.EnumerateFiles(folder, "easyrpg*player*.AppImage", OnDisk.AnyCase).OrderByDescending(File.GetLastWriteTimeUtc).ToList()) ?? [];

    private static List<string> Programs(IEnumerable<string> paths) => [.. paths.Select(Program).OfType<string>()];

    private static string? Program(string path)
    {
        if (File.Exists(path)) return path;
        string inside = Path.Combine(path, "Contents", "MacOS");
        return path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(inside) ? LcfIO.Readable(() => Directory.EnumerateFiles(inside).Order().FirstOrDefault()) : null;
    }

    private static bool IsExecutable(string path)
    {
        if (OperatingSystem.IsWindows()) return true;
        try { return (File.GetUnixFileMode(path) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0; }
        catch (Exception ex) when (LcfIO.Failed(ex)) { return false; }
    }
}
