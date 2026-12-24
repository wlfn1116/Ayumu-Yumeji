using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class EffectsTab
{
    private const int Characters = 8;
    private const string Tenths = "x0.1 sec", InPreview = "Plays it in the preview.";

    private static readonly Weather NoChange = Weather.StrongRain with { Type = -1 };
    private static readonly int[] Weathers = [NoChange.Type, .. Weather.Types(is2003: false)], Weathers2003 = [NoChange.Type, .. Weather.Types(is2003: true)];

    private bool _withMapsUnder = true;
    private ((EffectSystem?, (int, int)) Of, string Part, Sound Sound) _typed = (default, "", Sound.None);
    private (int Version, List<int> Ids) _maps = (-1, []);

    private string Doing => $"what {work.Game!.Database.ItemName(_picked.Item)} does";

    private bool SoundRow(string label, string key, Sound held, out Sound sound)
    {
        FormLabel(label, _label);
        sound = held.Plays ? held : (_typed.Of, _typed.Part) == (_detailsOf, key) ? _typed.Sound : Sound.None;
        if (!_form.Sound(key, ref sound, Inner)) return false;
        _typed = (_detailsOf, key, sound);
        return true;
    }

    private bool AbilityRow(bool takes, ref int ability)
    {
        ImGui.BeginDisabled(!takes || work.ReadOnly || work.FullIndex == null);
        FormLabel("Ability", _label);
        ImGui.SetNextItemWidth(Fill);
        bool picked = Dropdown("##ability", ref ability, Abilities);
        ImGui.EndDisabled();
        if (!takes && ability > 0) Tip("The game's own events do this, so it can't be changed here.", disabled: true);
        return picked;
    }

    private static string WeatherName(int type) => type == NoChange.Type ? Unchanged : Words.Named(CommandText.Weathers, type);

    private static bool WeatherField(bool is2003, ref Weather weather, float width, int first)
    {
        int[] types = is2003 ? Weathers2003 : Weathers;
        var (type, power) = weather;
        float powers = ComboWidth(CommandText.WeatherPowers);
        ImGui.SetNextItemWidth(width - powers - InnerGap);
        bool picked = Dropdown("##weather", ref type, types.AsSpan(Array.IndexOf(types, first)), WeatherName);
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(type <= Weather.None.Type);
        ImGui.SetNextItemWidth(powers);
        picked |= Dropdown("##power", ref power, CommandText.WeatherPowers);
        ImGui.EndDisabled();
        weather = new Weather(type, power);
        return picked;
    }

    private void DrawPart(string key, EffectDetails details, EffectPart? part)
    {
        ImGui.PushID(key);
        ImGui.BeginDisabled(part == null || work.ReadOnly);
        if (SoundRow("Sound", key, part?.Sound ?? Sound.None, out var sound) && part != null) part.Sound = sound;
        FormLabel("Animation", _label);
        int animation = part?.Animation ?? 0, runs = part?.Runs ?? 0;
        ImGui.SetNextItemWidth(Inner - ImGui.GetFrameHeight() - InnerGap);
        if (NamePicker.Record("##animation", ref animation, work.Records(DbSections.Animations), Words.None) && part != null)
        {
            part.Animation = animation;
            _playing = (animation, false, ImGui.GetTime());
        }
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(animation == 0);
        if (PlayButton("##play", playing: false)) _playing = (animation, false, ImGui.GetTime());
        Tip(InPreview);
        ImGui.EndDisabled();
        FormLabel("Common event", _label);
        ImGui.SetNextItemWidth(Fill);
        if (NamePicker.Among("##runs", ref runs, work.Records(DbSections.CommonEvents), details.Callable) && part != null) part.Runs = runs;
        ImGui.EndDisabled();
        ImGui.PopID();
    }

    private void DrawChange(string key, EffectDetails details, EffectPart? part)
    {
        DrawPart(key, details, part);
        ImGui.BeginDisabled(part == null || work.ReadOnly);
        FormLabel("Flash", _label);
        bool flashes = part is { Flashes: true };
        if (ImGui.Checkbox(Id("##flash_", key), ref flashes)) part!.Flashes = flashes;
        Tip("The player flashes white.", disabled: true);
        ImGui.EndDisabled();
    }

    private void BeginOwn(string label, EffectDetails details, EffectPart? part, Action<NewRecords> add)
    {
        bool on = part != null;
        ImGui.BeginGroup();
        ImGui.BeginDisabled(details.Equipped == 0 || work.ReadOnly || work.FullIndex == null);
        FormLabel(label, _label);
        if (ImGui.Checkbox(Id("##has_", label), ref on))
        {
            if (part == null) Change(Doing, add);
            else details.Remove(part);
        }
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(part == null);
    }

    private static void EndOwn(EffectDetails details)
    {
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        ImGui.EndGroup();
        NeedsSwitch(details);
    }

    private void DrawAction(Game game, EffectDetails details)
    {
        ImGui.PushID("acting");
        BeginOwn("Key", details, details.Action, details.AddAction);
        int key = details.Action == null ? GameKeys.Shift : details.Key;
        ImGui.SetNextItemWidth(Fill);
        if (Dropdown("##key", ref key, GameKeys.Of(game.Database.Is2003), GameKeys.Name)) details.Key = key;
        EndOwn(details);
        int ability = (int)details.ActionAbility, lasts = details.Action?.Lasts ?? 0;
        void Act(int does, int time) => Change(Doing, records => details.SetAction(records, (Ability)does, time));
        if (AbilityRow(details.TakesActionAbility, ref ability)) Act(ability, Lcf.Abilities.UsualTime((Ability)ability));
        ImGui.BeginDisabled(!details.TakesActionAbility || ability == 0 || work.ReadOnly || work.FullIndex == null);
        FormLabel("Duration", _label);
        ImGui.SetNextItemWidth(NumberWidth);
        ImGui.InputInt("##lasts", ref lasts, 0, 0);
        if (TypedIn(out bool left)) work.Edits.WhenLeft(game.Database, left, _ => Act(ability, Math.Max(0, lasts)));
        Tip("How long the ability lasts. With 0, it stays on until the key is pressed again.", disabled: true);
        Unit(Tenths);
        ImGui.EndDisabled();
        DrawPart("action", details, details.Action);
        ImGui.BeginDisabled(details.Action == null || work.ReadOnly);
        FormLabel("Toggle switch", _label);
        int toggles = details.Action?.Toggles ?? 0;
        ImGui.SetNextItemWidth(Fill);
        if (NamePicker.Record("##toggles", ref toggles, work.Records(DbSections.Switches), Words.None) && details.Action is { } toggling) toggling.Toggles = toggles;
        FormLabel("Teleport", _label);
        var to = details.Action?.Teleport ?? default;
        float cross = ImGui.GetFrameHeight();
        if (_places.Field(game, work, PlaceAsked, PlaceTitle, ref to, -(cross + InnerGap)) && details.Action is { } moving) moving.Teleport = to;
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(to.Map == 0);
        if (GlyphButton("×##no_teleport", cross) && details.Action is { } staying) staying.Teleport = default;
        Tip("Delete");
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        ImGui.PopID();
    }

    private void DrawAttack(Database db, EffectDetails details)
    {
        var attack = details.Attack;
        void Set(EffectAttack to) => Change(Doing, records => details.SetAttack(records, to));
        ImGui.BeginDisabled(!details.Attacks || work.ReadOnly || work.FullIndex == null);
        FormLabel("Attack graphic", _label);
        if (ImGui.Button("Set...")) _graphics.Ask(AttackField, "Attack graphic", CharacterFolder, attack.Graphic, attack.Place, GraphicKind.Character);
        if (_graphics.Took(AttackField, out string graphic, out int place)) Set(attack with { Graphic = graphic, Place = place, Steps = Math.Min(attack.Steps, Characters - place) });
        ImGui.BeginDisabled(attack.Graphic.Length == 0);
        ImGui.SameLine(0, InnerGap);
        int steps = attack.Steps;
        ImGui.SetNextItemWidth(ShortNumberWidth);
        ImGui.InputInt("##steps", ref steps, 0, 0);
        if (TypedIn(out bool left)) work.Edits.WhenLeft(db, left, _ => Set(attack with { Steps = Math.Clamp(steps, 1, Characters - attack.Place) }));
        Tip("How many characters of the CharSet it shows in a row, 0.1 sec each.", disabled: true);
        Unit("frames");
        ImGui.SameLine();
        TextSlot(Gray, GraphicPicker.Shown(attack.Graphic, attack.Place), Inner - ImGui.GetFrameHeight() - InnerGap);
        ImGui.SameLine(0, InnerGap);
        if (PlayButton("##swing", playing: false)) _playing = (0, true, ImGui.GetTime());
        Tip(InPreview);
        ImGui.EndDisabled();
        if (SoundRow("Attack sound", "attack", attack.Sound, out var sound)) Set(attack with { Sound = sound });
        ImGui.EndDisabled();
    }

    private void DrawPassive(Game game, EffectDetails details)
    {
        int ability = (int)details.Ability;
        if (AbilityRow(details.TakesAbility, ref ability)) Change(Doing, records => details.SetAbility(records, (Ability)ability));
        var weather = details.Weather ?? NoChange;
        ImGui.BeginDisabled(details.Equipping == null || work.ReadOnly);
        FormLabel("Weather", _label);
        if (WeatherField(game.Runtime.Commands2003, ref weather, Inner, NoChange.Type)) details.Weather = weather.Type < 0 ? null : weather;
        ImGui.EndDisabled();
        DrawAttack(game.Database, details);
        BeginOwn("Repeat every", details, details.Passive, details.AddPassive);
        int every = details.Passive?.Every ?? 0;
        ImGui.SetNextItemWidth(NumberWidth);
        if (ImGui.InputInt("##every", ref every, 0, 0) && details.Passive is { } passive) passive.Every = Math.Max(0, every);
        Unit(Tenths);
        EndOwn(details);
        DrawPart("equipped", details, details.Passive);
    }

    private List<int> Maps(Game game)
    {
        if (_maps.Version != work.GameVersion) _maps = (work.GameVersion, [.. game.Tree.Maps.Values.Where(info => info.IsMap).Select(info => info.Id)]);
        return _maps.Ids;
    }

    private void DrawForbidden(Game game, EffectDetails details)
    {
        int[] maps = details.ForbiddenMaps;
        int[]? to = null;
        var names = work.Records("Map");
        float cross = ImGui.GetFrameHeight();
        ImGui.BeginGroup();
        ImGui.BeginDisabled(details.Equipped == 0 || work.ReadOnly || work.FullIndex == null);
        for (int i = 0; i < maps.Length; i++)
        {
            ImGui.PushID(i);
            int map = maps[i];
            ImGui.SetNextItemWidth(-(cross + InnerGap));
            if (NamePicker.Among("##map", ref map, names, Maps(game), zero: "")) to = [.. maps[..i], map, .. maps[(i + 1)..]];
            bool delete = DeleteOnItem();
            ImGui.SameLine(0, InnerGap);
            if (GlyphButton("×##delete", cross) || delete && to == null) to = [.. maps[..i], .. maps[(i + 1)..]];
            Tip("Delete");
            ImGui.PopID();
        }
        if (Glyphs.Button("Add map...", Glyph.Add)) ImGui.OpenPopup("##add_map");
        Tip("The effect can't be equipped there, and it's unequipped when the player gets there.", disabled: true);
        if (ImGui.BeginPopup("##add_map"))
        {
            ImGui.Checkbox("Add the maps under the picked one too", ref _withMapsUnder);
            if (NamePicker.Inside(names, Maps(game)) is > 0 and var added) to = [.. maps, .. _withMapsUnder ? game.Tree.Subtree(added).Where(id => game.Tree.Maps[id].IsMap) : [added]];
            ImGui.EndPopup();
        }
        ImGui.EndDisabled();
        ImGui.EndGroup();
        NeedsSwitch(details);
        if (to != null) Change($"the maps {game.Database.ItemName(_picked.Item)} can't be equipped on", records => details.Forbid(records, [.. to.Distinct()]));
    }
}
