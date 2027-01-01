using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal readonly record struct PlayPlace(int Map, int X, int Y, bool Conditions = false);

internal sealed partial class Playtest
{
    public static List<string>? Arguments(Workspace work, Game game, bool easy, PlayPlace? at, bool testMode, string root, out string folder, out string problem)
    {
        var s = work.Settings;
        (problem, folder) = ("", root);
        if (!easy) return [testMode ? "TestPlay" : "NormalPlay", s.PlayTitle ? "ShowTitle" : "HideTitle", s.PlayFullscreen ? "FullScreen" : "Window"];

        var arguments = new List<string>();
        var starters = new List<Starter>();
        bool changed = at == null && s.PlayMode == ChangedSave && s.Experiment("changed_save"), loads = at == null && !changed && s.PlayMode is LoadSave or ChangedSave;
        var start = loads ? null : at ?? (s.PlayStart ? new PlayPlace(s.PlayStartMap, s.PlayStartX, s.PlayStartY) : null);
        if (start is { } place && !(game.HasMap(place.Map) && game.MapFiles.ContainsKey(place.Map)))
        {
            problem = $"The playtest's starting position is on map {place.Map:0000}, which {(game.HasMap(place.Map) ? "has no file" : "doesn't exist")}.";
            return null;
        }
        if (loads)
        {
            if (!work.Saves(game, out string? unread).Any(save => save.Slot == s.PlaySave))
            {
                problem = unread ?? $"The game folder has no Save{s.PlaySave:00}.lsd to load.";
                return null;
            }
            arguments.AddRange(["--load-game-id", s.PlaySave.ToString()]);
        }
        else if (changed || at is { Conditions: true })
        {
            if ((changed ? Changed(work, game, start, out problem) : WithConditions(work, game, start, starters, out problem)) is not { } saves) return null;
            arguments.AddRange(["--save-path", saves, "--load-game-id", "1"]);
        }
        else
        {
            if (at != null || s.PlayMode == NewGame) arguments.Add("--new-game");
            if (start is { } from) arguments.AddRange(["--start-map-id", from.Map.ToString(), "--start-position", from.X.ToString(), from.Y.ToString()]);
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

    private static string? Changed(Workspace work, Game game, PlayPlace? start, out string problem)
    {
        var s = work.Settings;
        problem = "";
        if (work.Saves(game, out string? unread).FirstOrDefault(save => save.Slot == s.PlaySave).Path is not { } path)
        {
            problem = unread ?? $"The game folder has no Save{s.PlaySave:00}.lsd to start from.";
            return null;
        }
        int most = work.Records(DbSections.Switches).Most;
        string? badOn = Numbers(s.PlaySwitchesOn, most, out var on), badOff = Numbers(s.PlaySwitchesOff, most, out var off);
        if ((badOn ?? badOff) is { } bad)
        {
            problem = $"Can't read \"{bad}\" in the switches. Use numbers or ranges like 40-45.";
            return null;
        }
        var values = new List<(int Id, int Value)>();
        foreach (string part in s.PlayVariables.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] sides = part.Split('=', StringSplitOptions.TrimEntries);
            if (sides.Length != 2 || !int.TryParse(sides[0], out int id) || id < 1 || id > work.Records(DbSections.Variables).Most || !int.TryParse(sides[1], out int value))
            {
                problem = $"Can't read \"{part}\" in the variables. Use pairs like 3=10.";
                return null;
            }
            values.Add((id, value));
        }
        return Written(work, game, start, () =>
        {
            var save = SaveFile.Load(path, game.Encoding);
            foreach (int id in on) save.SetSwitch(id, true);
            foreach (int id in off) save.SetSwitch(id, false);
            foreach (var (id, value) in values) save.SetVariable(id, value);
            return save;
        }, out problem);
    }

    private static string? WithConditions(Workspace work, Game game, PlayPlace? start, List<Starter> starters, out string problem)
    {
        var pages = work.Pages;
        var facts = pages.Facts.ToList();
        return Written(work, game, start, () =>
        {
            var save = SaveFile.Of(pages, game);
            foreach (var (kind, id, value) in facts)
                if (kind == NeedKind.Actor && value != 0 && !save.InParty(id)) work.Log.LogWarning($"Actor {work.Label(DbSections.Actors, id)} isn't in the party, because it only has room for {SaveFile.MostParty}.");
            if (pages.Save != null) return save;
            foreach (var kit in save.Party.Select(actor => Initial(game, actor)).Where(kit => kit.Worn.Any(TakenAway)))
                starters.Add(kit with { Worn = [.. kit.Worn.Select(item => TakenAway(item) ? 0 : item)] });
            return save;
        }, out problem);

        bool TakenAway(int item) => facts.Contains((NeedKind.Item, item, 0));
    }

    private static string? Written(Workspace work, Game game, PlayPlace? start, Func<SaveFile> make, out string problem)
    {
        problem = "";
        try
        {
            var save = make();
            if (start is { } at) save.MoveParty(game.Tree, game.LoadMap(at.Map), at.X, at.Y);
            string folder = work.Data.Playtest;
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "Save01.lsd"), save.ToBytes());
            return folder;
        }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            problem = $"Could not write the save for the playtest: {ex.Message}";
            return null;
        }
    }

    private static string? Numbers(string text, int most, out List<int> numbers)
    {
        numbers = [];
        foreach (string part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] ends = part.Split('-', StringSplitOptions.TrimEntries);
            if (ends.Length == 1 && int.TryParse(ends[0], out int one) && one >= 1 && one <= most) numbers.Add(one);
            else if (ends.Length == 2 && int.TryParse(ends[0], out int from) && int.TryParse(ends[1], out int to) && from >= 1 && to >= from && to <= most)
                for (int id = from; id <= to; id++) numbers.Add(id);
            else return part;
        }
        return null;
    }
}
