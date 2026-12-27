using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class MapMusic
{
    private readonly SoundPlayer _player = new();
    private string _asked = "", _name = "";
    private (Map? Map, PageOverlay? Pages) _askedFor;
    private Sound? _found;
    private (Map? Map, PageOverlay? Pages, int Edits) _foundFor;
    private double _foundAt = double.NegativeInfinity;
    private Task<Sound?>? _arrivals;
    private (int Map, int Version) _arrivalsFor;
    private (string? Folder, int Map, Sound? Music) _arrived;
    private (int Version, MapBgm? Bgm) _bgm;

    public string FileName { get; private set; } = "";

    public bool Heard => _player.Playing;

    public void Update(Workspace work, Map? map, bool on)
    {
        if (_bgm.Version != work.GameVersion) _bgm = default;
        if (map == null || work.Game is not { } game)
        {
            Stop();
            (_found, _foundFor, _askedFor, FileName) = (null, default, default, "");
            return;
        }
        double now = ImGui.GetTime();
        var foundFor = (map, work.Pages, game.Tree.Edits);
        if (foundFor != _foundFor || now - _foundAt > 1.0 || _arrivals is { IsCompleted: true })
        {
            (_found, _foundFor, _foundAt) = (Wanted(work, game, map), foundFor, now);
            FileName = _found is { Plays: true } found ? Path.GetFileName(game.FilePath("Music", found.Name)) ?? found.Name : "";
        }
        if (on && !work.Sounds.Playing && _arrivals != null) return;
        if (!on || work.Sounds.Playing || _found is not { Plays: true } music)
        {
            Stop();
            return;
        }
        string? path = game.FilePath("Music", music.Name);
        string asked = path ?? music.Name;
        var askedFor = (map, work.Pages);
        bool same = string.Equals(asked, _asked, StringComparison.OrdinalIgnoreCase), elsewhere = askedFor != _askedFor;
        if (!same || elsewhere && (music.Tempo, music.Balance) != (_player.Playback.Tempo, _player.Playback.Balance))
        {
            _player.Stop();
            (_asked, _name) = (asked, music.Name);
            if (path != null) _player.Play(path, same ? music with { FadeIn = 0 } : music, loop: true);
            else if (!ResourceUses.SilentWithoutFile("Music", music.Name)) work.Log.LogError($"Music\\{music.Name} is not in the game folder.");
        }
        if (elsewhere) _player.Take(music);
        _askedFor = askedFor;
        _player.Follow(music);
    }

    public void Advance(Workspace work)
    {
        if (_player.Update() is { } failed) work.Log.LogError($"Could not play Music\\{_name}: {failed}");
    }

    public void Stop()
    {
        _player.Stop();
        _asked = "";
    }

    private Sound? Wanted(Workspace work, Game game, Map map)
    {
        var (known, music) = MapBgm.Own(game, map, work.Pages);
        if (known || work.Index is not { } index)
        {
            if (_arrivals != null) (_arrivals, _arrivalsFor) = (null, default);
            return music;
        }
        if (_arrivalsFor != (map.Id, work.GameVersion))
        {
            var bgm = _bgm.Bgm ?? new MapBgm(game, index);
            _bgm = (work.GameVersion, bgm);
            int target = map.Id;
            _arrivalsFor = (target, work.GameVersion);
            _arrivals = Task.Run(() => bgm.ArrivalMusic(target));
        }
        if (_arrivals is { IsCompleted: true } done)
            (_arrived, _arrivals) = ((game.Folder, map.Id, done.IsCompletedSuccessfully ? done.Result : null), null);
        return _arrived.Folder == game.Folder && _arrived.Map == map.Id ? _arrived.Music : null;
    }
}
