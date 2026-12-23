using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class ChaserDialog(Workspace workspace, Map map, MapEvent ev, EventPage page) : EventDialog(workspace, "Make the event a chaser")
{
    private static readonly string[] Notices = ["Always", "When the player is near", "When it's on the screen"];
    private static readonly string[] Catches = ["Teleport the player", "Wake the player up", "Erase this event", "Nothing"];

    private readonly Chaser _chaser = new(map, ev, page) { To = (map.Id, ev.X, ev.Y), Wakes = DreamEvents.WakingUp(workspace.Game!.Database) };
    private readonly NeedField _stops = new(workspace);
    private readonly MapEvent[] _events = [.. map.Events.Values];

    private static float Kind => MathF.Max(ComboWidth(Notices), ComboWidth(Catches));

    public override string Making => $"the chaser on map {map.Id:0000}";

    public override List<EventChange> Make(NewRecords records)
    {
        _chaser.Stops = _stops.Of(records);
        return _chaser.Make(records);
    }

    protected override string? Fields(Game game)
    {
        _label = LabelWidth("Page", "Chases", "Starts after using", "Stops while", "Speed", "Sound on noticing", "Sound", "Can't move for", "Common event", "At the end");
        var before = _chaser.Page;
        PageRow(ev, ref _chaser.Page);
        if (_chaser.Page != before) _chaser.Speed = _chaser.Page.MoveSpeed;
        DrawNoticing();
        ImGui.SeparatorText("When it catches the player");
        DrawCatching(game);
        _chaser.Stops = _stops.Shape;
        return _stops.Ready ? _chaser.Problem : "Pick what stops it.";
    }

    private void DrawNoticing()
    {
        Row("Chases", Kind);
        int notices = (int)_chaser.Notices;
        if (Dropdown("##notices", ref notices, Notices)) _chaser.Notices = (ChaserNotices)notices;
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(_chaser.Notices != ChaserNotices.Near);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        if (ImGui.InputInt("##distance", ref _chaser.Distance, 0, 0)) _chaser.Distance = Math.Max(1, _chaser.Distance);
        Unit("squares or closer");
        ImGui.EndDisabled();
        FormLabel("", _label);
        ImGui.Checkbox("Only when it's facing the player", ref _chaser.Facing);
        FormLabel("", _label);
        ImGui.BeginDisabled(_chaser.Notices == ChaserNotices.Always && !_chaser.Facing);
        ImGui.Checkbox("Never gives up once it has noticed the player", ref _chaser.Keeps);
        ImGui.EndDisabled();
        Row("Starts after using");
        string Label(int row) => row == 0 ? "(nothing)" : MapsTab.EventLabel(_events[row - 1].Id, _events[row - 1].Name);
        int after = _chaser.After == null ? 0 : Array.IndexOf(_events, _chaser.After) + 1;
        if (NamePicker.Pick("##after", Label(after), _events.Length + 1, Label, after) is >= 0 and var picked) _chaser.After = picked == 0 ? null : _events[picked - 1];
        Tip("It doesn't chase the player until they use this event.");
        FormLabel("Stops while", _label);
        _stops.Draw("##stops", Field);
        Row("Speed", Kind);
        Dropdown("##speed", ref _chaser.Speed, EventPage.SpeedNames, first: 1);
        SoundRow("Sound on noticing", "noticing", ref _chaser.Noticing);
    }

    private void DrawCatching(Game game)
    {
        SoundRow("Sound", "catching", ref _chaser.Catching);
        Row("Can't move for", ShortNumberWidth);
        if (ImGui.InputInt("##holds", ref _chaser.Holds, 0, 0)) _chaser.Holds = Math.Max(0, _chaser.Holds);
        Unit("x0.1 sec");
        FormLabel("", _label);
        ImGui.Checkbox("Run the page's own commands", ref _chaser.OwnCommands);
        CommonEventRow("Common event", "##runs", ref _chaser.Runs);
        Row("At the end", Kind);
        int how = (int)_chaser.Catch;
        if (Dropdown("##catch", ref how, Catches)) _chaser.Catch = (ChaserCatch)how;
        ImGui.SameLine(0, InnerGap);
        Destination(game, _chaser.Catch == ChaserCatch.WakeUp, _chaser.Catch == ChaserCatch.Transfer, ref _chaser.Wakes, ref _chaser.To, Field - Kind - InnerGap);
    }
}
