namespace Ayumu_Yumeji.Lcf;

public readonly record struct TermPlace(DbSection Section, int Id, string Key)
{
    internal string Context => $"{Section.Key}.{Key}";
}

public sealed record TermEdit(TermPlace Place, string Original, PoText? Before, PoText? After);

public sealed partial class PoFile
{
    private readonly Dictionary<(string Context, string Original), (TermPlace Place, PoText? Held)> _before = [];
    private readonly Dictionary<TermPlace, string> _from = [];
    private Lazy<Dictionary<(string, string), PoEntry>> _terms;
    private bool _shorter;

    private Dictionary<(string, string), PoEntry> ByPlace()
    {
        var terms = new Dictionary<(string, string), PoEntry>(Entries.Count);
        foreach (var entry in Entries)
            if ((entry.Context ?? "", entry.Original) is var place && (entry.Translated || !terms.ContainsKey(place))) terms[place] = entry;
        return terms;
    }

    internal IEnumerable<PoEntry> Shown => _terms.Value.Values;

    public PoEntry? Term(TermPlace place, string original) => _terms.Value.GetValueOrDefault((place.Context, original));

    public void SetTerm(TermPlace place, string original, string text) =>
        Change(place, original, text.Length > 0 || Term(place, original) is { Raw.IsEmpty: false } ? new PoText(text, false, "") : null);

    public void CarryTerm(TermPlace place, string was, string now)
    {
        if (!_from.TryGetValue(place, out string? from)) _from[place] = from = was;
        if (was != from && _before.TryGetValue((place.Context, was), out var before)) Put(place, was, before.Held);
        if (now.Length > 0 && Term(place, now) is not { Translated: true } && Term(place, from) is { Translated: true } source) Change(place, now, source.Carried(now));
    }

    private void Change(TermPlace place, string original, PoText? to)
    {
        _before.TryAdd((place.Context, original), (place, Term(place, original)?.Held));
        Put(place, original, to);
    }

    private void Put(TermPlace place, string original, PoText? to)
    {
        var entry = Term(place, original);
        if (to is { } held)
        {
            if (entry == null)
            {
                Entries.Add(entry = PoEntry.Fresh(place.Context, original));
                entry.Notes.Add($"ID {place.Id}");
            }
            entry.Held = held;
        }
        else if (entry != null)
        {
            Entries.Remove(entry);
            _shorter |= !entry.Raw.IsEmpty;
        }
        Forget();
    }

    public bool Recorded => _before.Count > 0;

    public List<TermEdit> TakeEdits()
    {
        List<TermEdit> edits =
        [
            .. _before.Select(was => new TermEdit(was.Value.Place, was.Key.Original, was.Value.Held, Term(was.Value.Place, was.Key.Original)?.Held)).Where(edit => edit.Before != edit.After),
        ];
        _before.Clear();
        _from.Clear();
        return edits;
    }

    public bool Holds(TermEdit edit, bool after) => Term(edit.Place, edit.Original)?.Held == (after ? edit.After : edit.Before);

    public void Apply(TermEdit edit, bool again) => Put(edit.Place, edit.Original, again ? edit.After : edit.Before);
}
