using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class EffectsTab
{
    private bool _withMapsUnder = true;
    private ((int Database, int Item) Of, string Part, Sound Sound) _typed = (default, "", Sound.None);
    private (int Version, List<int> Ids) _maps = (-1, []);

    private void DrawPart(string key, EffectDetails details, EffectPart? part)
    {
        ImGui.PushID(key);
        ImGui.BeginDisabled(part == null || work.ReadOnly);
        FormLabel("Sound", _label);
        var sound = part == null ? Sound.None : part.Sound is { Plays: true } has ? has : (_typed.Of, _typed.Part) == (_detailsOf, key) ? _typed.Sound : Sound.None;
        if (_form.Sound("sound", ref sound, Inner) && part != null) (part.Sound, _typed) = (sound, (_detailsOf, key, sound));
        FormLabel("Animation", _label);
        int animation = part?.Animation ?? 0, runs = part?.Runs ?? 0;
        ImGui.SetNextItemWidth(Inner - ImGui.GetFrameHeight() - InnerGap);
        if (NamePicker.Record("##animation", ref animation, work.Records(DbSections.Animations), Words.None) && part != null)
        {
            part.Animation = animation;
            _playing = (animation, ImGui.GetTime());
        }
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(animation == 0);
        if (PlayButton("##play", playing: false)) _playing = (animation, ImGui.GetTime());
        Tip("Plays it in the preview.");
        ImGui.EndDisabled();
        FormLabel("Common event", _label);
        ImGui.SetNextItemWidth(Fill);
        if (NamePicker.Among("##runs", ref runs, work.Records(DbSections.CommonEvents), details.Callable) && part != null) part.Runs = runs;
        ImGui.EndDisabled();
        ImGui.PopID();
    }

    private void DrawOff(EffectDetails details)
    {
        DrawPart("off", details, details.Unequipping);
        ImGui.BeginDisabled(details.Unequipping == null || work.ReadOnly);
        FormLabel("", _label);
        bool thrown = details.ThrownAway;
        if (ImGui.Checkbox("Throw the item away", ref thrown)) details.ThrownAway = thrown;
        ImGui.EndDisabled();
    }

    private void BeginOwn(string label, EffectDetails details, EffectPart? part, Action<NewRecords> add)
    {
        bool on = part != null;
        ImGui.BeginGroup();
        FormLabel(label, _label);
        ImGui.BeginDisabled(details.Equipped == 0 || work.ReadOnly || work.FullIndex == null);
        if (ImGui.Checkbox(Id("##has_", label), ref on))
        {
            if (part == null) Change($"what {work.Game!.Database.ItemName(_picked)} does", add);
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

    private void DrawAction(Database db, EffectDetails details)
    {
        BeginOwn("Key", details, details.Action, details.AddAction);
        int key = details.Action == null ? GameKeys.Shift : details.Key;
        ImGui.SetNextItemWidth(Fill);
        if (Dropdown("##key", ref key, GameKeys.Of(db.Is2003), GameKeys.Name)) details.Key = key;
        EndOwn(details);
        DrawPart("action", details, details.Action);
        ImGui.BeginDisabled(details.Action == null || work.ReadOnly);
        FormLabel("Toggle switch", _label);
        int toggles = details.Action?.Toggles ?? 0;
        ImGui.SetNextItemWidth(Fill);
        if (NamePicker.Record("##toggles", ref toggles, work.Records(DbSections.Switches), Words.None) && details.Action is { } action) action.Toggles = toggles;
        ImGui.EndDisabled();
    }

    private void DrawPassive(EffectDetails details)
    {
        BeginOwn("Repeat every", details, details.Passive, details.AddPassive);
        int every = details.Passive?.Every ?? 0;
        ImGui.SetNextItemWidth(NumberWidth);
        if (ImGui.InputInt("##every", ref every, 0, 0) && details.Passive is { } passive) passive.Every = Math.Max(0, every);
        Unit("x0.1 sec");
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
            if (HelpHovered()) ImGui.SetTooltip("Delete");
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
        if (to != null) Change($"the maps {game.Database.ItemName(_picked)} can't be equipped on", records => details.Forbid(records, [.. to.Distinct()]));
    }
}
