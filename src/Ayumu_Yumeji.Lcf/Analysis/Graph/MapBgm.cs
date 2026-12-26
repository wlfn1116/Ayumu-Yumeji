using System.Collections.Concurrent;

namespace Ayumu_Yumeji.Lcf;

public sealed class MapBgm(Game game, GameIndex index)
{
    private readonly ILookup<int, MapLink> _from = index.Links.ToLookup(link => link.At.Map);
    private readonly ILookup<int, int> _into = index.Links.Where(link => link.At.Map != link.ToMap).ToLookup(link => link.ToMap, link => link.At.Map);
    private readonly HashSet<int> _commons = [.. game.Database.CommonEvents.Values.Where(common => common.Commands.Any(Touches)).Select(common => common.Id)];
    private readonly ConcurrentDictionary<int, Dictionary<CommandPlace, (bool Echo, Sound? Music)>> _beside = new();

    public static (bool Known, Sound? Music) Own(Game game, Map map, IPageState pages)
    {
        Sound? start = null;
        var songs = new List<Sound>();
        var openers = new List<int>();
        bool stops = false, clash = false;
        foreach (var ev in map.Events.Values.OrderBy(ev => ev.Id))
        {
            if (PageRules.Active(ev, pages, game.Database.Is2003) is not { Trigger: 3 or 4 } page) continue;
            bool sure = true;
            int away = int.MaxValue;
            openers.Clear();
            foreach (var (line, command) in page.Commands.Index())
            {
                int depth = command.DepthAt(line);
                while (openers.Count <= depth) openers.Add(0);
                bool always = sure;
                for (int level = 0; level < depth && always; level++) always = openers[level] == Cmd.Loop;
                openers[depth] = command.Code;
                if (depth >= away) continue;
                away = int.MaxValue;
                if (Moves(command))
                {
                    if (always) break;
                    (sure, away) = (false, depth);
                }
                else if (command.Code == Cmd.PlayMemorizedBgm) return (true, null);
                else if (command.Code is Cmd.JumpToLabel or Cmd.EndEvent) sure = false;
                else if (command.Code is Cmd.PlayBgm or Cmd.FadeOutBgm)
                {
                    var music = command.Code == Cmd.PlayBgm ? Heard(Sound.Of(command, game.Encoding)) : Sound.None;
                    if (music == Sound.None) stops |= always;
                    else
                    {
                        if (!songs.Exists(song => Same(song, music))) songs.Add(music);
                        if (always && start is { } first) clash |= !Same(first, music);
                        else if (always) start = music;
                    }
                }
            }
        }
        if (clash) return (true, null);
        if (start != null) return (true, start);
        if (stops) return (true, songs.Count switch { 0 => Sound.None, 1 => songs[0], _ => null });
        if (game.Tree.MusicOf(map.Id) is { Music.Length: > 0 } info) return (true, Heard(info.Bgm));
        return songs.Count switch { 0 => (false, null), 1 => (true, songs[0]), _ => (true, null) };
    }

    public Sound? ArrivalMusic(int target)
    {
        var heard = new List<Sound>();
        int ways = 0;
        foreach (var link in index.Links)
        {
            if (link.ToMap != target || link.At.Map == target) continue;
            var (echo, music) = _beside.GetOrAdd(link.At.Map, Leaving).GetValueOrDefault(link.At);
            if (echo && _into[link.At.Map].Any() && _into[link.At.Map].All(from => from == target)) continue;
            ways++;
            if (music is { } song) heard.Add(song);
        }
        return heard.GroupBy(music => music.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(same => same.Count() * 2 > ways) is { } most
            ? most.GroupBy(music => music).MaxBy(same => same.Count())!.Key
            : null;
    }

    private Dictionary<CommandPlace, (bool Echo, Sound? Music)> Leaving(int source)
    {
        var found = new Dictionary<CommandPlace, (bool Echo, Sound? Music)>();
        if (source == 0)
        {
            foreach (var link in _from[0])
                if (game.Database.CommonEvents.TryGetValue(link.At.Event, out var common))
                    found[link.At] = (false, Around(common.Commands, link.At.Line, null, link.At.Event).Music);
            return found;
        }
        if (LcfIO.Readable(() => game.LoadMap(source)) is not { } map) return found;
        var (known, before) = Own(game, map, game.Database.NewGame);
        foreach (var link in _from[source])
        {
            if (!map.Events.TryGetValue(link.At.Event, out var ev) || ev.Page(link.At.Page) is not { } page) continue;
            var (near, music) = Around(page.Commands, link.At.Line, map, link.At.Event);
            found[link.At] = near ? (false, music) : (!known, before);
        }
        return found;
    }

    private (bool Near, Sound? Music) Around(EventCommand[] commands, int line, Map? map, int self)
    {
        if (line < 0 || line >= commands.Length) return (true, null);
        foreach (int step in (int[])[1, -1])
        {
            int level = commands[line].Indent;
            for (int i = line + step; i >= 0 && i < commands.Length; i += step)
            {
                var command = commands[i];
                level = Math.Min(level, command.Indent);
                if (command.Indent > level) continue;
                if (Moves(command))
                {
                    if (step < 0) return (true, null);
                    break;
                }
                if (Touches(command) || command.Code == Cmd.CallEvent && Calls(command, map, self))
                    return (true, command.Code == Cmd.PlayBgm ? Heard(Sound.Of(command, game.Encoding)) : command.Code == Cmd.FadeOutBgm ? Sound.None : null);
            }
        }
        return (false, null);
    }

    private bool Calls(EventCommand command, Map? map, int self) => command.Arg(0) switch
    {
        0 => _commons.Contains(command.Arg(1)),
        1 => map != null && map.Events.TryGetValue(command.Arg(1) == MapEvent.This ? self : command.Arg(1), out var ev) &&
             ev.Page(command.Arg(2))?.Commands.Any(Touches) == true,
        _ => false
    };

    private static bool Moves(EventCommand command) =>
        command.PartyTarget != null || command.PartyMapVariable != 0 || command.Code is Cmd.GameOver or Cmd.ReturnToTitle;

    private static bool Touches(EventCommand command) => command.Code is Cmd.PlayBgm or Cmd.FadeOutBgm or Cmd.PlayMemorizedBgm;

    private static bool Same(Sound a, Sound b) =>
        string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);

    private static Sound Heard(Sound music) => music.Plays && music.Volume > 0 ? music : Sound.None;
}
