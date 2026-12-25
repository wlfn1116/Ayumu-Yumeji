using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly (string Name, string Chance, int Bit)[] TerrainBattles =
    [
        ("Preemptive attack", "special_back_party", 0), ("Back attack", "special_back_enemies", 1),
        ("Pincer attack", "special_lateral_party", 2), ("Surprise attack", "special_lateral_enemies", 3),
    ];
    private static readonly string[] TerrainBackgrounds = LcfSchema.Choices("Terrain_BGAssociation"), TerrainDepths = LcfSchema.Choices("Terrain_Depth")[1..];
    private static readonly (string Name, string Key, int Shallow, int Deep)[] TerrainGrid =
        [("Top Y", "grid_top_y", 112, 132), ("Elongation", "grid_elongation", 392, 196), ("Inclination", "grid_inclination", 16000, 24000)];
    private static readonly (string Key, string Name)[] TerrainPassages =
        [("boat_pass", "Boat can pass"), ("ship_pass", "Ship can pass"), ("airship_pass", "Airship can pass"), ("airship_land", "Airship can land")];
    private static readonly string[] TerrainDisplays = LcfSchema.Choices("Terrain_BushDepth");

    private void DrawTerrain(Game game, ChunkList record)
    {
        var def = LcfSchema.Struct("Terrain");
        var terrain = _form.On(def, record);
        bool later = _form.Is2003;
        BeginPage(later ? 56f : 52f, 339f);

        if (later) Panel([137f, 89f, 113f], [0f, 0f, 0f, 0f, 1f], 15.5f);
        else Panel([137f, 89f, 113f], [0f, 0f, 1f], 10f);
        Box("Name", 0, 0);
        terrain.TextBox("name", EasyRest);
        DrawEasyButton(terrain, EasyTerrain);
        EndBox();
        Box("Damage", 1, 0);
        terrain.Number("damage", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
        EndBox();
        Box("Encounter rate", 2, 0);
        UnitNumber(terrain, "encounter_rate", 0, PlayerLimits.MostInt, "%");
        EndBox();

        Box("Vehicle passage settings", 0, 1);
        foreach (int i in InPartLines(TerrainPassages.Length, 2)) terrain.Check(TerrainPassages[i].Key, TerrainPassages[i].Name);
        EndBox();
        Box("Character display", 1, 1, 2);
        int display = terrain.Int("bush_depth");
        foreach (int i in InPartLines(TerrainDisplays.Length, 2))
        {
            ImGui.BeginDisabled(terrain.Locked);
            if (ImGui.RadioButton(TerrainDisplays[i], i == display) && i != display) terrain.Set("bush_depth", i);
            ImGui.EndDisabled();
        }
        EndBox();

        if (later) DrawTerrain2003(game, terrain);
        else
        {
            Box("Battle background graphic", 0, 2, 3);
            PictureField(game, terrain, "Battle background graphic", "background_name", "Backdrop", Rest(Em(4f), 1));
            EndBox();
        }
        EndPage();
    }

    private void DrawTerrain2003(Game game, Bound terrain)
    {
        Box("Footsteps", 0, 2);
        terrain.Sound("footstep");
        terrain.Check("on_damage_se", "Only when damage is taken");
        EndBox();

        Box("Battle formation rate", 1, 2, 2);
        var flags = terrain.Def.Field("special_flags")!;
        float names = 0f;
        foreach (var battle in TerrainBattles) names = MathF.Max(names, OptionRow.ControlWidth(battle.Name, null));
        foreach (int i in InPartLines(TerrainBattles.Length, 2))
        {
            var (name, chance, bit) = TerrainBattles[i];
            float from = ImGui.GetCursorPosX();
            bool on = LcfValue.Bit(terrain.Record, flags, bit);
            ImGui.BeginDisabled(terrain.Locked);
            bool ticked = ImGui.Checkbox(name, ref on);
            ImGui.EndDisabled();
            if (ticked)
            {
                LcfValue.SetBit(terrain.Record, flags, bit, on, TerrainBattles.Length);
                _form.Touched = true;
            }
            SkipTo(from + names + ImGui.GetStyle().ItemSpacing.X);
            ImGui.BeginDisabled(!on);
            terrain.Number(chance, 0, 100, ShortNumberWidth);
            Unit("%");
            ImGui.EndDisabled();
        }
        EndBox();

        Box("Field depth", 0, 3, 3);
        if (terrain.Radios("grid_location", TerrainDepths, first: 1))
            foreach (var grid in TerrainGrid) terrain.Set(grid.Key, terrain.Int("grid_location") == 1 ? grid.Shallow : grid.Deep);
        foreach (var grid in TerrainGrid)
        {
            ImGui.SameLine(0, OptionGap);
            Labelled(grid.Name);
            if (terrain.Number(grid.Key, -PlayerLimits.MostInt, PlayerLimits.MostInt)) terrain.Set("grid_location", 0);
        }
        EndBox();

        Box("Battle background graphic", 0, 4, 3);
        terrain.Radios("background_type", TerrainBackgrounds);
        if (terrain.Int("background_type") == 0)
            PictureField(game, terrain, "Battle background graphic", "background_name", "Backdrop", Rest(Em(4f), 1));
        else if (PartLine("##frames", 2))
        {
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, "Background (back)");
            DrawTerrainFrame(game, terrain, "Background (back)", "background_a_name", "background_a_scrollh", "background_a_scrollv");
            ImGui.TableNextColumn();
            InlineLabel(Gray, "Background (front)");
            terrain.Check("background_b", "Display");
            ImGui.BeginDisabled(terrain.Int("background_b") == 0);
            DrawTerrainFrame(game, terrain, "Background (front)", "background_b_name", "background_b_scrollh", "background_b_scrollv");
            ImGui.EndDisabled();
            EndPartLine();
        }
        EndBox();
    }

    private void DrawTerrainFrame(Game game, Bound terrain, string title, string key, string across, string down)
    {
        float inner = InnerGap;
        PictureField(game, terrain, title, key, "Frame", Rest(Em(4f), 3), keyed: true);
        float names = MathF.Max(OptionRow.ControlWidth("Loop horizontally", null), OptionRow.ControlWidth("Loop vertically", null));
        float speed = ImGui.GetCursorPosX() + names + inner;
        foreach (var (name, scroll) in (ReadOnlySpan<(string, string)>)[("Loop horizontally", across), ("Loop vertically", down)])
        {
            terrain.Check(scroll, name);
            SkipTo(speed);
            ImGui.BeginDisabled(terrain.Int(scroll) == 0);
            terrain.Number(Id(scroll, "_speed"), -PlayerLimits.BackgroundSpeed, PlayerLimits.BackgroundSpeed, ShortNumberWidth);
            ImGui.EndDisabled();
        }
    }
}
