using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class GiverDialog(Workspace workspace, Map map, int x, int y, int item) : EventDialog(workspace, "New event that gives an effect")
{
    private const uint GraphicField = 1;

    private readonly EffectGiver _giver = new(map, x, y) { Item = item };
    private readonly GraphicPicker _graphics = new();
    private readonly NeedField _needs = new(workspace);

    public override string Making => $"the event that gives an effect on map {map.Id:0000}";

    public override List<EventChange> Make(NewRecords records)
    {
        _giver.Needs = _needs.Of(records);
        return _giver.Make(work.EffectSystem);
    }

    protected override string? Fields(Game game)
    {
        _label = LabelWidth("Effect", "Graphic", "Only while", "Sound", "Message");
        EffectRow(ref _giver.Item, work.EffectSystem.Items);
        FormLabel("Graphic", _label);
        _graphics.Field(game, work, GraphicField, "Graphic", GraphicKind.Character, ref _giver.Graphic, ref _giver.Place);
        _graphics.Draw(game, work);
        FormLabel("Only while", _label);
        _needs.Draw("##needs", Field);
        SoundRow("Sound", "giving", ref _giver.Sound);
        FormLabel("Message", _label);
        InputLines("##message", ref _giver.Text, new Vector2(Field, LinesTall(3)));
        FormLabel("", _label);
        ImGui.Checkbox("Stays after the player has taken the effect", ref _giver.Stays);
        return _giver.Item == 0 ? "Pick the effect." : _needs.Ready ? null : "Pick what it needs.";
    }
}
