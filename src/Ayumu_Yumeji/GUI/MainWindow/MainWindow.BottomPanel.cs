using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private const float LeastName = 4f, LeastNotice = 20f, LeastVolume = 8f, BottomSplitter = 6f;
    private const string StopLabel = "Stop sounds", PlayLabel = "Play BGM", ReadOnlyMark = "(read-only)", NoGame = "No game open";

    private static float VolumeWidth => UI.Em(16f);

    private void DrawBottomSplitter(PaneSize log)
    {
        float moved = UI.Splitter("##bottom_splitter", new Vector2(ImGui.GetContentRegionAvail().X, BottomSplitter), sideBySide: false, wholeLine: false);
        if (moved != 0f) _bottomPanelHeight = log.Moved(-moved);
    }

    private void DrawBottomPanel(bool showLog, WorkProgress? progress)
    {
        DrawStatusLine(progress);
        if (progress is { } shown) ImGui.ProgressBar(shown.Part, new Vector2(-1f, 0f));
        if (!showLog)
        {
            _logWasHidden = true;
            return;
        }
        DrawLogPanel();
    }

    private void DrawStatusLine(WorkProgress? progress)
    {
        var style = ImGui.GetStyle();
        float apart = style.ItemSpacing.X * 2f;
        var save = _work.Save;
        string saved = save == null ? "" : save.File.Name + (save.Dirty ? " (unsaved changes)" : "");
        int unsaved = _work.UnsavedMaps();
        if (unsaved > 0 && unsaved != _unsavedShown) (_unsavedShown, _unsavedText) = (unsaved, unsaved == 1 ? "1 file not saved" : $"{unsaved} files not saved");
        bool volume = OnMaps || OnYume2kki, playing = _work.AnySoundPlaying;
        string tune = Line(_work.Sounds, ref _musicShown), effect = Line(_work.Effects, ref _effectShown);
        float noteW = _updater.Found is { IsNew: true } ? UI.TextWidth(UpdateNote) : 0f, volumeW = VolumeWidth;
        string status = progress is { } at ? $"{at.Label}  {at.Done}/{at.Total}" : _work.IndexBuilding ? "Reading maps..." : "";
        var whole = new RowNames(_work.Game?.Title ?? NoGame, OnMaps ? _maps.Status?.Title ?? "" : "",
            tune.Length > 0 && effect.Length > 0 ? $"{tune}  {effect}" : tune + effect, OnMaps ? _mapMusic.FileName : "");
        float lead = whole.LeadWidth(_work.ReadOnly, apart);
        float over = lead + (Noticed ? apart + UI.Em(LeastNotice) : 0f) + After(whole) - ImGui.GetContentRegionAvail().X;
        if (volume && over > 0f)
        {
            float less = MathF.Min(over, volumeW - UI.Em(LeastVolume));
            (volumeW, over) = (volumeW - less, over - less);
        }
        bool noticeOnly = Noticed && over > 0f;
        if (noticeOnly) (whole, over) = (whole with { Game = "", Map = "" }, over - lead - apart);
        var names = over > 0f ? whole.Within(over) : whole;
        float after = After(names), musicW = volume ? MusicWidth(names, volumeW) : 0f;

        ImGui.AlignTextToFramePadding();
        if (noticeOnly) DrawNotice(after);
        else DrawOpenGame(names, apart, after);
        if (save != null)
        {
            ImGui.SameLine(0, apart);
            UI.ColoredText(save.Dirty ? UI.Yellow : UI.Gray, saved);
        }
        if (unsaved > 0) DrawUnsavedCount(apart);
        if (playing)
        {
            ImGui.SameLine(0, apart);
            StopSounds();
            if (!volume)
            {
                ImGui.SameLine(0, style.ItemInnerSpacing.X);
                Song(names.Played, whole.Played, ImGui.GetColorU32(ImGuiCol.Text));
            }
        }

        float beforeMusic = volume ? musicW + apart : 0f;
        if (status.Length > 0)
        {
            ToRight(ImGui.CalcTextSize(status).X, noteW > 0f ? noteW + apart + beforeMusic : beforeMusic);
            if (progress != null) ImGui.TextUnformatted(status);
            else UI.ColoredText(UI.Gray, status);
        }
        if (noteW > 0f)
        {
            ToRight(noteW, beforeMusic);
            DrawUpdateNote();
        }
        if (!volume) return;
        ToRight(musicW, 0f);
        DrawMusic(names, whole, volumeW);

        float After(in RowNames shown) =>
            (saved.Length > 0 ? apart + UI.TextWidth(saved) : 0f) + (unsaved > 0 ? apart + UI.TextWidth(_unsavedText) : 0f) +
            (playing ? apart + UI.ButtonWidth(StopLabel) + (volume ? 0f : style.ItemInnerSpacing.X + SongWidth(shown.Played)) : 0f) +
            (status.Length > 0 ? style.ItemSpacing.X + UI.TextWidth(status) : 0f) + (noteW > 0f ? apart + noteW : 0f) +
            (volume ? apart + MusicWidth(shown, volumeW) : 0f);
    }

    private static void ToRight(float width, float after)
    {
        ImGui.SameLine();
        float x = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - width - after;
        if (x > ImGui.GetCursorPosX()) ImGui.SetCursorPosX(x);
    }

    private readonly record struct RowNames(string Game, string Map, string Played, string Heard)
    {
        public float LeadWidth(bool readOnly, float apart) => ImGui.CalcTextSize(Game).X +
            (readOnly ? ImGui.GetStyle().ItemSpacing.X + UI.TextWidth(ReadOnlyMark) : 0f) + (Map.Length > 0 ? apart + ImGui.CalcTextSize(Map).X : 0f);

        public RowNames Within(float over)
        {
            ReadOnlySpan<string> names = [Game, Map, Played, Heard];
            Span<float> widths = stackalloc float[names.Length];
            float room = -over;
            for (int i = 0; i < names.Length; i++) room += widths[i] = ImGui.CalcTextSize(names[i]).X;
            float most = LongestFitting(room, widths);
            return new RowNames(UI.Fit(Game, most), UI.Fit(Map, most), UI.Fit(Played, most), UI.Fit(Heard, most));
        }

        private static float LongestFitting(float room, Span<float> widths)
        {
            widths.Sort();
            for (int i = 0; i < widths.Length; i++)
            {
                float each = room / (widths.Length - i);
                if (widths[i] > each) return each;
                room -= widths[i];
            }
            return float.MaxValue;
        }
    }

    private void DrawOpenGame(in RowNames names, float apart, float after)
    {
        if (_work.Game is not { } game)
        {
            UI.ColoredText(UI.Gray, names.Game);
            if (!Noticed) return;
            ImGui.SameLine(0, apart);
            DrawNotice(after);
            return;
        }
        UI.TextCut(names.Game, game.Title);
        if (game.ReadOnly)
        {
            ImGui.SameLine();
            UI.ColoredText(UI.Gray, ReadOnlyMark);
        }
        ImGui.SameLine(0, apart);
        string facts = game.Delta is { } delta ? $"{game.Folder} + {delta}" : game.Folder;
        if (OnMaps && _maps.Status is { } open)
        {
            UI.TextCut(names.Map, open.Title);
            ImGui.SameLine(0, Noticed ? apart : -1f);
            facts = open.Facts;
        }
        if (Noticed) DrawNotice(after);
        else if (ImGui.GetContentRegionAvail().X - after >= UI.Em(LeastName)) UI.TextFitted(UI.Gray, facts, after);
    }

    private void DrawUnsavedCount(float apart)
    {
        ImGui.SameLine(0, apart);
        UI.ColoredText(UI.Yellow, _unsavedText);
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) return;
        FillUnsaved(static _ => true);
        ImGui.BeginTooltip();
        UI.NameLines(_unsavedFiles);
        UI.ProblemLines(_whyUnsaved);
        ImGui.EndTooltip();
    }

    private float MusicWidth(in RowNames names, float volume)
    {
        float width = volume + (names.Played.Length > 0 ? SongWidth(names.Played) : 0f);
        if (!OnMaps) return width;
        var style = ImGui.GetStyle();
        return width + ((names.Heard.Length > 0 ? SongWidth(names.Heard) : 0f) + ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + ImGui.CalcTextSize(PlayLabel).X + style.ItemSpacing.X);
    }

    private void DrawMusic(in RowNames names, in RowNames whole, float volume)
    {
        if (names.Played.Length > 0)
        {
            Song(names.Played, whole.Played, ImGui.GetColorU32(ImGuiCol.Text));
            ImGui.SameLine();
        }
        if (OnMaps)
        {
            if (names.Heard.Length > 0)
            {
                Song(names.Heard, whole.Heard, _mapMusic.Heard ? ImGui.GetColorU32(ImGuiCol.Text) : ImGui.GetColorU32(UI.Gray));
                ImGui.SameLine();
            }
            ImGui.Checkbox(PlayLabel, ref _settings.PlayMapMusic);
            ImGui.SameLine();
        }
        ImGui.SetNextItemWidth(volume);
        UI.SliderInt("##map_bgm_volume", ref _settings.Volume, 0, 100, "Volume %d%%");
    }

    private void StopSounds()
    {
        var style = ImGui.GetStyle();
        Vector2 size = new(UI.ButtonWidth(StopLabel), ImGui.GetFrameHeight()), min = ImGui.GetCursorScreenPos(), mouse = ImGui.GetIO().MousePos;
        if (!UI.AnyPopup || UI.UnderPopup(min, min + size))
        {
            if (ImGui.Button(StopLabel)) _work.StopSounds();
            return;
        }
        ImGui.Dummy(size);
        bool over = UI.Inside(mouse, min, min + size);
        var front = ImGui.GetForegroundDrawList();
        front.AddRectFilled(min, min + size, ImGui.GetColorU32(over ? ImGuiCol.ButtonHovered : ImGuiCol.Button), style.FrameRounding);
        front.AddText(min + style.FramePadding, ImGui.GetColorU32(ImGuiCol.Text), StopLabel);
        if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) _work.StopSounds();
    }

    private static void Song(string shown, string whole, uint color)
    {
        Glyphs.Mark(Glyph.Note, color);
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        UI.TextCut(shown, whole);
        ImGui.PopStyleColor();
    }

    private static float SongWidth(string text) => Glyphs.MarkWidth + ImGui.CalcTextSize(text).X + ImGui.GetStyle().ItemSpacing.X;

    private static string Line(SoundPlayer player, ref (string Path, string Name) shown)
    {
        if (!player.Playing) return "";
        if (player.Path != shown.Path) shown = (player.Path, Path.GetFileName(player.Path));
        return Timed(shown.Name, player.Time);
    }

    private static string Timed(string name, (TimeSpan At, TimeSpan Length) time) =>
        time.Length > TimeSpan.Zero ? $"{name} {Clock(time.At < time.Length ? time.At : time.Length)}/{Clock(time.Length)}" : name;

    private static string Clock(TimeSpan time) =>
        time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";
}
