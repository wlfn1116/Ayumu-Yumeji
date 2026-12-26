using System.Numerics;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private const int MostListed = 4;

    private readonly SceneLoader[] _toPreviews = [new(), new(), new(), new()];
    private readonly SceneLoader _fromPreview = new();
    private readonly PlacesTip _tip = new();

    private void HoverTip(Map map, (int X, int Y) square, (Vector2 Min, Vector2 Max)? beside = null)
    {
        var here = EventsAt(map, square).ToList();
        var arriving = (work.Settings.ShowLinks || work.Settings.ShowOriginPreviews) && _arrivals.TryGetValue(Own(map, square), out var list) ? list : [];
        if (here.Count == 0 && arriving.Length == 0) return;
        _tip.Clear();
        foreach (var ev in here.Take(MostListed))
        {
            var page = _shown.FirstOrDefault(s => s.Event == ev).Page;
            _tip.Head(EventLabel(ev), page == null ? "No page shows" : $"Page {page.Number} of {ev.Pages.Count}: {page.TriggerName}, {page.LayerName}");
        }
        if (here.Count > MostListed) _tip.Head("", $"and {here.Count - MostListed} more");
        ListWays(here);
        ListSources(arriving);
        _tip.Show(beside);
    }

    private void ListWays(List<MapEvent> here)
    {
        var ways = here.Take(MostListed).SelectMany(ev => Judged(ev), (ev, way) => (Event: ev, way.To, way.Way)).OrderBy(way => MapLeads.Rank(way.Way.Open)).ToList();
        int likely = Math.Max(1, ways.Count(way => way.Way.Open != false));
        foreach (var (i, (ev, to, way)) in ways.Take(MostListed).Index())
        {
            var lead = way.Lead;
            string name = $"to {work.Text!.MapName(lead.ToMap)}";
            _tip.To.Add(Listed(here.Count > 1 ? $"EV{ev.Id:0000} {name}" : name, lead.Known ? (lead.ToX, lead.ToY) : null, to.Count, way,
                               work.Settings.ShowDestinationPreviews && i < likely ? Preview(_toPreviews[i], to.Map, to.Lead.ToX, to.Lead.ToY) : null));
        }
        _tip.To.More = Math.Max(0, ways.Count - MostListed);
    }

    private void ListSources(Lead[] arriving)
    {
        var sources = Sources(arriving);
        foreach (var (way, count) in sources.Take(MostListed))
        {
            var from = way.Lead;
            string name = $"from {work.Text!.MapName(from.At.Map)}";
            bool known = from.FromX >= 0;
            bool pictured = work.Settings.ShowOriginPreviews && _tip.From.Places.Count == 0 && !_tip.To.Places.Exists(to => to.Picture is { } shown && shown.Map == from.At.Map
                && (!known || Math.Max(Math.Abs(shown.X - from.FromX), Math.Abs(shown.Y - from.FromY)) <= 2));
            _tip.From.Add(Listed(known ? name : $"{name}, EV{from.At.Event:0000}", known ? (from.FromX, from.FromY) : null, count, way,
                                 pictured ? Preview(_fromPreview, from.At.Map, from.FromX, from.FromY) : null));
        }
        _tip.From.More = Math.Max(0, sources.Count - MostListed);
    }

    private int Shows(MapEvent ev) => PageRules.Active(ev, work.Pages, work.Game!.Database.Is2003)?.Number ?? -1;

    private List<(Destination To, (Lead Lead, bool? Open) Way)> Judged(MapEvent ev, int map = 0)
    {
        int shows = Shows(ev);
        return [.. _ways.GetValueOrDefault(ev.Id, []).Where(to => map == 0 || to.Map == map).Select(to => (To: to, Way: MapLeads.Under(_guards, _leads.Through(ev.Id, to), work.Pages, shows)))
                         .OrderBy(way => MapLeads.Rank(way.Way.Open))];
    }

    private List<((Lead Lead, bool? Open) Way, int Count)> Sources(Lead[] arriving) =>
        [.. arriving.GroupBy(lead => lead.At.Map).Select(leads => (Way: MapLeads.Under(_guards, leads, work.Pages), Count: leads.Count())).OrderBy(source => MapLeads.Rank(source.Way.Open))];

    private PlacesTip.Picture? Preview(SceneLoader loader, int map, int x, int y)
    {
        var game = work.Game!;
        if (!game.HasMap(map)) return null;
        loader.Want(game, map, work.MapInMemory, (x, y));
        bool shows = loader.Scene() is { } scene ? scene.Tiles != null || scene.Parallax != null : loader.Problem == null && !HasNoTiles(game, map);
        return shows ? new(loader, map, x, y, work.Pages) : null;
    }

    private bool HasNoTiles(Game game, int map) =>
        work.Index is { } index && index.MapChipsets.TryGetValue(map, out int tileset) && game.Database.Chipsets.TryGetValue(tileset, out var chipset) && chipset.File.Length == 0;

    private PlacesTip.Place Listed(string name, (int X, int Y)? square, int teleports, (Lead Lead, bool? Open) way, PlacesTip.Picture? picture)
    {
        string counted = teleports > 1 ? $", {teleports} teleports" : "";
        var (first, second) = square is { } at ? (name, $"({at.X}, {at.Y}){counted}") : (name + counted, "");
        return new(first, second, CommandListView.Color(CommandKind.Travel), Needs(way, out string mark), mark, picture);
    }

    private string Needs((Lead Lead, bool? Open) way, out string mark)
    {
        string text = Waits(way.Lead);
        var guard = _guards[way.Lead.Guard];
        if (way.Open == false && guard.Status(work.Pages) != false)
            text = text.Length > 0 ? $"{text.TrimEnd('.')}; only on page {way.Lead.At.Page}" : $"Only on page {way.Lead.At.Page}";
        bool marked = text.Length > 0 && (guard.Any || way.Lead.Several || way.Open == false);
        mark = marked ? WayWords.Mark(way.Open) : "";
        return marked ? text.TrimEnd('.') : text;
    }
}
