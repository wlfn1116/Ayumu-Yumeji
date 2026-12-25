using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal readonly struct Bound(RecordForm form, StructDef def, ChunkList record)
{
    public StructDef Def => def;
    public ChunkList Record => record;
    public bool Locked => form.Locked;

    public int Int(string key) => form.Int(def, record, key);
    public string Str(string key) => form.Str(def, record, key);
    public void Set(string key, int value) => form.Set(def, record, key, value);
    public void Set(string key, string value) => form.Set(def, record, key, value);
    public bool TextBox(string key, float width = Fill, string? hint = null) => form.TextBox(def, record, key, width, hint);
    public bool Optional(string key, int least, int most, int usual, string hint) => form.Optional(def, record, key, least, most, usual, hint);
    public bool Number(string key, int least, int most, float width = 0f) => form.Number(def, record, key, least, most, width);
    public bool Slider(string key, int least, int most, float width = Fill, bool past = false) => form.Slider(def, record, key, least, most, width, past);
    public bool Check(string key, string label) => form.Check(def, record, key, label);
    public bool Choice(string key, string[] labels, float width = Fill, int first = 0) => form.Choice(def, record, key, labels, width, first);
    public bool Radios(string key, string[] labels, bool down = false, int first = 0) => form.Radios(def, record, key, labels, down, first);
    public bool Pick(string key, float width = Fill, bool none = false) => form.Pick(def, record, key, width, none);
    public bool File(string key) => form.File(def, record, key);
    public bool Sound(string key) => form.Sound(def, record, key);
    public bool RankList(string key, float height) => form.RankList(def, record, key, height);
    public bool Checks(string key, float height) => form.Checks(def, record, key, height);
    public SortedDictionary<int, ChunkList> Records(string key) => form.Records(def, record, key);
    public void Store(string key, SortedDictionary<int, ChunkList> records) => form.StoreRecords(def, record, key, records);
}
