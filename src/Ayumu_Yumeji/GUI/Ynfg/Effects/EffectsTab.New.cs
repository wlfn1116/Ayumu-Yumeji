using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class EffectsTab
{
    private const string NewTitle = "New effect";

    private readonly GraphicPicker _newGraphics = new();
    private string _newName = "", _newGraphic = "";
    private int _newPlace;
    private bool _openNew;

    private void AskNew() => (_newName, _newGraphic, _newPlace, _openNew) = ("", "", 0, true);

    private void DrawNew(Game game)
    {
        OpenAsked(NewTitle, ref _openNew);
        if (!BeginDialog(NewTitle)) return;
        float label = LabelWidth("Graphic", "Name");
        FormLabel("Name", label);
        ImGui.SetNextItemWidth(Em(20f));
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        Input("##effect_name", ref _newName);
        FormLabel("Graphic", label);
        _newGraphics.Field(game, work, GraphicField, "Graphic", GraphicKind.Character, ref _newGraphic, ref _newPlace);
        _newGraphics.Draw(game, work);
        string name = _newName.Trim();
        string? problem = name.Length == 0 || _newGraphic.Length == 0 ? "Needs a name and a graphic." : work.FullIndex == null ? work.MapsUnread : null;
        if (DialogButtons(problem: problem)) Change(name, records => _picked = work.EffectSystem.Make(records, name, _newGraphic, _newPlace));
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
