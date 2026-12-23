using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private const float LeastBottomPanel = 96f;
    private const string StopLabel = "Stop sounds", PlayLabel = "Play BGM";

    private static float VolumeWidth => UI.Em(16f);

    private void DrawBottomSplitter(float maxBottom)
    {
        const float thickness = 6f;
        float moved = UI.Splitter("##bottom_splitter", new Vector2(ImGui.GetContentRegionAvail().X, thickness), sideBySide: false, wholeLine: false);
        _bottomPanelHeight = Math.Clamp(_bottomPanelHeight - moved, LeastBottomPanel, maxBottom);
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
        string played = tune.Length > 0 && effect.Length > 0 ? $"{tune}  {effect}" : tune + effect;
        string heard = OnMaps ? _mapMusic.FileName : "";
        float musicW = volume ? MusicWidth(playing ? played : "", heard) : 0f;
        float noteW = _updater.Found is { IsNew: true } ? UI.TextWidth(UpdateNote) : 0f;
        string status = progress is { } at ? $"{at.Label}  {at.Done}/{at.Total}" : _work.IndexBuilding ? "Reading maps..." : "";
        float after = (saved.Length > 0 ? apart + UI.TextWidth(saved) : 0f) + (unsaved > 0 ? apart + UI.TextWidth(_unsavedText) : 0f) +
                      (playing ? apart + UI.ButtonWidth(StopLabel) + (volume ? 0f : style.ItemInnerSpacing.X + SongWidth(played)) : 0f) +
                      (status.Length > 0 ? style.ItemSpacing.X + UI.TextWidth(status) : 0f) + (noteW > 0f ? apart + noteW : 0f) + (volume ? apart + musicW : 0f);

        ImGui.AlignTextToFramePadding();
        DrawOpenGame(apart, after);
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
                Song(played, ImGui.GetColorU32(ImGuiCol.Text));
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
        DrawMusic(playing ? played : "", heard);
    }

    private static void ToRight(float width, float after)
    {
        ImGui.SameLine();
        float x = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - width - after;
        if (x > ImGui.GetCursorPosX()) ImGui.SetCursorPosX(x);
    }

    private void DrawOpenGame(float apart, float after)
    {
        if (_work.Game is not { } game)
        {
            UI.ColoredText(UI.Gray, "No game open");
            return;
        }
        ImGui.TextUnformatted(game.Title);
        if (game.ReadOnly)
        {
            ImGui.SameLine();
            UI.ColoredText(UI.Gray, "(read-only)");
        }
        ImGui.SameLine(0, apart);
        if (OnMaps && _maps.Status is { } open)
        {
            ImGui.TextUnformatted(open.Title);
            ImGui.SameLine();
            UI.TextFitted(UI.Gray, open.Facts, after);
        }
        else UI.TextFitted(UI.Gray, game.Delta is { } delta ? $"{game.Folder} + {delta}" : game.Folder, after);
    }

    private void DrawUnsavedCount(float apart)
    {
        ImGui.SameLine(0, apart);
        UI.ColoredText(UI.Yellow, _unsavedText);
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) return;
        FillUnsaved(static _ => true);
        ImGui.BeginTooltip();
        UI.NameLines(_unsavedFiles);
        ImGui.EndTooltip();
    }

    private float MusicWidth(string played, string heard)
    {
        float width = VolumeWidth + (played.Length > 0 ? SongWidth(played) : 0f);
        if (!OnMaps) return width;
        var style = ImGui.GetStyle();
        return width + ((heard.Length > 0 ? SongWidth(heard) : 0f) + ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + ImGui.CalcTextSize(PlayLabel).X + style.ItemSpacing.X);
    }

    private void DrawMusic(string played, string heard)
    {
        if (played.Length > 0)
        {
            Song(played, ImGui.GetColorU32(ImGuiCol.Text));
            ImGui.SameLine();
        }
        if (OnMaps)
        {
            if (heard.Length > 0)
            {
                Song(heard, _mapMusic.Heard ? ImGui.GetColorU32(ImGuiCol.Text) : ImGui.GetColorU32(UI.Gray));
                ImGui.SameLine();
            }
            ImGui.Checkbox(PlayLabel, ref _settings.PlayMapMusic);
            ImGui.SameLine();
        }
        ImGui.SetNextItemWidth(VolumeWidth);
        UI.SliderInt("##map_bgm_volume", ref _settings.Volume, 0, 100, "Volume %d%%");
    }

    private void StopSounds()
    {
        var style = ImGui.GetStyle();
        if (!UI.AnyPopup)
        {
            if (ImGui.Button(StopLabel)) _work.StopSounds();
            return;
        }
        Vector2 size = new(UI.ButtonWidth(StopLabel), ImGui.GetFrameHeight()), min = ImGui.GetCursorScreenPos(), mouse = ImGui.GetIO().MousePos;
        ImGui.Dummy(size);
        bool over = UI.Inside(mouse, min, min + size);
        var front = ImGui.GetForegroundDrawList();
        front.AddRectFilled(min, min + size, ImGui.GetColorU32(over ? ImGuiCol.ButtonHovered : ImGuiCol.Button), style.FrameRounding);
        front.AddText(min + style.FramePadding, ImGui.GetColorU32(ImGuiCol.Text), StopLabel);
        if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) _work.StopSounds();
    }

    private static void Song(string text, uint color)
    {
        Glyphs.Mark(Glyph.Note, color);
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextUnformatted(text);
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
