using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Playtest
{
    public static List<string>? Arguments(Workspace work, Game game, bool easy, (int Map, int X, int Y)? at, bool testMode, string root, out string folder, out string problem)
    {
        var s = work.Settings;
        (problem, folder) = ("", root);
        if (!easy) return [testMode ? "TestPlay" : "NormalPlay", s.PlayTitle ? "ShowTitle" : "HideTitle", s.PlayFullscreen ? "FullScreen" : "Window"];

        var arguments = new List<string>();
        var starters = new List<Starter>();
        if (at == null && s.PlayMode == ChangedSave && work.Settings.Experiment("changed_save"))
        {
            if (Changed(work, game, out problem) is not { } saves) return null;
            arguments.AddRange(["--save-path", saves, "--load-game-id", "1"]);
        }
        else if (at == null && s.PlayMode is LoadSave or ChangedSave)
        {
            if (!Game.SaveFiles(work.SaveFolder(game)).Any(save => save.Slot == s.PlaySave))
            {
                problem = $"The game folder has no Save{s.PlaySave:00}.lsd to load.";
                return null;
            }
            arguments.AddRange(["--load-game-id", s.PlaySave.ToString()]);
        }
        else
        {
            if (at != null || s.PlayMode == NewGame) arguments.Add("--new-game");
            var start = at;
            if (start == null && s.PlayStart) start = (s.PlayStartMap, s.PlayStartX, s.PlayStartY);
            if (start is { } place)
            {
                if (!game.MapFiles.ContainsKey(place.Map))
                {
                    problem = $"The playtest's starting position is on map {place.Map:0000}, which {(game.HasMap(place.Map) ? "has no file" : "doesn't exist")}.";
                    return null;
                }
                arguments.AddRange(["--start-map-id", place.Map.ToString(), "--start-position", place.X.ToString(), place.Y.ToString()]);
            }
            int actors = game.Database.Count(DbSections.Actors);
            var party = s.PlayParty ? s.PlayPartyActors.Where(id => id >= 1 && id <= actors).ToList() : [];
            if (party.Count > 0)
            {
                arguments.Add("--start-party");
                arguments.AddRange(party.Select(id => id.ToString()));
                starters.AddRange(party.Select(id => Kit(game, s.PlayPartyKits, id)).Where(kit => kit.Changed).Select(kit => kit.Starter));
            }
        }
        if (testMode) arguments.Add("--test-play");
        if (!s.PlayTitle) arguments.Add("--hide-title");
        arguments.Add(s.PlayFullscreen ? "--fullscreen" : "--window");
        if (s.PlayNoMusic) arguments.AddRange(["--music-volume", "0"]);
        if (s.PlayNoSound) arguments.AddRange(["--sound-volume", "0"]);
        if (s.PlayNoRtp) arguments.Add("--no-rtp");
        if (work.Translation is { } language) arguments.AddRange(["--language", language.Code]);
        if (!s.PlayNoEncounters && starters.Count == 0) return arguments;
        try
        {
            PlaytestCopy.Make(root, work.Data.Copy, game.Encoding, s.PlayNoEncounters, starters);
        }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            problem = $"Could not make the copy of the game for the playtest: {ex.Message}";
            return null;
        }
        folder = work.Data.Copy;
        if (!arguments.Contains("--save-path")) arguments.AddRange(["--save-path", root]);
        return arguments;
    }

    private static string? Changed(Workspace work, Game game, out string problem)
    {
        var s = work.Settings;
        problem = "";
        if (Game.SaveFiles(work.SaveFolder(game)).FirstOrDefault(save => save.Slot == s.PlaySave).Path is not { } path)
        {
            problem = $"The game folder has no Save{s.PlaySave:00}.lsd to start from.";
            return null;
        }
        string? badOn = Numbers(s.PlaySwitchesOn, out var on), badOff = Numbers(s.PlaySwitchesOff, out var off);
        if ((badOn ?? badOff) is { } bad)
        {
            problem = $"Can't read \"{bad}\" in the switches. Use numbers or ranges like 40-45.";
            return null;
        }
        var values = new List<(int Id, int Value)>();
        foreach (string part in s.PlayVariables.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] sides = part.Split('=', StringSplitOptions.TrimEntries);
            if (sides.Length != 2 || !int.TryParse(sides[0], out int id) || id < 1 || id > FileLimits.Names || !int.TryParse(sides[1], out int value))
            {
                problem = $"Can't read \"{part}\" in the variables. Use pairs like 3=10.";
                return null;
            }
            values.Add((id, value));
        }
        try
        {
            var save = SaveFile.Load(path, game.Encoding);
            foreach (int id in on) save.SetSwitch(id, true);
            foreach (int id in off) save.SetSwitch(id, false);
            foreach (var (id, value) in values) save.SetVariable(id, value);
            if (s.PlayStart && game.MapFiles.ContainsKey(s.PlayStartMap))
            {
                var size = work.Index?.MapSizes.GetValueOrDefault(s.PlayStartMap) ?? default;
                save.MoveParty(s.PlayStartMap, s.PlayStartX, s.PlayStartY, size.Width, size.Height);
            }
            string folder = work.Data.Playtest;
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "Save01.lsd"), save.ToBytes());
            return folder;
        }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            problem = $"Could not write the changed save: {ex.Message}";
            return null;
        }
    }

    private static string? Numbers(string text, out List<int> numbers)
    {
        numbers = [];
        foreach (string part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] ends = part.Split('-', StringSplitOptions.TrimEntries);
            if (ends.Length == 1 && int.TryParse(ends[0], out int one) && one >= 1 && one <= FileLimits.Names) numbers.Add(one);
            else if (ends.Length == 2 && int.TryParse(ends[0], out int from) && int.TryParse(ends[1], out int to) && from >= 1 && to >= from && to <= FileLimits.Names)
                for (int id = from; id <= to; id++) numbers.Add(id);
            else return part;
        }
        return null;
    }
}
