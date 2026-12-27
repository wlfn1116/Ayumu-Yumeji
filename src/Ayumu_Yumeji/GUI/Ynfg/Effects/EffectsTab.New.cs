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
    private NewEffect? _new;
    private bool _openNew;

    private void AskNew() => (_new, _openNew) = (NewEffect.Empty(work.EffectSystem), true);

    private void DrawNew(Game game)
    {
        OpenAsked(NewTitle, ref _openNew);
        if (_new == null || !BeginDialog(NewTitle)) return;
        float label = LabelWidth(WhenUnequipped), field = Em(NewField);
        var (name, graphic, at, kind, sounds, weather, to) = _new;
        FormLabel("Name", label);
        ImGui.SetNextItemWidth(field);
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        Input("##effect_name", ref name);
        StoredNote("name", name, game.Encoding, field, label);
        FormLabel("Graphic", label);
        _newGraphics.Field(game, work, GraphicField, "Graphic", GraphicKind.Character, ref graphic, ref at);
        _newGraphics.Draw(game, work);
        FormLabel("Ability", label);
        ImGui.SetNextItemWidth(field);
        int ability = (int)kind;
        Dropdown("##ability", ref ability, Kinds);
        ImGui.BeginDisabled(!_new.HasSound);
        SoundRows("new_sound", ref sounds, label, field, several: _new.HasAction);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(kind != EffectKind.Weather);
        FormLabel("Weather", label);
        var falls = weather.Weather;
        WeatherField(game.Runtime.Commands2003, ref falls, field, Weather.StrongRain.Type);
        weather = weather with { Weather = falls };
        EndRows(ref weather, picksUnequipped: true, picksSwitched: work.EffectSystem.UsualWeather.Switched == WeatherEnd.GoesOn, label, field);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(kind != EffectKind.Returns);
        FormLabel("Place", label);
        _newPlaces.Field(game, work, PlaceAsked, PlaceTitle, ref to, field);
        _newPlaces.Draw(game, work);
        ImGui.EndDisabled();
        _new = new NewEffect(name, graphic, at, (EffectKind)ability, sounds, weather, to);
        var made = _new with { Name = name.Trim() };
        if (DialogButtons(problem: work.FullIndex == null ? work.MapsUnread : made.Problem)) Change(made.Name, records => _picked = (work.EffectSystem.Make(records, made), 0));
        ImGui.EndPopup();
    }

    private void Change(string what, Action<NewRecords> change)
    {
        if (work.ReadOnly || work.FullIndex is not { } index) return;
        var records = work.NewRecords(index);
        change(records);
        if (records.Changes is { Count: > 0 } changes) work.RecordOnMaps(what, changes);
        work.WarnOutside(records.Outside, what);
        work.GameChanged();
    }
}
