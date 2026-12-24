using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class EffectsTab
{
    private const string NewTitle = "New effect", PlaceTitle = "Where the player goes";
    private const uint PlaceAsked = 3;
    private const float NewField = 24f;
    private static readonly string[] Kinds =
    [
        "(nothing special)", "Walks faster (Bicycle)", "Walks slower (Severed Head)", "Changes the weather (Umbrella, Yuki-onna)", "Kills NPCs (Knife)", "Fits through gaps (Midget)",
        "Calls NPCs (Cat)", "Scares NPCs away (Wolf from Yume 2kki)", "Stops NPCs (Stoplight)", "Makes the player invisible (Triangle Kerchief)", "Makes a sound (Flute)",
        "Goes back to the nexus (Medamaude)",
    ];

    private readonly GraphicPicker _newGraphics = new();
    private readonly PlacePicker _newPlaces = new();
    private NewEffect _new = NewEffect.Empty;
    private bool _openNew;

    private void AskNew() => (_new, _openNew) = (NewEffect.Empty, true);

    private void DrawNew(Game game)
    {
        OpenAsked(NewTitle, ref _openNew);
        if (!BeginDialog(NewTitle)) return;
        float label = LabelWidth("Graphic", "Weather"), field = Em(NewField);
        var (name, graphic, at, kind, sound, weather, to) = _new;
        FormLabel("Name", label);
        ImGui.SetNextItemWidth(field);
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        Input("##effect_name", ref name);
        FormLabel("Graphic", label);
        _newGraphics.Field(game, work, GraphicField, "Graphic", GraphicKind.Character, ref graphic, ref at);
        _newGraphics.Draw(game, work);
        FormLabel("Ability", label);
        ImGui.SetNextItemWidth(field);
        int ability = (int)kind;
        Dropdown("##ability", ref ability, Kinds);
        ImGui.BeginDisabled(!_new.Sounds);
        FormLabel("Sound", label);
        _form.Sound("new_sound", ref sound, field);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(kind != EffectKind.Weather);
        FormLabel("Weather", label);
        WeatherField(game.Runtime.Commands2003, ref weather, field, Weather.StrongRain.Type);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(kind != EffectKind.Returns);
        FormLabel("Place", label);
        _newPlaces.Field(game, work, PlaceAsked, PlaceTitle, ref to, field);
        _newPlaces.Draw(game, work);
        ImGui.EndDisabled();
        _new = new NewEffect(name, graphic, at, (EffectKind)ability, sound, weather, to);
        var made = _new with { Name = name.Trim() };
        if (DialogButtons(problem: work.FullIndex == null ? work.MapsUnread : made.Problem)) Change(made.Name, records => _picked = (work.EffectSystem.Make(records, made), 0));
        ImGui.EndPopup();
    }

    private void Change(string what, Action<NewRecords> change)
    {
        if (work.ReadOnly || work.FullIndex is not { } index) return;
        var records = work.NewRecords(index);
        change(records);
        work.WarnOutside(records, what);
        work.GameChanged();
    }
}
