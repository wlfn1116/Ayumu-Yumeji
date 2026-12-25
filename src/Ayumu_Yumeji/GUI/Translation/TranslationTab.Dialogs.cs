using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class TranslationTab
{
    private const string NewDialog = "New translation", DetailsDialog = "Translation details";

    private readonly Background<List<PoFile>> _reading = new();
    private (Game Game, TranslationSource Source, Action<List<PoFile>, IReadOnlyCollection<int>> Write)? _asked;
    private string _folder = "", _name = "", _description = "", _code = "", _detailsOf = "";
    private bool _openNew, _openDetails;

    private void AskNew()
    {
        (_folder, _name, _description, _code) = ("", "", "", "");
        (_openNew, _followed) = (true, (-1, -1, -1));
    }

    private void AskDetails()
    {
        if (_language is not { } language || work.TryRead($"the details of {language.Code}", language.ReadMeta) is not { } meta) return;
        (_name, _description, _code, _detailsOf) = (meta.Name, meta.Description, meta.Code, language.Folder);
        _openDetails = true;
    }

    private void DrawDialogs(Game game)
    {
        OpenAsked(NewDialog, ref _openNew);
        OpenAsked(DetailsDialog, ref _openDetails);
        DrawDialog(game, NewDialog, creating: true);
        DrawDialog(game, DetailsDialog, creating: false);
    }

    private void DrawDialog(Game game, string title, bool creating)
    {
        if (!BeginDialog(title)) return;
        if (!creating && _language?.Folder != _detailsOf)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        var style = ImGui.GetStyle();
        float label = LabelWidth("Folder", "Name", "Description", "Language code"), width = Em(22f);
        FormLabel("Folder", label);
        if (creating)
        {
            ImGui.SetNextItemWidth(width);
            if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            InputHint("##tr_folder", "de or pt_br", ref _folder);
        }
        else
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(Path.GetFileName(_detailsOf));
        }
        FormLabel("Name", label);
        ImGui.SetNextItemWidth(width);
        InputHint("##tr_name", "Deutsch", ref _name);
        FormLabel("Description", label);
        ImGui.SetNextItemWidth(width);
        InputHint("##tr_description", "Translated by", ref _description);
        FormLabel("Language code", label);
        ImGui.SetNextItemWidth(width - ImGui.GetFrameHeight() - style.ItemInnerSpacing.X);
        InputHint("##tr_code", "de_DE", ref _code);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        if (ImGui.ArrowButton("##tr_codes", ImGuiDir.Down)) ImGui.OpenPopup("##tr_code_list");
        Tip("EasyRPG Player switches to a font that fits these languages.");
        if (ImGui.BeginPopup("##tr_code_list"))
        {
            foreach (string code in Translation.FontCodes)
                if (ImGui.Selectable(code, code == _code)) _code = code;
            ImGui.EndPopup();
        }
        string folder = _folder.Trim();
        string? problem = creating && folder.Length > 0 ? Translation.FolderProblem(_folders, folder) : null;
        if (problem != null) ColoredText(Yellow, problem);
        if (DialogButtons(creating ? "Create" : "OK", ready: !creating || folder.Length > 0 && problem == null))
        {
            if (creating) Create(game);
            else Details();
        }
        ImGui.EndPopup();
    }

    private LanguageMeta Meta(string fallbackName) =>
        new(_name.Trim().Length > 0 ? _name.Trim() : fallbackName, _description.Trim(), _code.Trim());

    private void Create(Game game)
    {
        if (work.ReadOnly) return;
        string folder = _folder.Trim();
        var meta = Meta(folder);
        StartReading(game, (files, _) => CreateWith(game, folder, meta, files));
    }

    private void Details()
    {
        if (work.ReadOnly || _language is not { } language) return;
        try
        {
            language.SaveMeta(Meta(language.Code));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not save the details of {language.Code}: {ex.Message}");
        }
    }

    private void Update()
    {
        if (work.Game is not { } game || _language is not { } language) return;
        StartReading(game, (files, unread) => UpdateWith(language, files, unread));
    }

    private void StartReading(Game game, Action<List<PoFile>, IReadOnlyCollection<int>> write)
    {
        try
        {
            var source = TranslationSource.Take(game);
            _asked = (game, source, write);
            _reading.Start((cancel, report) => source.Build(cancel, report));
        }
        catch (Exception ex) when (LcfIO.Failed(ex)) { CouldNotRead(ex); }
    }

    private void CouldNotRead(Exception? error) => work.Log.LogError($"Could not read the game's text: {error?.Message}");

    private void TakeReading(Game game)
    {
        if (_asked is not ({ } of, { } source, { } write)) return;
        bool closed = !ReferenceEquals(of, game);
        if (closed || work.ReadOnly)
        {
            _reading.Cancel();
            _asked = null;
            work.Log.LogWarning($"The game was {(closed ? "closed" : "made read-only")} before its text was read, so the translation wasn't written.");
            return;
        }
        if (work.AfterUnsaved != null || !_reading.TryTake(out var files, out var error)) return;
        _asked = null;
        if (files == null)
        {
            CouldNotRead(error);
            return;
        }
        var unread = source.Unread;
        if (unread.Count > 0) work.Log.LogWarning($"Could not read {Words.Listed(unread.Order().Select(id => $"map {id:0000}"))}, so {(unread.Count == 1 ? "its" : "their")} text was left out.");
        work.Guard(() =>
        {
            try { write(files, unread); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                work.Log.LogError($"Could not write the translation: {ex.Message}");
            }
        }, Title);
    }

    private void CreateWith(Game game, string folder, LanguageMeta meta, List<PoFile> files)
    {
        if (Translation.FolderProblem(Translation.Folders(game), folder) is { } problem)
        {
            work.Log.LogError($"Could not create the translation {folder}: {problem}");
            return;
        }
        var made = Translation.Create(game, folder, meta, files);
        work.Log.Log($"Created the translation {folder}: {Words.Counted(files.Count, "file")}, {files.Sum(f => f.Entries.Count)} entries.");
        _folders = Translation.Folders(game);
        Choose(made);
    }

    private void UpdateWith(Translation language, List<PoFile> files, IReadOnlyCollection<int> unread)
    {
        if (_language?.Folder == language.Folder) language = _language;
        TranslationUpdate report;
        try { report = language.Update(files, unread); }
        finally { work.TranslationChanged(); }
        work.Log.Log(report.Files.Count == 0 ? $"{language.Code} is up to date."
            : $"Updated {language.Code}: {Words.Counted(report.Files.Count, "file")} written, {report.Added} new, {report.Changed} changed, {report.Stale} moved to .stale.po files.");
    }
}
