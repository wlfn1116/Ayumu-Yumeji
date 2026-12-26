using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class BgmTest
{
    private const string Title = "BGM test";

    private bool _open;
    private List<string> _names = [];
    private NameList _music = [];
    private readonly ListFilter _filter = new();
    private string _picked = Words.Silence;
    private int _fadeIn, _volume = 100, _tempo = 100, _balance = 50;
    private readonly RowKeys _keys = new();

    public void Ask() => _open = true;

    public void Draw(Game game, Workspace work)
    {
        if (_open)
        {
            _open = false;
            _music = game.FileNames("Music", fresh: true);
            _names = [Words.Silence, .. _music];
            _filter.Reset();
            if (!_names.Contains(_picked, StringComparer.OrdinalIgnoreCase)) _picked = Words.Silence;
            ImGui.OpenPopup(Title);
        }
        var style = ImGui.GetStyle();
        float line = ImGui.GetTextLineHeight(), frame = ImGui.GetFrameHeight(), gap = style.ItemSpacing.Y;
        float listWidth = Em(20f), side = Em(15f), under = gap * 2f + frame;
        float sideHeight = 4f * (line * 2f + frame + gap * 3f) + frame;
        var least = DialogAround(new Vector2(listWidth + style.ItemSpacing.X + side, sideHeight + under));
        if (!BeginResizable(Title, "bgm_test", least, least, work.Settings.DialogSizes)) return;
        var space = ImGui.GetContentRegionAvail();
        side = MathF.Max(side, MathF.Floor((space.X - style.ItemSpacing.X) * 0.4f));
        listWidth = space.X - side - style.ItemSpacing.X;
        bool play = DrawMusic(new Vector2(listWidth, space.Y - under));
        ImGui.SameLine();
        play |= DrawPlayer(work, side);
        var sound = new Sound(_picked, _volume, _tempo, _balance, _fadeIn * 1000);
        if (play) work.PlaySound("Music", sound);
        else if (work.Sounds.Playing) work.Sounds.Shown(sound, ImGui.GetID(Title));

        ImGui.Spacing();
        if (ImGui.Button("Close", DialogButton) || EscapePressed()) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private bool DrawMusic(Vector2 size)
    {
        bool play = false;
        ImGui.BeginGroup();
        ImGui.SetNextItemWidth(size.X);
        FilterBox("##bgm_filter", "Filter by name", ref _filter.Text);
        bool typed = EnterPressed();
        _filter.Apply(_names.Count, i => _names[i]);
        var rows = _filter.Rows;
        if (typed && rows.Count > 0)
        {
            if (!rows.Exists(i => string.Equals(_names[i], _picked, StringComparison.OrdinalIgnoreCase))) _picked = _names[rows[0]];
            play = true;
        }
        ImGui.BeginChild("##bgm_list", size with { Y = size.Y - ImGui.GetFrameHeight() - ImGui.GetStyle().ItemSpacing.Y }, ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        if (rows.Count == 0) ColoredText(Gray, "Nothing matches.");
        int jump = _keys.Begin(rows.Count, row => _names[rows[row]], () => rows.FindIndex(i => string.Equals(_names[i], _picked, StringComparison.OrdinalIgnoreCase)));
        if (jump >= 0) _picked = _names[rows[jump]];
        float rowHeight = ImGui.GetTextLineHeightWithSpacing();
        foreach (int row in VisibleRows(rows.Count, rowHeight, _keys.Shown))
        {
            string name = _names[rows[row]];
            ImGui.PushID(rows[row]);
            if (ImGui.Selectable("##row", string.Equals(name, _picked, StringComparison.OrdinalIgnoreCase), ImGuiSelectableFlags.AllowDoubleClick))
            {
                _picked = name;
                play |= ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
            }
            _keys.Row(row);
            if (EnterOnItem()) play = true;
            ImGui.SameLine(0, 0);
            TextFitted(_music.Label(name));
            ImGui.PopID();
        }
        _keys.Center(0, rowHeight);
        ImGui.EndChild();
        ImGui.EndGroup();
        return play;
    }

    private bool DrawPlayer(Workspace work, float width)
    {
        ImGui.BeginGroup();
        Slider("Fadein time", "##bgm_fadein", ref _fadeIn, 0, 10, 5, "%d sec", "None", "5 sec", "10 sec", width);
        Slider("Volume", "##bgm_volume", ref _volume, 0, 100, 50, "%d%%", "0%", "50%", "100%", width);
        Slider("Tempo", "##bgm_tempo", ref _tempo, PlayerLimits.LeastTempo, PlayerLimits.MostTempo, 100, "%d%%", $"{PlayerLimits.LeastTempo}%", "100%", $"{PlayerLimits.MostTempo}%", width);
        Slider("Balance", "##bgm_balance", ref _balance, 0, 100, 50, "%d", "Left", "Center", "Right", width);
        float room = width - OptionRow.ControlWidth("Loop", null) - InnerGap * 2f, half = MathF.Floor(room * 0.5f);
        bool play = Glyphs.Button("Play", Glyph.Play, width: half);
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(!work.Sounds.Playing);
        if (ImGui.Button("Stop", new Vector2(room - half, 0f))) work.Sounds.Stop();
        ImGui.EndDisabled();
        ImGui.SameLine(0, InnerGap);
        if (ImGui.Checkbox("Loop", ref work.Settings.LoopMusic)) work.Sounds.SetLoop(work.Settings.LoopMusic);
        Tip("Keeps playing music over and over until you press Stop.");
        ImGui.EndGroup();
        return play;
    }

    private const float GrabPadding = 2f;

    private static void Slider(string name, string id, ref int value, int least, int most, int mark, string format, string low, string middle, string high, float width)
    {
        ImGui.TextUnformatted(name);
        ImGui.SetNextItemWidth(width);
        if (SliderInt(id, ref value, least, most, format)) value = Math.Clamp(value, least, most);
        float left = ImGui.GetCursorPosX(), track = width - GrabPadding * 2f, grab = MathF.Max(track / (most - least + 1), ImGui.GetStyle().GrabMinSize);
        ColoredText(Gray, low);
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(left + MathF.Floor(GrabPadding + grab * 0.5f + (track - grab) * (mark - least) / (most - least) - TextWidth(middle) * 0.5f));
        ColoredText(Gray, middle);
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(left + width - TextWidth(high));
        ColoredText(Gray, high);
    }
}
