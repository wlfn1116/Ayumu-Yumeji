using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal sealed class EventReader
{
    private readonly Encoding _encoding;
    private readonly LcfIO.ItemReader<MapEvent> _event;
    private readonly LcfIO.ItemReader<EventPage> _page;
    private byte[] _graphicFrom = [];
    private string _graphic = "";
    private bool _lacksMoveType;

    public EventReader(Encoding encoding) => (_encoding, _event, _page) = (encoding, Event, Page);

    public List<MapEvent> Read(ReadOnlyMemory<byte>? events) => LcfIO.ReadItems(events, _event, static ev => ev.Id);

    private MapEvent Event(int id, ReadOnlyMemory<byte> data, ref int pos)
    {
        int start = pos;
        var fields = new StructView(data, ref pos);
        _lacksMoveType = false;
        return new MapEvent(new StoredFields(data[start..pos]))
        {
            Id = id, Name = fields.Str(1, _encoding), X = fields.Int(2), Y = fields.Int(3),
            Pages = LcfIO.ReadItems(fields.Get(5), _page, static page => page.Number), Changed = _lacksMoveType,
        };
    }

    private EventPage Page(int number, ReadOnlyMemory<byte> data, ref int pos)
    {
        int start = pos, at = 0;
        var fields = new StructView(data, ref pos);
        var condition = new StructView(fields.Get(2), ref at);
        _lacksMoveType |= !fields.Has(0x1F);
        return new EventPage(new StoredFields(data[start..pos]))
        {
            Number = number,
            Condition = new PageCondition(condition.Int(1), condition.Int(2, 1), condition.Int(3, 1), condition.Int(4, 1), condition.Int(5),
                                          condition.Int(6, 1), condition.Int(7, 1), condition.Int(8), condition.Int(9), condition.Int(10, 1)),
            CharSet = Graphic(fields.Bytes(0x15)),
            CharIndex = fields.Int(0x16),
            Direction = fields.Int(0x17, 2),
            Pattern = fields.Int(0x18, 1),
            Translucent = fields.Flag(0x19),
            MoveType = fields.Int(0x1F, EventPage.Wandering),
            MoveFrequency = fields.Int(0x20, 3),
            Trigger = fields.Int(0x21),
            Layer = fields.Int(0x22),
            NoOverlap = fields.Flag(0x23),
            AnimationType = fields.Int(0x24),
            MoveSpeed = fields.Int(0x25, 3),
            Commands = EventCommand.ReadList(fields.Get(0x34)),
        };
    }

    private string Graphic(ReadOnlySpan<byte> name)
    {
        if (name.IsEmpty) return "";
        if (!name.SequenceEqual(_graphicFrom)) (_graphicFrom, _graphic) = (name.ToArray(), _encoding.GetString(name));
        return _graphic;
    }
}
