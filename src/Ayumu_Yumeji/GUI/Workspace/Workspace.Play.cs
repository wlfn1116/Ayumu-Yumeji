using System.ComponentModel;
using System.Diagnostics;

using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Workspace
{
    public void Play((int Map, int X, int Y)? at, bool testMode)
    {
        if (Playing() is not var (game, root, player, own)) return;
        bool easy = player != null;
        if (!easy && (at != null || !Runs(own)))
        {
            Log.LogWarning((at != null ? "Starting on a chosen square needs EasyRPG Player. " : $"There is no {Players} to start the game with. ") + Playtest.GetPlayer);
            return;
        }
        if (Playtest.Arguments(this, game, easy, at, testMode, root, out string folder, out string problem) is not { } arguments)
        {
            Log.LogWarning(problem);
            return;
        }
        if (UnsavedMaps() > 0) Log.LogWarning("The game runs from its saved files, so unsaved changes aren't included.");
        Launch(player, own, root, folder, arguments, command => $"Started {command}");
    }

    private (Game Game, string Root, string? Player, string Own)? Playing() =>
        Game is { } game && Root(game) is { } root ? (game, root, Playtest.Player(this, game), Path.Combine(root, "RPG_RT.exe")) : null;

    private const string Players = Playtest.RunsRpgRt ? "EasyRPG Player or RPG_RT.exe" : "EasyRPG Player";

    private static bool Runs(string own) => Playtest.RunsRpgRt && File.Exists(own);

    private void Launch(string? player, string own, string root, string project, IEnumerable<string> arguments, Func<string, string> started)
    {
        var start = new ProcessStartInfo(player ?? own) { WorkingDirectory = root, UseShellExecute = false };
        bool beside = player == null || string.Equals(Path.GetDirectoryName(player), Path.TrimEndingDirectorySeparator(project), StringComparison.OrdinalIgnoreCase);
        foreach (string argument in beside ? arguments : ["--project-path", project, .. arguments]) start.ArgumentList.Add(argument);
        try
        {
            Process.Start(start)?.Dispose();
            Log.Log(started($"{Path.GetFileName(start.FileName)} {string.Join(' ', start.ArgumentList)}"));
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            Log.LogError($"Could not start {start.FileName}: {ex.Message}");
        }
    }

    public void BattleTest(int troop)
    {
        if (Playing() is not var (game, root, player, own)) return;
        bool easy = player != null;
        if (!easy && !Runs(own))
        {
            Log.LogWarning($"There is no {Players} to run the battle test with. {Playtest.GetPlayer}");
            return;
        }
        List<string> arguments = easy ? ["--battle-test", troop.ToString()] : ["BattleTest", "HideTitle", Settings.PlayFullscreen ? "FullScreen" : "Window", troop.ToString()];
        if (game.Database.Is2003)
        {
            var system = game.Database.Single(DbSections.System);
            var def = LcfSchema.Struct("System");
            if (LcfValue.Int(system, def.Field("battletest_terrain")!, true) > 0)
                foreach (string key in (string[])["battletest_formation", "battletest_condition", "battletest_terrain"])
                    arguments.Add(LcfValue.Int(system, def.Field(key)!, true).ToString());
        }
        if (easy) arguments.Add(Settings.PlayFullscreen ? "--fullscreen" : "--window");
        if (easy && Translation is { } language) arguments.AddRange(["--language", language.Code]);
        Launch(player, own, root, root, arguments,
               command => $"Started a battle test with troop {troop:0000} {LogColor.White(Term(game.Database.Name(DbSections.Troops, troop)))} ({command}).");
    }
}
