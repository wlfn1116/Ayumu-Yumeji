using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private const uint TransferField = 1, PairField = 2, EdgeField = 3, ChaserField = 4;

    private readonly PlacePicker _transferTo = new();
    private bool _openScatter, _openTemplate, _openRare, _openVehicle;
    private (int X, int Y) _scatterAt, _transferFrom, _vehicleAt;
    private int _scatterCopies = 10, _scatterWithin = 5;
    private int _templateOf, _rareOf, _chaserOf, _rareChance = 20, _rareVariable = 1, _vehicle;
    private string _templateName = "";
    private (int Variable, int[] All, int[] Here)? _rareCommons;
    private bool _rareHereOnly = true;

    private void DrawSquareDialogs(Game game, Map map)
    {
        DrawScatterDialog(map);
        _transferTo.Draw(game, work);
        TakeTransfer(game, map);
        DrawTemplateDialog(map);
        DrawRareDialog(game, map);
        DrawVehicleDialog(map);
    }

    private void DrawScatterDialog(Map map)
    {
        OpenAsked("Scatter copies", ref _openScatter);
        if (!BeginDialog("Scatter copies")) return;
        float label = LabelWidth("Copies", "Max distance in squares");
        FormLabel("Copies", label);
        ImGui.SetNextItemWidth(NumberWidth);
        if (ImGui.InputInt("##scatter_copies", ref _scatterCopies, 0, 0)) _scatterCopies = Math.Clamp(_scatterCopies, 1, map.Width * map.Height);
        FormLabel("Max distance in squares", label);
        ImGui.SetNextItemWidth(NumberWidth);
        if (ImGui.InputInt("##scatter_within", ref _scatterWithin, 0, 0)) _scatterWithin = Math.Clamp(_scatterWithin, 1, Math.Max(map.Width, map.Height));
        if (DialogButtons()) Scatter(map, _scatterAt.X, _scatterAt.Y, _scatterCopies, _scatterWithin);
        ImGui.EndPopup();
    }

    private void TakeTransfer(Game game, Map map)
    {
        var (x, y) = _transferFrom;
        if (_transferTo.Took(TransferField, out int toMap, out int toX, out int toY)) NewTransferEvent(game, map, x, y, toMap, toX, toY, _transferTo.Direction);
        if (_transferTo.Took(PairField, out toMap, out toX, out toY)) NewTransferPair(game, map, x, y, toMap, toX, toY, _transferTo.Direction);
        if (_transferTo.Took(EdgeField, out toMap, out toX, out toY)) NewEdgeExits(game, map, x, y, toMap, toX, toY);
        if (_transferTo.Took(ChaserField, out toMap, out toX, out toY) && map.Events.TryGetValue(_chaserOf, out var chaser))
            MakeChaser(game, map, chaser, toMap, toX, toY);
    }

    private void DrawTemplateDialog(Map map)
    {
        OpenAsked("Save as template", ref _openTemplate);
        if (!BeginDialog("Save as template")) return;
        FormLabel("Name", LabelWidth("Name"));
        ImGui.SetNextItemWidth(Em(16f));
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        InputHint("##template_name", "", ref _templateName);
        string name = string.Concat(_templateName.Trim().Split(Path.GetInvalidFileNameChars()));
        if (DialogButtons(ready: name.Length > 0) && map.Events.TryGetValue(_templateOf, out var source)) SaveTemplate(map, source, name);
        ImGui.EndPopup();
    }

    private void DrawRareDialog(Game game, Map map)
    {
        OpenAsked("Make the event rare", ref _openRare);
        if (!BeginDialog("Make the event rare")) return;
        float label = LabelWidth("Appears 1 time in", "Variable for the roll");
        FormLabel("Appears 1 time in", label);
        ImGui.SetNextItemWidth(NumberWidth);
        if (NumberInput("##rare_chance", ref _rareChance, game.Runtime.Note(Measure.Variable, _rareChance))) _rareChance = Math.Max(2, _rareChance);
        FormLabel("Variable for the roll", label);
        ImGui.SetNextItemWidth(NumberWidth);
        if (ImGui.InputInt("##rare_variable", ref _rareVariable, 0, 0)) _rareVariable = Math.Clamp(_rareVariable, 1, FileLimits.Names);
        ImGui.SameLine();
        TextSlot(Gray, work.Records(DbSections.Variables).Name(_rareVariable) is { Length: > 0 } named ? named : "(no name)", Em(16f));
        int[] changing = RareCommonEvents(game, map);
        if (DialogButtons() && map.Events.TryGetValue(_rareOf, out var rare)) MakeRare(game, map, rare, _rareChance, _rareVariable, changing);
        ImGui.EndPopup();
    }

    private int[] RareCommonEvents(Game game, Map map)
    {
        var db = game.Database;
        if (_rareCommons is not { } commons || commons.Variable != _rareVariable)
        {
            var run = MapEdits.CommonEventsRunOn(db, map, work.Index?.BattleCalls ?? []);
            var all = MapEdits.CommonEventsToClear(db, map.Id, _rareVariable);
            _rareCommons = commons = (_rareVariable, all, run == null ? all : MapEdits.CommonEventsToClear(db, map.Id, _rareVariable, run));
        }
        if (commons.All.Length == 0) return commons.All;
        ImGui.Spacing();
        if (commons.Here.Length < commons.All.Length) ImGui.Checkbox("Only common events that can run on this map", ref _rareHereOnly);
        int[] changing = _rareHereOnly ? commons.Here : commons.All;
        if (changing.Length == 0)
        {
            ImGui.TextDisabled("No common events will change.");
            return changing;
        }
        ImGui.TextDisabled("Common events that will change:");
        ImGui.BeginChild("##rare_commons", new Vector2(Em(24f), MathF.Min(changing.Length, 8) * ImGui.GetTextLineHeightWithSpacing()));
        foreach (int id in changing) TextSlot(Gray, work.Label(id, db.CommonEventName(id)), Em(22f));
        ImGui.EndChild();
        return changing;
    }

    private void DrawVehicleDialog(Map map)
    {
        OpenAsked("Set vehicle starting position", ref _openVehicle);
        if (!BeginDialog("Set vehicle starting position")) return;
        FormLabel("Vehicle", LabelWidth("Vehicle"));
        bool taken = false;
        for (int i = 0; i < MapTree.VehicleNames.Length; i++)
        {
            if (i > 0) ImGui.SameLine(0, Em(1.2f));
            if (ImGui.RadioButton(MapTree.VehicleNames[i], _vehicle == i)) _vehicle = i;
            taken |= DoubleClicked();
        }
        ImGui.Spacing();
        bool enter = EnterKey() && ImGui.IsWindowFocused();
        bool ok = Theme.PrimaryButton("OK", DialogButton);
        ImGui.SameLine();
        if (!CancelButton() && (ok || taken || enter))
        {
            work.SetStart(_vehicle + 1, map.Id, _vehicleAt.X, _vehicleAt.Y);
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }
}
