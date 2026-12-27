using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class ReactionDialog(Workspace workspace, Map map, MapEvent ev, EventPage page, int effect) : EventDialog(workspace, map)
{
    private const uint GraphicField = 1;
    private static readonly string[] Kinds =
    [
        "It runs away from the player", "It comes closer to the player", "It stands still", "The player can walk through it", "Its graphic changes", "It disappears",
        "It runs a common event instead", "It only appears then", "It only works then",
    ];

    private readonly EventReaction _reaction = new(map, ev, page);
    private readonly NeedField _when = new(workspace, needed: true, effect);
    private readonly GraphicPicker _graphics = new();

    public override string Title => "Make the event react";

    public override string Making => $"EV{ev.Id:0000}'s reaction on map {_map.Id:0000}";

    protected override void Make(NewRecords draft)
    {
        _reaction.When = _when.Of(draft)!.Value;
        _reaction.Make(draft);
    }

    protected override string? Fields(Game game)
    {
        _label = LabelWidth("Page", "While", "Reaction", "Graphic", "Common event", "Sound otherwise", "Message otherwise");
        PageRow(ev, ref _reaction.Page);
        FormLabel("While", _label);
        _when.Draw("##when", Field);
        Row("Reaction");
        Dropdown("##kind", ref _reaction.Kind, Kinds);
        ImGui.BeginDisabled(_reaction.Kind != ReactionKind.ChangeLook);
        FormLabel("Graphic", _label);
        _graphics.Field(game, work, GraphicField, "Graphic", GraphicKind.Character, ref _reaction.Graphic, ref _reaction.Place);
        ImGui.EndDisabled();
        _graphics.Draw(game, work);
        ImGui.BeginDisabled(_reaction.Kind != ReactionKind.RunEvent);
        Row("Common event");
        CommonEvent("##runs", ref _reaction.Runs);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(_reaction.Kind != ReactionKind.OnlyWork);
        FormLabel("", _label);
        ImGui.Checkbox("The player shakes their head otherwise", ref _reaction.ShakesHead);
        SoundRow("Sound otherwise", "refusing", ref _reaction.Refusing);
        FormLabel("Message otherwise", _label);
        InputLines("##refusal", ref _reaction.Refusal, new Vector2(Field, LinesTall(3)));
        ImGui.EndDisabled();
        if (_reaction.Kind == ReactionKind.OnlyWork) StoredNote("message", _reaction.Refusal, game.Encoding, Field, _label);
        return _when.Shape is { } when ? _reaction.Problem(game.Database, when) : "Pick what it reacts to.";
    }
}
