using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class SearchTab(Workspace work) : ITab
{
    public string Title => "Search";

    private const string Failed = "Could not search the maps: ";

    private string _query = "", _problem = "", _leftOut = "";
    private (string Query, bool Messages, bool Comments, bool Names, bool Events, int Most, int Game, int Translation) _searched = ("\0", false, false, false, false, 0, -1, -1);
    private (string, bool, bool, bool, bool) _listed;
    private List<(TextEntry Entry, string Text)> _results = [];
    private List<(TextEntry Entry, string Text)>? _orderOf;
    private readonly List<int> _order = [];
    private int _found;
    private readonly Background<Found> _searching = new();
    private bool _focus = true;
    private int _drawn = -2;

    private sealed record Found(List<(TextEntry Entry, string Text)> Results, int Count);

    public void ForgetGame() => Forget();

    private void Forget()
    {
        _searching.Cancel();
        (_results, _found, _problem) = ([], 0, "");
    }

    public void Draw()
    {
        int frame = ImGui.GetFrameCount();
        if (frame != _drawn + 1) _focus = true;
        _drawn = frame;
        var game = work.Game;
        if (game == null)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        if (work.Asks.Take(out SearchAsk asked)) _query = asked.Text;
        var index = work.Index;
        DrawSearched();
        if (index == null)
        {
            ColoredText(Gray, work.MapsUnread);
            return;
        }
        var settings = work.Settings;
        var wanted = (_query.Trim(), settings.SearchMessages, settings.SearchComments, settings.SearchNames, settings.SearchEvents, settings.SearchResults,
                      work.GameVersion, work.TranslationVersion);
        if (wanted != _searched)
        {
            _searched = wanted;
            _leftOut = work.LeftOut("searched", index.Failed, game.Database.Damaged(DbSections.Troops) ? [DbSections.Troops] : []);
            Start(game, index, wanted.Item1);
        }
        if (_searching.TryTake(out var found, out var error))
        {
            (_results, _found, _problem) = found != null ? (found.Results, found.Count, "") : ([], 0, Failed + error?.Message);
            if (found != null) work.Solved(Failed);
            else work.Log.LogError(_problem);
        }

        string query = _searched.Query;
        ColoredText(Gray, query.Length == 0 ? $"{Words.Counted(index.CommandTexts, "command")} {(index.CommandTexts == 1 ? "carries" : "carry")} text."
            : _searching.Running ? "Searching..."
            : _problem.Length > 0 ? _problem
            : _found > _results.Count ? $"{_found} found; {_found - _results.Count} left out. Double-click or press Enter to open one."
            : $"{_found} found. Double-click or press Enter to open one.");
        if (_leftOut.Length > 0) WrappedText(Yellow, _leftOut);
        if (ImGui.BeginTable("##search_results", 3, Grid | ImGuiTableFlags.ScrollY)) DrawResults(_results);
    }

    private void DrawSearched()
    {
        InlineLabel("Find");
        const string namesHelp = "Names used in other commands: pictures, sounds, character sets, and names given to actors.";
        float options = OptionRow.ControlWidth("Messages", null) + OptionRow.ControlWidth("Comments", null) +
                        OptionRow.ControlWidth("Names", namesHelp) + OptionRow.ControlWidth("Event names", null) + OptionGap * 4f;
        float room = ImGui.GetContentRegionAvail().X;
        bool oneLine = room - options >= ImGui.GetFontSize() * 16f;
        ImGui.SetNextItemWidth(oneLine ? room - options : Fill);
        if (_focus)
        {
            ImGui.SetKeyboardFocusHere();
            _focus = false;
        }
        InputHint("##query", FittingHint("Text to look for in every map and common event", "Text to look for"), ref _query);
        if (oneLine) ImGui.SameLine(0, OptionGap);
        var row = new OptionRow();
        row.Checkbox("Messages", ref work.Settings.SearchMessages);
        row.Checkbox("Comments", ref work.Settings.SearchComments);
        row.Checkbox("Names", ref work.Settings.SearchNames, namesHelp);
        row.Checkbox("Event names", ref work.Settings.SearchEvents);
    }

    private void DrawResults(List<(TextEntry Entry, string Line)> results)
    {
        bool fresh = !ReferenceEquals(_orderOf, results);
        if (fresh)
        {
            _orderOf = results;
            _order.Clear();
            for (int i = 0; i < results.Count; i++) _order.Add(i);
        }
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthFixed, Em(24f));
        ImGui.TableSetupColumn("Kind", ImGuiTableColumnFlags.WidthFixed, Em(5f));
        ImGui.TableSetupColumn("Text", ImGuiTableColumnFlags.WidthStretch);
        HeadersRow("search", _order, fresh, column => ResultOrder(column, results));
        StartAtTop(ref _listed, (_searched.Query, _searched.Messages, _searched.Comments, _searched.Names, _searched.Events));
        foreach (int i in VisibleRows(results.Count, GridTextRow))
        {
            int at = _order[i];
            var (entry, line) = results[at];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.PushID(at);
            RowSelectable("##result");
            if (ItemOpened()) work.Open(entry.At);
            ImGui.SameLine(0, 0);
            TextFitted(Where(entry));
            ImGui.PopID();
            ImGui.TableNextColumn();
            var kind = entry.Code == GameIndex.EventName ? CommandKind.Other : CommandText.Kind(entry.Code);
            TextFitted(CommandListView.Color(kind), KindName(entry.Code));
            ImGui.TableNextColumn();
            TextFitted(line);
        }
        EndGrid();
    }

    private string Where(TextEntry entry) => entry.Code == GameIndex.EventName && !entry.At.InCommonEvent
        ? $"{work.Text!.MapName(entry.At.Map)}  EV{entry.At.Event:0000}"
        : work.Place(entry.At);

    private Comparison<int>? ResultOrder(string column, List<(TextEntry Entry, string Text)> results) => column switch
    {
        "Where" => ByText(results.Count, i => Where(results[i].Entry)),
        "Kind" => ByText(results.Count, i => KindName(results[i].Entry.Code)),
        "Text" => (a, b) => Natural.Compare(results[a].Text, results[b].Text),
        _ => null,
    };

    private static string KindName(int code) => code switch
    {
        GameIndex.EventName => "Event",
        Cmd.ShowMessage or Cmd.MessageLine => "Message",
        Cmd.ShowChoice or Cmd.ChoiceCase => "Choice",
        Cmd.Comment or Cmd.CommentLine => "Comment",
        _ => "Name",
    };

    private void Start(Game game, GameIndex index, string query)
    {
        if (query.Length == 0)
        {
            Forget();
            return;
        }
        var settings = work.Settings;
        bool messages = settings.SearchMessages, comments = settings.SearchComments, names = settings.SearchNames, events = settings.SearchEvents;
        int most = settings.SearchResults;
        var text = work.Translation != null ? work.Text : null;
        var snapshot = text != null ? GameSnapshot.Take(game) : null;
        _searching.Start((cancel, _) =>
        {
            var results = new List<(TextEntry, string)>();
            int found = 0;
            var search = new TextSearch(query, game.Encoding);
            bool Wanted(int code, ReadOnlySpan<byte> line) => search.In(line) && code switch
            {
                GameIndex.EventName => events,
                Cmd.ShowMessage or Cmd.MessageLine or Cmd.ShowChoice or Cmd.ChoiceCase => messages,
                Cmd.Comment or Cmd.CommentLine => comments,
                _ => names,
            };
            foreach (var (entry, part) in index.FindTexts(Wanted))
            {
                cancel.ThrowIfCancellationRequested();
                found++;
                if (results.Count < most) results.Add((entry, game.Encoding.GetString(part.Of(entry))));
            }
            if (text != null && snapshot != null) Translate(results, snapshot, text, cancel);
            return new Found(results, found);
        });
    }

    private static void Translate(List<(TextEntry Entry, string Text)> results, GameSnapshot game, CommandText text, CancellationToken cancel)
    {
        Map? map = null;
        (int Map, int Event, int Page) of = (-1, 0, 0);
        EventCommand[]? commands = null;
        string?[] shown = [];
        for (int i = 0; i < results.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var (entry, original) = results[i];
            var at = entry.At;
            if (!CommandText.Translatable(entry.Code)) continue;
            if (of != (at.Map, at.Event, at.Page))
            {
                if (at.Map != of.Map) map = at.Map <= 0 ? null : Load(game, at.Map);
                of = (at.Map, at.Event, at.Page);
                commands = at.InCommonEvent ? game.Database.CommonEvents.GetValueOrDefault(at.Event)?.Commands
                    : at.InBattle ? game.Database.TroopCommands(at.Event, at.Page)
                    : map?.Events.GetValueOrDefault(at.Event)?.Page(at.Page)?.Commands;
                shown = commands == null ? [] : text.Translated(commands, at.Map, at.InBattle);
            }
            if (commands != null && at.Line >= 0 && at.Line < commands.Length && commands[at.Line].Text(game.Encoding) == original && shown[at.Line] is { } line)
                results[i] = (entry, line);
        }
    }

    private static Map? Load(GameSnapshot game, int id) => LcfIO.Readable(() => game.LoadMap(id));
}
