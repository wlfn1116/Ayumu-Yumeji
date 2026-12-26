using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;
using Ayumu_Yumeji.Yume2kki;
using Need = Ayumu_Yumeji.Yume2kki.Need;
using NeedKind = Ayumu_Yumeji.Yume2kki.NeedKind;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Yume2kkiTab
{
    private void Refresh(Game game, Completion completion, Tally tally)
    {
        if (_rowsFor == (tally, work.TranslationVersion)) return;
        bool same = _rowsFor.Translation == work.TranslationVersion && ReferenceEquals(_rowsFrom, completion) && Matches(tally);
        (_rowsFor, _rowsFrom) = ((tally, work.TranslationVersion), completion);
        _rowsVersion++;
        if (same)
        {
            int i = 0;
            foreach (var group in tally.Groups)
                foreach (var entry in group.Entries)
                {
                    var row = _rows[i++];
                    (row.Entry, row.Group, row.Needs, row.Where) = (entry, group, null, null);
                }
        }
        else
        {
            _rows.Clear();
            _rowAt.Clear();
            foreach (var group in tally.Groups)
            {
                string name = GroupName(group);
                foreach (var entry in group.Entries)
                {
                    _rowAt.TryAdd(entry.Key, _rows.Count);
                    _rows.Add(new Row(entry, group, group.Kind == GroupKind.Other ? KindName(entry.Other) : name, NumberOf(group, entry), NameOf(game, group, entry)));
                }
            }
        }
        Lines(tally);
    }

    private bool Matches(Tally tally)
    {
        int i = 0;
        foreach (var entry in tally.Groups.SelectMany(g => g.Entries))
            if (i >= _rows.Count || _rows[i++].Entry.Key != entry.Key) return false;
        return i == _rows.Count;
    }

    private void Lines(Tally tally)
    {
        _lines.Clear();
        var broken = new List<string>();
        foreach (var group in tally.Groups)
        {
            string name = GroupName(group);
            HashSet<string> missing = [], earned = [];
            bool open = false;
            foreach (var entry in group.Entries.Where(e => e.Wanted))
            {
                if (entry.Done)
                {
                    if (entry.Lockable) earned.Add(entry.Key);
                    continue;
                }
                if (entry.Unlockable) missing.Add(entry.Key);
                open |= entry.Needs.Count > 0;
            }
            if (group.Broken && group.Kind != GroupKind.Other) broken.Add(name);
            _lines.Add(new Line(group, name, CountOf(group, Viewing), PercentOf(group), missing, earned, open));
        }
        var counted = _lines.Where(l => l.Group.Kind != GroupKind.Other && !l.Group.Broken).ToList();
        _unlockAll = counted.Exists(l => l.Open);
        _canAll = _unlockAll || counted.Exists(l => l.Earned.Count > 0);
        _percent = broken.Count switch
        {
            0 => tally.Total > 0 ? $"{(long)tally.Got * 100 / tally.Total}%" : "",
            1 => $"{broken[0]} not counted",
            _ => $"{broken.Count} groups not counted",
        };
    }

    private List<int> Shown(out bool fresh)
    {
        string filter = _filter.Trim();
        bool missing = !Viewing && work.Settings.Yume2kkiOnlyMissing;
        fresh = _shownFor != (_rowsVersion, filter, _group, missing);
        if (!fresh) return _shown;
        _shownFor = (_rowsVersion, filter, _group, missing);
        _shown.Clear();
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if ((!missing || !row.Entry.Done) && (_group is not { } group || (row.Group.Kind, row.Group.Where) == group) &&
                ListFilter.Matches(filter, row.Name, row.Number))
                _shown.Add(i);
        }
        return _shown;
    }

    private string WhyEmpty()
    {
        if (_filter.Trim().Length > 0) return "No row matches.";
        var uncounted = _lines.Find(line => line.Group.Broken && (_group == null ? line.Group.Kind != GroupKind.Other : _group == (line.Group.Kind, line.Group.Where)));
        if (uncounted != null) return _group == null ? _percent : uncounted.Count;
        return !Viewing && work.Settings.Yume2kkiOnlyMissing ? "Nothing is missing." : "No row matches.";
    }

    private static string GroupName(Group group) => group.Kind switch
    {
        GroupKind.Wallpapers => "PC Wallpapers",
        GroupKind.SoundRoom => "Sound Room",
        GroupKind.Puzzles => "Kura Puzzles",
        GroupKind.Worlds => "Worlds Visited",
        GroupKind.Effects => "Effects",
        GroupKind.MenuTypes => "Menu Type",
        GroupKind.SoundEffects => "Sound Effects",
        GroupKind.ScreenBgm => "PC Screen BGM",
        GroupKind.Endings => "Endings",
        GroupKind.Masks => "Masks",
        GroupKind.List => group.Where,
        _ => "Other progress",
    };

    private static string KindName(OtherKind kind) => kind switch
    {
        OtherKind.Event => "Event",
        OtherKind.PlaceReached => "Place reached",
        OtherKind.Item => "Item",
        OtherKind.MapRecorded => "Map recorded",
        OtherKind.MapVisited => "Map visited",
        OtherKind.Hostile => "Hostile",
        OtherKind.OutOfReach => "Out of reach",
        _ => "Map out of reach",
    };

    private static string CountOf(Group group, bool totals) =>
        group.Broken ? "Counted differently in this version"
        : totals ? group.Kind == GroupKind.SoundRoom ? $"Track {group.Tracks}, Variant {group.Total}" : $"{group.Total}"
        : group.Kind == GroupKind.SoundRoom ? $"Track {group.TracksGot} / {group.Tracks}, Variant {group.Got} / {group.Total}"
        : $"{group.Got} / {group.Total}";

    private static string PercentOf(Group group) => Share(group) < 0 ? "" : $"{(long)group.Got * 100 / group.Total}%";

    private static double Share(Group group) => group.Broken || group.Kind == GroupKind.Other || group.Total <= 0 ? -1 : (double)group.Got / group.Total;

    private int Counted(Group group) => group.Broken ? -1 : Viewing ? group.Total : group.Got;

    private Comparison<Line>? LineOrder(string column) => column switch
    {
        "Group" => (a, b) => Natural.Compare(a.Name, b.Name),
        "Count" => (a, b) => Counted(a.Group).CompareTo(Counted(b.Group)),
        "%" => (a, b) => Share(a.Group).CompareTo(Share(b.Group)),
        _ => null,
    };

    private string NeedsText(Row row) => row.Needs ??= NeedsOf(row.Group, row.Entry);

    private string WhereText(Row row) => row.Where ??= WhereOf(row.Entry);

    private Comparison<int>? EntryOrder(string column) => column switch
    {
        "Group" or "Kind" => (a, b) => Natural.Compare(_rows[a].Kind, _rows[b].Kind),
        "No." => (a, b) => Natural.Compare(_rows[a].Number, _rows[b].Number),
        "Name" => (a, b) => Natural.Compare(_rows[a].Name, _rows[b].Name),
        "Needs" => (a, b) => Natural.Compare(NeedsText(_rows[a]), NeedsText(_rows[b])),
        "Where" => (a, b) => Natural.Compare(WhereText(_rows[a]), WhereText(_rows[b])),
        _ => null,
    };

    private static string NumberOf(Group group, Entry entry) => group.Kind switch
    {
        GroupKind.Other or GroupKind.Effects => "",
        GroupKind.Worlds => entry.Number > 0 ? entry.Number.ToString("0000") : "",
        _ => entry.Number.ToString(),
    };

    private string NameOf(Game game, Group group, Entry entry) => group.Kind switch
    {
        GroupKind.Wallpapers => Titled(group.TextMap, entry),
        GroupKind.SoundRoom => entry.Name.Length > 0 ? $"Variant {Letters(entry.Variant)}: {entry.Name}" : $"Variant {Letters(entry.Variant)}",
        GroupKind.Puzzles => work.Term(entry.Name),
        GroupKind.Effects => work.Term(entry.Name, "items.name"),
        GroupKind.Worlds => game.Tree.Name(entry.Number) is { Length: > 0 } map ? work.MapName(map) : entry.Name,
        GroupKind.Other => OtherName(entry),
        _ => entry.Name,
    };

    private string Titled(int map, Entry entry)
    {
        string title = Translated(map, entry.Name).Trim(), author = Translated(map, entry.Detail).Trim();
        return author.Length == 0 ? title : title.Length == 0 ? $"by {author}" : $"{title} by {author}";
    }

    private string Translated(int map, string text) => work.Translation?.Message(map, text) ?? text;

    private string OtherName(Entry entry)
    {
        var kind = entry.Needs.Count > 0 ? entry.Needs[0].Kind : NeedKind.Other;
        return kind switch
        {
            NeedKind.Switch => $"Switch {work.Label(DbSections.Switches, entry.Number)}",
            NeedKind.Item => $"Item {work.Label(DbSections.Items, entry.Number)}",
            _ when entry.Number > 0 => $"Map {work.MapLabel(entry.Number)}",
            NeedKind.Skill => $"Record {work.Label(DbSections.Skills, entry.Variant)}",
            _ => $"Counter {work.Label(DbSections.Variables, entry.Variant)}",
        };
    }

    private string NeedsOf(Group group, Entry entry) =>
        group.Broken || group.Kind == GroupKind.Other ? ""
        : entry.Needs.Count == 0 ? "Unknown"
        : string.Join(", ", entry.Needs.Select(Said));

    private string Said(Need need) => need.Kind switch
    {
        NeedKind.Switch => $"Switch {work.Label(DbSections.Switches, need.Id)}" + (need.On ? "" : " off"),
        NeedKind.Variable => $"Variable {work.Label(DbSections.Variables, need.Id)} {Compared(need)}",
        NeedKind.Visit => $"Visit {work.MapLabel(need.Id)}" + (need.Value > 1 ? $" {need.Value} times" : ""),
        NeedKind.Nights => Words.Counted(need.Value, "night") + " slept",
        NeedKind.Skill => $"Skill {work.Label(DbSections.Skills, need.Value)}",
        NeedKind.Item => $"Item {work.Label(DbSections.Items, need.Id)}",
        NeedKind.Hp => $"HP {need.Value} or more",
        NeedKind.Effects => Words.Counted(need.Value, "effect"),
        NeedKind.AllEffects => "All effects",
        NeedKind.Puzzles => Words.Counted(need.Value, "Kura Puzzle"),
        NeedKind.Nothing => "Nothing",
        _ => "",
    };

    private static string Compared(Need need) => need.Op switch
    {
        0 => $"is {need.Value}",
        1 or 3 => $"at least {need.Value}",
        2 or 4 => $"at most {need.Value}",
        _ => $"not {need.Value - 1}",
    };

    private static void TextBefore(string text, float buttons)
    {
        float gap = ImGui.GetStyle().ItemSpacing.X, start = ImGui.GetCursorPosX(), right = start + ImGui.GetContentRegionAvail().X;
        if (right - start > buttons + gap)
        {
            TextFitted(text, buttons + gap);
            ImGui.SameLine();
        }
        ImGui.SetCursorPosX(MathF.Max(start, right - buttons));
    }

    private string WhereOf(Entry entry) => entry.Place is { } place ? work.MapLabel(place.Map) : "";

    private static string Letters(int number)
    {
        string letters = "";
        for (int left = number; left > 0; left = (left - 1) / 26) letters = (char)('A' + (left - 1) % 26) + letters;
        return letters.Length > 0 ? letters : $"{number}";
    }
}
