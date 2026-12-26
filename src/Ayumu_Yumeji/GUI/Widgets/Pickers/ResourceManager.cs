using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ResourceManager
{
    private const string Title = "Resource manager", ColorTitle = "Select color to be transparent";
    private const string MessageId = Title + "###res_message", ReplaceId = Title + "###res_replace", DeleteId = Title + "###res_delete";

    private bool _open;
    private ResourceFolder _folder = Resources.Folders[0];
    private List<Resources.Entry> _entries = [];
    private readonly ListFilter _filter = new();
    private string _picked = "";
    private bool _reveal;
    private readonly RowKeys _keys = new();
    private bool _xyz;
    private string _importFrom = "", _exportTo = "";

    private string _message = "", _replace = "", _delete = "";
    private bool _openMessage, _openReplace, _openDelete, _openColor;
    private Action? _replaceWith;

    private Resources.Prepared? _prepared;
    private string _importName = "", _importFile = "";
    private uint _transparent;
    private Texture? _shown;
    private int _zoom = 1;

    public void Ask() => _open = true;

    private Resources.Entry? Picked => _entries.FirstOrDefault(e => e.File == _picked);

    private void Select(Game game, ResourceFolder folder)
    {
        _folder = folder;
        _picked = "";
        Refresh(game);
    }

    private void Refresh(Game game)
    {
        var rows = _filter.Rows;
        int at = rows.FindIndex(row => _entries[row].File == _picked);
        _entries = Resources.List(game, _folder);
        _filter.Refresh();
        Filter();
        if (Picked == null) _picked = rows.Count > 0 ? _entries[rows[Math.Clamp(at, 0, rows.Count - 1)]].File : "";
    }

    private string Filter() => _filter.Apply(_entries.Count, i => _entries[i].File);

    public void Draw(Game game, Workspace work)
    {
        var all = Resources.FoldersOf(game.Database.Is2003);
        if (_open)
        {
            _open = false;
            _filter.Reset();
            Select(game, all.Contains(_folder) ? _folder : all[0]);
            ImGui.OpenPopup(Title);
        }
        var style = ImGui.GetStyle();
        float frame = ImGui.GetFrameHeight(), gap = style.ItemSpacing.Y, apart = style.ItemSpacing.X;
        float folders = Em(15f), files = Em(20f), side = MathF.Max(Em(15f), GameArt.Screen.X + 2f), under = gap * 2f + frame;
        float lists = ImGui.GetTextLineHeightWithSpacing() * all.Count + style.WindowPadding.Y * 2f - gap + 2f;
        float tools = (frame + gap) * 5f + ImGui.GetTextLineHeightWithSpacing() + gap * 2f + GameArt.Screen.Y + 2f;
        var least = DialogAround(new Vector2(folders + files + side + apart * 2f, MathF.Max(lists, tools) + under));
        if (!BeginResizable(Title, "resource_manager", least, least, work.Settings.DialogSizes)) return;
        var space = ImGui.GetContentRegionAvail();
        float height = space.Y - under;
        side = MathF.Max(side, MathF.Floor((space.X - folders - apart * 2f) * 0.45f));
        files = space.X - folders - side - apart * 2f;
        DrawFolders(game, all, new Vector2(folders, height));
        ImGui.SameLine();
        DrawFiles(game, work, new Vector2(files, height));
        ImGui.SameLine();
        DrawSide(game, work, new Vector2(side, height));

        ImGui.Spacing();
        bool nested = ImGui.IsPopupOpen(MessageId) || ImGui.IsPopupOpen(ReplaceId) || ImGui.IsPopupOpen(DeleteId) || ImGui.IsPopupOpen(ColorTitle);
        if (ImGui.Button("Close", DialogButton) || (EscapePressed() && !nested))
        {
            work.StopSounds();
            ImGui.CloseCurrentPopup();
        }

        Popups(game, work);
        ImGui.EndPopup();
    }

    private void DrawFolders(Game game, IReadOnlyList<ResourceFolder> all, Vector2 size)
    {
        ImGui.BeginChild("##res_folders", size, ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        foreach (var folder in all)
            if (ImGui.Selectable(folder.Label, ReferenceEquals(folder, _folder)) && !ReferenceEquals(folder, _folder)) Select(game, folder);
        ImGui.EndChild();
    }

    private void DrawFiles(Game game, Workspace work, Vector2 size)
    {
        ImGui.BeginGroup();
        ImGui.SetNextItemWidth(size.X);
        FilterBox("##res_filter", "Filter by name", ref _filter.Text);
        bool typed = EnterPressed();
        string filter = Filter();
        var rows = _filter.Rows;
        if (typed && rows.Count > 0 && !rows.Exists(i => _entries[i].File == _picked)) _picked = _entries[rows[0]].File;
        ImGui.BeginChild("##res_files", size with { Y = size.Y - ImGui.GetFrameHeight() - ImGui.GetStyle().ItemSpacing.Y }, ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        if (rows.Count == 0) ColoredText(Gray, filter.Length > 0 ? "Nothing matches." : "No files.");
        _keys.Begin(rows.Count, row => _entries[rows[row]].File, () => rows.FindIndex(i => _entries[i].File == _picked));
        float rowHeight = ImGui.GetTextLineHeightWithSpacing();
        foreach (int row in VisibleRows(rows.Count, rowHeight, _reveal ? rows.FindIndex(i => _entries[i].File == _picked) : -1, _keys.Shown))
        {
            var entry = _entries[rows[row]];
            ImGui.PushID(rows[row]);
            if (ImGui.Selectable("##row", entry.File == _picked) || (ImGui.IsItemFocused() && entry.File != _picked && ImGui.GetIO().NavVisible)) _picked = entry.File;
            if (_reveal && entry.File == _picked) ImGui.SetScrollHereY();
            _keys.Row(row);
            if (!work.ReadOnly && DeleteOnItem() && !entry.Rtp && !game.IsBaseFile(entry.Path)) (_delete, _openDelete) = (entry.File, true);
            ImGui.SameLine(0, 0);
            TextFitted(NameList.Label(entry.File, entry.Rtp));
            ImGui.PopID();
        }
        _keys.Center(0, rowHeight);
        _reveal = false;
        ImGui.EndChild();
        ImGui.EndGroup();
    }

    private void DrawSide(Game game, Workspace work, Vector2 size)
    {
        ImGui.BeginGroup();
        ImGui.BeginDisabled(work.ReadOnly);
        if (ImGui.Button("Import...", new Vector2(size.X, 0f))) Import(game, work);
        ImGui.EndDisabled();
        if (work.ReadOnly) Tip("The game is open read-only.", disabled: true);
        var picked = Picked;
        ImGui.BeginDisabled(picked == null);
        if (ImGui.Button("Export...", new Vector2(size.X, 0f))) Export(picked!);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(picked == null || picked.Rtp || work.ReadOnly || game.IsBaseFile(picked.Path));
        if (Glyphs.Button("Delete", Glyph.Delete, width: size.X) && picked != null) (_delete, _openDelete) = (picked.File, true);
        ImGui.EndDisabled();
        if (picked != null && game.IsBaseFile(picked.Path)) Tip("This file is part of the game folder, which collaboration mode leaves as it is.", disabled: true);

        ImGui.Spacing();
        ImGui.TextUnformatted("Import format");
        ImGui.BeginDisabled(!_folder.IsPicture || work.ReadOnly);
        if (ImGui.RadioButton("PNG (Standard)", !_xyz)) _xyz = false;
        if (ImGui.RadioButton("XYZ (Custom)", _xyz)) _xyz = true;
        ImGui.EndDisabled();

        ImGui.Spacing();
        float room = size.Y - (ImGui.GetCursorPosY() - ImGui.GetCursorStartPos().Y);
        Preview(game, work, picked, size with { Y = MathF.Max(room, ImGui.GetFrameHeight() * 2f + ImGui.GetStyle().ItemSpacing.Y) });
        ImGui.EndGroup();
    }

    private void Preview(Game game, Workspace work, Resources.Entry? entry, Vector2 size)
    {
        if (_folder.IsPicture)
        {
            if (entry != null && work.Previews.File(game, _folder.Name, entry.Path, keyed: Keyed.Contains(_folder.Name)) is { } texture)
                GameArt.PictureBox("##res_picture", texture, size);
        }
        else if (_folder.Kind != ResourceKind.Movie)
        {
            float half = MathF.Floor((size.X - InnerGap) * 0.5f);
            ImGui.BeginDisabled(entry == null);
            if (Glyphs.Button("Play", Glyph.Play, width: half) && entry != null) work.Player(_folder.Name).Play(entry.Path, new Sound(entry.File), work.Loops(_folder.Name));
            ImGui.EndDisabled();
            ImGui.SameLine(0, InnerGap);
            ImGui.BeginDisabled(!work.Player(_folder.Name).Playing);
            if (ImGui.Button("Stop", new Vector2(size.X - InnerGap - half, 0f))) work.Player(_folder.Name).Stop();
            ImGui.EndDisabled();
        }
    }

    private static readonly HashSet<string> Keyed =
        ["Battle", "Battle2", "BattleCharSet", "BattleWeapon", "CharSet", "ChipSet", "FaceSet", "Frame", "Monster", "Picture"];

    private void Popups(Game game, Workspace work)
    {
        OpenAsked(MessageId, ref _openMessage);
        OpenAsked(ReplaceId, ref _openReplace);
        OpenAsked(DeleteId, ref _openDelete);
        OpenAsked(ColorTitle, ref _openColor);

        MessageDialog(MessageId, _message);

        if (BeginDialog(ReplaceId))
        {
            WrappedText(_replace, Em(30f));
            if (DangerButtons("Replace")) _replaceWith?.Invoke();
            ImGui.EndPopup();
        }

        if (BeginDialog(DeleteId))
        {
            WrappedText($"Delete {_delete} from {_folder.Name}?", Em(30f));
            if (DangerButtons("Delete")) DeleteFile(game, work);
            ImGui.EndPopup();
        }

        if (BeginGrowing(ColorTitle, "transparent_colour", out var grown)) DrawColor(game, work, grown);
    }

    private void DeleteFile(Game game, Workspace work)
    {
        if (work.ReadOnly) return;
        var entry = _entries.FirstOrDefault(e => e.File == _delete && !e.Rtp);
        if (entry == null) return;
        try
        {
            work.StopSounds();
            string? kept = Resources.Delete(game, entry.Path, work.Settings.KeepDeleted);
            Refresh(game);
            work.Log.Log($"Deleted {_delete} from {_folder.Name}" + (kept == null ? "." : $"; the file is kept as {kept}."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Tell($"Could not delete {_delete}: {ex.Message}");
        }
    }
}
