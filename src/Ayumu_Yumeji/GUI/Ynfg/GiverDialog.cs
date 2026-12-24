using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class GiverDialog(Workspace workspace, Map map, int x, int y, int item) : EventDialog(workspace, "New event that gives an effect")
{
    private const uint GraphicField = 1;

    private readonly EffectGiver _giver = new(workspace.Game!, workspace.FullIndex, workspace.EffectSystem, map, x, y) { Item = item };
    private readonly GraphicPicker _graphics = new();
    private readonly NeedField _needs = new(workspace);

    public override string Making => $"the event that gives an effect on map {map.Id:0000}";

    public override List<EventChange> Make(NewRecords records)
    {
        _giver.Needs = _needs.Of(records);
        return _giver.Make(work.EffectSystem, records);
    }

    protected override string? Fields(Game game)
    {
        _label = LabelWidth("Effect", "Graphic", "Only while", "Sound", "Animation", "Message");
        EffectRow(ref _giver.Item, work.EffectSystem.Items);
        FormLabel("Graphic", _label);
        _graphics.Field(game, work, GraphicField, "Graphic", GraphicKind.Character, ref _giver.Graphic, ref _giver.Place);
        _graphics.Draw(game, work);
        FormLabel("Only while", _label);
        _needs.Draw("##needs", Field);
        SoundRow("Sound", "giving", ref _giver.Sound);
        AnimationRow("Animation", "##animation", ref _giver.Animation);
        Tip("It's shown on the player.");
        FormLabel("Message", _label);
        string text = _giver.Text ?? game.Database.ItemName(_giver.Item);
        if (InputLines("##message", ref text, new Vector2(Field, LinesTall(3)))) _giver.Text = text;
        FormLabel("", _label);
        ImGui.Checkbox("Raises the player's level by 1", ref _giver.RaisesLevel);
        Tip("In Yume Nikki and its fangames, the level goes up with every effect the player finds.");
        FormLabel("", _label);
        ImGui.Checkbox("Stays after the player has taken the effect", ref _giver.Stays);
        return _giver.Item == 0 ? "Pick the effect." : _needs.Ready ? null : "Pick what it needs.";
    }
}
