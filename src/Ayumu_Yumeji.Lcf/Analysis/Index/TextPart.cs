namespace Ayumu_Yumeji.Lcf;

public readonly record struct TextEntry(CommandPlace At, int Code, int Text);

public sealed class TextPart
{
    private readonly byte[] _texts, _events;

    private TextPart(byte[] texts, byte[] events) => (_texts, _events) = (texts, events);

    public ReadOnlySpan<byte> Of(TextEntry entry)
    {
        int at = entry.Text;
        return Next(_texts, ref at, out _);
    }

    internal void Find(Func<int, ReadOnlySpan<byte>, bool> wanted, List<TextEntry> found)
    {
        ReadOnlySpan<byte> texts = _texts, events = _events;
        ulong[]? hits = null;
        bool commands = false;
        for (int at = 0; at < texts.Length; )
        {
            int start = at;
            var text = Next(texts, ref at, out int code);
            if (!wanted(code, text)) continue;
            (hits ??= new ulong[(texts.Length >> 6) + 1])[start >> 6] |= 1UL << start;
            commands |= code != GameIndex.EventName;
        }
        for (int at = 0; hits != null && at < events.Length; )
        {
            int map = Ber.Read(events, ref at), ev = Ber.Read(events, ref at), name = Ber.Read(events, ref at) - 1, length = Ber.Read(events, ref at), end = at + length;
            if (name >= 0 && Holds(hits, name)) found.Add(new TextEntry(new CommandPlace(map, ev, 0, -1), GameIndex.EventName, name));
            while (commands && at < end)
            {
                int page = Ber.Read(events, ref at), line = Ber.Read(events, ref at), text = Ber.Read(events, ref at);
                if (Holds(hits, text)) found.Add(new TextEntry(new CommandPlace(map, ev, page, line), CodeOf(text), text));
            }
            at = end;
        }
    }

    private static bool Holds(ulong[] bits, int at) => (bits[at >> 6] >> at & 1) != 0;

    private int CodeOf(int text)
    {
        Next(_texts, ref text, out int code);
        return code;
    }

    private static ReadOnlySpan<byte> Next(ReadOnlySpan<byte> texts, scoped ref int at, out int code)
    {
        code = Ber.Read(texts, ref at) - 1;
        int length = Ber.Read(texts, ref at);
        at += length;
        return texts.Slice(at - length, length);
    }

    internal sealed class Collector : IEqualityComparer<int>
    {
        private readonly MemoryStream _texts = new(), _events = new(), _commands = new();
        private readonly HashSet<int> _known;
        private CommandPlace _last;
        private int? _name;
        private bool _ordered = true;

        public Collector() => _known = new HashSet<int>(this);

        public void Add(CommandPlace at, int code, ReadOnlySpan<byte> text)
        {
            int start = (int)_texts.Length;
            Ber.Write(_texts, code + 1);
            Ber.Write(_texts, text.Length);
            _texts.Write(text);
            if (!_known.Add(start) && _known.TryGetValue(start, out int known))
            {
                _texts.SetLength(start);
                start = known;
            }
            Add(new TextEntry(at, code, start));
        }

        public TextPart? Take()
        {
            var part = Written();
            if (!_ordered)
            {
                var entries = new List<TextEntry>();
                part.Find((_, _) => true, entries);
                foreach (var entry in entries.OrderBy(entry => entry.At)) Add(entry);
                part = Written();
            }
            _texts.SetLength(0);
            _known.Clear();
            _ordered = true;
            return part._events.Length == 0 ? null : part;
        }

        private TextPart Written()
        {
            CloseEvent();
            var part = new TextPart(_texts.ToArray(), _events.ToArray());
            _events.SetLength(0);
            _last = default;
            return part;
        }

        private void Add(TextEntry entry)
        {
            var at = entry.At;
            if ((at.Map, at.Event) != (_last.Map, _last.Event)) CloseEvent();
            _ordered &= _last.CompareTo(at) <= 0;
            _last = at;
            if (entry.Code == GameIndex.EventName)
            {
                _name = entry.Text;
                return;
            }
            Ber.Write(_commands, at.Page);
            Ber.Write(_commands, at.Line);
            Ber.Write(_commands, entry.Text);
        }

        private void CloseEvent()
        {
            if (_name == null && _commands.Length == 0) return;
            Ber.Write(_events, _last.Map);
            Ber.Write(_events, _last.Event);
            Ber.Write(_events, _name + 1 ?? 0);
            Ber.Write(_events, (int)_commands.Length);
            _commands.WriteTo(_events);
            _commands.SetLength(0);
            _name = null;
        }

        private ReadOnlySpan<byte> Record(int start)
        {
            var texts = _texts.GetBuffer().AsSpan(0, (int)_texts.Length);
            int end = start;
            Next(texts, ref end, out _);
            return texts[start..end];
        }

        public bool Equals(int a, int b) => Record(a).SequenceEqual(Record(b));

        public int GetHashCode(int start)
        {
            var hash = new HashCode();
            hash.AddBytes(Record(start));
            return hash.ToHashCode();
        }
    }
}
