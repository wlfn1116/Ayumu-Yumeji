namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectDetails
{
    private static readonly StructDef ItemRecord = LcfSchema.Struct("Item");

    private string TextOf(int item, string key) => _db.Table(DbSections.Items).TryGetValue(item, out var record) ? record.Str(ItemRecord.Field(key)!.Id, _db.Encoding) : "";

    private static string Following(string own, string was, string now) => own == was ? now : own[..^own.TrimStart().Length] + now.TrimStart();

    private int[] Alike(string key, string text) => Array.FindAll(_effect.Items, item => TextOf(item, key).Trim() == text.Trim());

    public string Text(string key) => TextOf(_effect.Items[0], key);

    public bool SetText(string key, string text, PoFile? terms)
    {
        string was = Text(key);
        if (Transcode.Stored(text, _db.Encoding) == was) return false;
        var records = _db.Table(DbSections.Items);
        foreach (int item in Alike(key, was))
        {
            string own = TextOf(item, key);
            LcfValue.SetText(records[item], ItemRecord.Field(key)!, Following(own, was, text), _db.Encoding);
            terms?.CarryTerm(new(DbSections.Items, item, key), own, TextOf(item, key));
        }
        _db.Touch(DbSections.Items);
        return true;
    }

    public PoEntry? Term(string key, PoFile terms) => terms.Term(new(DbSections.Items, _effect.Items[0], key), Text(key));

    public void SetTerm(string key, string text, PoFile terms)
    {
        string original = Text(key), was = Term(key, terms)?.Text ?? "";
        foreach (int item in Alike(key, original))
        {
            var place = new TermPlace(DbSections.Items, item, key);
            string own = TextOf(item, key), term = terms.Term(place, own)?.Text ?? "";
            if (term.Trim() == was.Trim()) terms.SetTerm(place, own, own == original || text.Length == 0 ? text : Following(term.Length > 0 ? term : own, was, text));
        }
    }
}
