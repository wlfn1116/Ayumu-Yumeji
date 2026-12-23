using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly SceneLoader[] _toPreviews = [new(), new(), new(), new()];
    private readonly SceneLoader _fromPreview = new();

    private void HoverTip(Map map, (int X, int Y) square, (Vector2 At, Vector2 Pivot)? at = null)
    {
        var here = EventsAt(map, square).ToList();
        var arriving = work.Settings.ShowLinks && _leads.Arrivals.TryGetValue(Own(map, square), out var list) ? list : null;
        if (here.Count == 0 && arriving == null) return;
        bool previews = work.Settings.ShowLinkPreviews && work.Game != null;
        var shown = new List<Destination>();
        if (at is { } beside) ImGui.SetNextWindowPos(beside.At, ImGuiCond.Always, beside.Pivot);
        ImGui.BeginTooltip();
        foreach (var ev in here)
        {
            var page = _shown.FirstOrDefault(s => s.Event == ev).Page;
            ImGui.TextUnformatted(EventLabel(ev));
            ColoredText(Gray, page == null ? "No page shows" : $"Page {page.Number} of {ev.Pages.Count}: {page.TriggerName}, {page.LayerName}");
            var ways = Judged(ev);
            for (int i = 0; i < Math.Min(ways.Length, MostListed); i++)
            {
                var (to, way) = ways[i];
                ColoredText(CommandListView.Color(CommandKind.Travel), to.Count > 1 ? $"{PlaceOf(way)}, {to.Count} teleports" : PlaceOf(way));
                WaitsLine(way);
            }
            if (ways.Length > MostListed) ColoredText(Gray, $"and {ways.Length - MostListed} more");
            if (previews) DestinationPreviews(ways, shown);
        }
        if (arriving != null)
        {
            if (here.Count > 0) ImGui.Separator();
            var sources = arriving.GroupBy(l => l.At.Map).Select(g => (Lead: g.First(), Count: g.Count())).ToList();
            foreach (var (from, count) in sources.Take(MostListed))
            {
                string name = work.Text!.MapName(from.At.Map);
                string place = from.FromX >= 0 ? $"from {name} ({from.FromX}, {from.FromY})" : $"from {name}, EV{from.At.Event:0000}";
                ColoredText(CommandListView.Color(CommandKind.Travel), count > 1 ? $"{place}, {count} teleports" : place);
                WaitsLine(MapLeads.Under(_guards, _leads.From(from.At.Map).Where(l => l.ToX == from.ToX && l.ToY == from.ToY), work.Pages));
            }
            if (sources.Count > MostListed) ColoredText(Gray, $"and {sources.Count - MostListed} more");
            var source = sources[0].Lead;
            bool elsewhere = !shown.Exists(to => to.Map == source.At.Map
                && (source.FromX < 0 || Math.Max(Math.Abs(to.Lead.ToX - source.FromX), Math.Abs(to.Lead.ToY - source.FromY)) <= 2));
            if (previews && elsewhere) _fromPreview.Draw(work.Game!, source.At.Map, source.FromX, source.FromY, work.MapInMemory, work.Pages);
        }
        ImGui.EndTooltip();
    }

    private const int MostListed = 4;

    private const float PreviewWidth = 20f * 16f;

    private int Shows(MapEvent ev) => PageRules.Active(ev, work.Pages, work.Game!.Database.Is2003)?.Number ?? -1;

    private (Destination To, (Lead Lead, bool? Open) Way)[] Judged(MapEvent ev)
    {
        var to = _leads.Of(ev.Id);
        int shows = Shows(ev);
        var ways = new (Destination, (Lead, bool?))[to.Length];
        for (int i = 0; i < to.Length; i++) ways[i] = (to[i], MapLeads.Under(_guards, _leads.Through(ev.Id, to[i]), work.Pages, shows));
        return ways;
    }

    private static IEnumerable<(Destination To, (Lead Lead, bool? Open) Way)> Likely((Destination To, (Lead Lead, bool? Open) Way)[] ways) =>
        ways.Any(way => way.Way.Open != false) ? ways.Where(way => way.Way.Open != false) : ways.Take(1);

    private string PlaceOf((Lead Lead, bool? Open) way) => way.Lead.Known
        ? $"to {work.Text!.MapName(way.Lead.ToMap)} ({way.Lead.ToX}, {way.Lead.ToY})"
        : $"to {work.Text!.MapName(way.Lead.ToMap)}";

    private void DestinationPreviews((Destination To, (Lead Lead, bool? Open) Way)[] ways, List<Destination> shown)
    {
        var likely = Likely(ways).Take(_toPreviews.Length - shown.Count).ToList();
        for (int i = 0; i < likely.Count; i++)
        {
            var (to, way) = likely[i];
            if (i % 2 == 1) ImGui.SameLine();
            ImGui.BeginGroup();
            if (likely.Count > 1) WrappedText(Gray, PlaceOf(way), PreviewWidth);
            _toPreviews[shown.Count].Draw(work.Game!, to.Map, to.Lead.ToX, to.Lead.ToY, work.MapInMemory, work.Pages);
            ImGui.EndGroup();
            shown.Add(to);
        }
    }

    private void WaitsLine((Lead Lead, bool? Open) way)
    {
        string text = Waits(way.Lead);
        var guard = _guards[way.Lead.Guard];
        if (way.Open == false && guard.Status(work.Pages) != false)
            text = text.Length > 0 ? $"{text.TrimEnd('.')}; only on page {way.Lead.At.Page}" : $"Only on page {way.Lead.At.Page}";
        if (text.Length > 0) WrappedText(Gray, guard.Any || way.Lead.Several || way.Open == false ? WayWords.Marked(text, way.Open) : text, PreviewWidth);
    }
}
