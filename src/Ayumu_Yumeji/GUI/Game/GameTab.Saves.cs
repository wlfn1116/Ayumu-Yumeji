using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class GameTab
{
    private sealed record SaveRow(int Slot, string Path, string Hero, int Level, string Written, string Place, string Size);

    private static Comparison<SaveRow>? SaveOrder(string column) => column switch
    {
        "Slot" => (a, b) => a.Slot.CompareTo(b.Slot),
        "Name" => (a, b) => Natural.Compare(a.Hero, b.Hero),
        "Level" => (a, b) => a.Level.CompareTo(b.Level),
        "Written" => (a, b) => Natural.Compare(a.Written, b.Written),
        "On map" => (a, b) => Natural.Compare(a.Place, b.Place),
        "Size" => (a, b) => Natural.Compare(a.Size, b.Size),
        _ => null,
    };

    private void CloseSave()
    {
        if (work.Save is not { } save) return;
        work.Log.Log($"Closed {save.File.Name}.");
        work.CloseSave();
        work.Settings.SaveFile = "";
    }

    private void DrawSaves(Game game, float width)
    {
        var now = (work.SaveVersion, work.GameVersion, work.TranslationVersion, game.FilesVersion);
        bool fresh = _savesFor != now;
        _savesFor = now;
        if (fresh) ReadSaves(game);
        DrawSavesTitle(game, width);
        if (_saves.Count == 0) WrappedText(Gray, _savesProblem ?? "The game folder has no Save01.lsd to Save15.lsd.");
        else if (ImGui.BeginTable("##saves", 7, Grid)) DrawSaveRows(fresh);
        EndCard();
    }

    private void ReadSaves(Game game)
    {
        _saves.Clear();
        foreach (var (slot, path) in work.Saves(game, out _savesProblem))
        {
            try
            {
                var save = SaveFile.Load(path, game.Encoding);
                _saves.Add(new SaveRow(slot, path, work.Term(save.HeroName, "actors.name"), save.HeroLevel,
                    save.Written?.ToString("yyyy-MM-dd HH:mm") ?? "", work.Text!.MapName(save.MapId),
                    $"{new FileInfo(path).Length / 1024} KB"));
            }
            catch (Exception ex) when (LcfIO.Failed(ex))
            {
                _saves.Add(new SaveRow(slot, path, "(unreadable)", 0, "", ex.Message, ""));
            }
        }
    }

    private bool IsOpen(SaveRow row) => string.Equals(row.Path, work.Save?.File.Path, OnDisk.PathCase);

    private void DrawSavesTitle(Game game, float width)
    {
        const string another = "Open another save file...", close = "Close save";
        string state = work.Save is { } current ? $"{current.File.Name} is open." : "";
        float gap = ImGui.GetStyle().ItemSpacing.X;
        bool listed = _saves.Exists(IsOpen);
        BeginCardTitle("##game_saves", width, "Saves", ButtonWidth(another) + (state.Length > 0 ? TextWidth(state) + gap + (listed ? 0f : ButtonWidth(close) + gap) : 0f));
        if (state.Length > 0)
        {
            ColoredText(Green, state);
            ImGui.SameLine();
            if (!listed)
            {
                if (ImGui.SmallButton(close)) work.Guard(CloseSave, SaveTab.Name);
                Tip(CloseHelp);
                ImGui.SameLine();
            }
        }
        if (ImGui.SmallButton(another) && NativeDialogs.PickFile(work.SaveFolder(game), "RPG Maker save", "*.lsd", out string other))
            work.Guard(() => work.OpenSave(other), SaveTab.Name);
        EndCardTitle();
    }

    private void DrawSaveRows(bool fresh)
    {
        var button = new Vector2(MathF.Max(ButtonWidth("Open"), ButtonWidth("Close")), 0f);
        float level = 0f, written = 0f, size = HeaderWidth("Size");
        foreach (var row in _saves)
            (level, written, size) = (MathF.Max(level, TextWidth(row.Level.ToString())), MathF.Max(written, TextWidth(row.Written)), MathF.Max(size, TextWidth(row.Size)));
        ControlColumn("##open", button.X);
        TextColumn("Slot", TextWidth("00"));
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, Em(10f));
        TextColumn("Level", level);
        TextColumn("Written", written);
        ImGui.TableSetupColumn("On map", ImGuiTableColumnFlags.WidthFixed, Em(22f));
        ControlColumn("Size", size, stretch: true);
        HeadersRow("saves", _saves, fresh, SaveOrder);
        foreach (var row in _saves)
        {
            ImGui.TableNextRow();
            bool open = IsOpen(row);
            ImGui.TableNextColumn();
            if (open)
            {
                if (ImGui.Button(Id("Close##save", row.Path), button)) work.Guard(CloseSave, SaveTab.Name);
                Tip(CloseHelp);
            }
            else if (ImGui.Button(Id("Open##save", row.Path), button))
            {
                string path = row.Path;
                work.Guard(() => work.OpenSave(path), SaveTab.Name);
            }
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            TextFitted(row.Slot.ToString("00"));
            ImGui.TableNextColumn(); TextFitted(row.Hero);
            ImGui.TableNextColumn(); TextFitted(row.Level.ToString());
            ImGui.TableNextColumn(); TextFitted(row.Written);
            ImGui.TableNextColumn(); TextFitted(row.Place);
            ImGui.TableNextColumn(); TextFitted(row.Size);
        }
        EndGrid();
    }
}
