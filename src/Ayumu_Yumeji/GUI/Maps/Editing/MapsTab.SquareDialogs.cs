using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private const uint TransferField = 1, PairField = 2, EdgeField = 3;

    private readonly PlacePicker _transferTo = new();
    private bool _openScatter, _openTemplate, _openVehicle;
    private (int X, int Y) _scatterAt, _transferFrom, _vehicleAt;
    private int _scatterCopies = 10, _scatterWithin = 5;
    private int _templateOf, _vehicle;
    private string _templateName = "";

    private void DrawSquareDialogs(Game game, Map map)
    {
        DrawScatterDialog(map);
        _transferTo.Draw(game, work);
        TakeTransfer(game, map);
        DrawTemplateDialog(map);
        if (_making?.Draw(game) is { } plan) Make(game, map, _making, plan);
        DrawVehicleDialog(map);
    }

    private void DrawScatterDialog(Map map)
    {
        OpenAsked("Scatter copies", ref _openScatter);
        if (!BeginDialog("Scatter copies")) return;
        float label = LabelWidth("Copies", "Max distance in squares");
        FormLabel("Copies", label);
        ImGui.SetNextItemWidth(NumberWidth);
        int most = Math.Clamp(MapEvent.MostId - map.Events.Count, 1, map.Width * map.Height);
        if (ImGui.InputInt("##scatter_copies", ref _scatterCopies, 0, 0) || _scatterCopies > most) _scatterCopies = Math.Clamp(_scatterCopies, 1, most);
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
        bool taken = _templates.Contains(Path.Combine(work.Data.Templates, name + ".event"), StringComparer.OrdinalIgnoreCase);
        if (taken) ColoredText(Yellow, "A template with this name already exists.");
        if ((taken ? DangerButtons("Replace") : DialogButtons(ready: name.Length > 0)) && map.Events.TryGetValue(_templateOf, out var source)) SaveTemplate(map, source, name);
        ImGui.EndPopup();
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
