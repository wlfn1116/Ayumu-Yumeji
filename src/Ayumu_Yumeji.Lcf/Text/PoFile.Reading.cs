using System.Buffers;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class PoFile
{
    private enum Part { None, Context, Id, Text }

    private static ReadOnlySpan<byte> Plural => "msgid_plural"u8;

    public static PoFile Load(string path, bool plainNeedsNone = false)
    {
        byte[] bytes = Utf8(FileStamp.Read(path, out var stamp));
        bool returns = bytes.AsSpan().IndexOf("\r\n"u8) >= 0;
        ReadOnlyMemory<byte> text = returns ? Replaced(bytes, "\r\n"u8, "\n"u8) : bytes;
        var file = new PoFile { File = new StoredFile(path, null, stamp), _returns = returns, _spaced = text.Span.EndsWith("\n\n"u8) };
        var reader = new Reader();
        foreach (var range in Blocks(text.Span))
        {
            var block = text[range];
            var entry = reader.Read(block);
            if (entry == null) file._kept.Add((file._header.IsEmpty && file.Entries.Count == 0 ? -1 : file.Entries.Count, block));
            else if (entry.Original.Length == 0 && entry.Context == null && file._header.IsEmpty && file.Entries.Count == 0)
                file._header = block;
            else
            {
                entry.Wanted = PoEntry.HasText(entry.Original, plainNeedsNone);
                file.Entries.Add(entry);
            }
        }
        return file;
    }

    private static byte[] Utf8(byte[] bytes)
    {
        if (bytes is not [0x00 or 0xEF or 0xFE or 0xFF, ..]) return bytes;
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return Encoding.UTF8.GetBytes(reader.ReadToEnd());
    }

    private static List<Range> Blocks(ReadOnlySpan<byte> text)
    {
        var blocks = new List<Range>();
        int start = -1, end = 0;
        var seen = Part.None;
        foreach (var range in text.Split((byte)'\n'))
        {
            var line = Trimmed(text[range]);
            var part = line.StartsWith("msgctxt"u8) ? Part.Context : line.StartsWith("msgid"u8) && !line.StartsWith(Plural) ? Part.Id : line.StartsWith("msgstr"u8) ? Part.Text : Part.None;
            bool blank = line.IsEmpty;
            if (start >= 0 && (blank ? seen is Part.None or Part.Text : part is Part.Context or Part.Id ? seen >= Part.Id : line[0] == '#' && seen == Part.Text))
            {
                blocks.Add(start..end);
                (start, seen) = (-1, Part.None);
            }
            if (blank) continue;
            if (start < 0) start = range.Start.Value;
            end = range.End.Value;
            if (part > seen) seen = part;
        }
        if (start >= 0) blocks.Add(start..end);
        return blocks;
    }

    private static ReadOnlySpan<byte> Trimmed(ReadOnlySpan<byte> text)
    {
        while (Rune.DecodeFromUtf8(text, out var first, out int length) == OperationStatus.Done && Rune.IsWhiteSpace(first)) text = text[length..];
        while (Rune.DecodeLastFromUtf8(text, out var last, out int length) == OperationStatus.Done && Rune.IsWhiteSpace(last)) text = text[..^length];
        return text;
    }

    private sealed class Reader
    {
        private readonly ArrayBufferWriter<byte> _context = new(), _id = new(), _text = new(), _previous = new();
        private readonly List<string> _notes = [], _comments = [], _flags = [];

        public PoEntry? Read(ReadOnlyMemory<byte> block)
        {
            foreach (var part in (ReadOnlySpan<ArrayBufferWriter<byte>>)[_context, _id, _text, _previous]) part.ResetWrittenCount();
            foreach (var list in (ReadOnlySpan<List<string>>)[_notes, _comments, _flags]) list.Clear();
            ArrayBufferWriter<byte>? into = null;
            bool hasContext = false, hasId = false, fuzzy = false, rewrite = false;
            foreach (var range in block.Span.Split((byte)'\n'))
            {
                var line = block.Span[range].TrimStart(" \t"u8);
                if (line.StartsWith("#."u8))
                {
                    into = null;
                    _notes.Add(Encoding.UTF8.GetString(Trimmed(line[2..])));
                }
                else if (line.StartsWith("#,"u8))
                {
                    into = null;
                    foreach (string flag in Encoding.UTF8.GetString(line[2..]).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                        if (flag == "fuzzy") fuzzy = true;
                        else _flags.Add(flag);
                }
                else if (line.StartsWith("#| msgid "u8)) Unquote(line[9..], into = _previous);
                else if (line.StartsWith("#| \""u8) && into == _previous) Unquote(line[3..], into);
                else if (line is [(byte)'#', ..])
                {
                    into = null;
                    _comments.Add(Encoding.UTF8.GetString(line));
                }
                else if (line.StartsWith(Plural) || line.StartsWith("msgstr["u8)) return null;
                else if (line.StartsWith("msgctxt"u8))
                {
                    hasContext = true;
                    Unquote(line[7..], into = _context);
                }
                else if (line.StartsWith("msgid"u8))
                {
                    hasId = true;
                    Unquote(line[5..], into = _id);
                }
                else if (line.StartsWith("msgstr"u8)) rewrite |= Unquote(line[6..], into = _text);
                else if (line is [(byte)'"', ..] && into != null) rewrite |= Unquote(line, into) && into == _text;
            }
            if (!hasId) return null;
            var entry = new PoEntry { Context = hasContext ? Encoding.UTF8.GetString(_context.WrittenSpan) : null, Original = Encoding.UTF8.GetString(_id.WrittenSpan), Raw = block };
            entry.Notes.AddRange(_notes);
            bool IsRemark(string comment) => fuzzy && comment.StartsWith("#|", StringComparison.Ordinal);
            (entry.Comments, entry.Flags) = ([.. _comments.Where(comment => !IsRemark(comment))], [.. _flags]);
            entry.Loaded(new(Encoding.UTF8.GetString(_text.WrittenSpan), fuzzy, Encoding.UTF8.GetString(_previous.WrittenSpan),
                             string.Concat(_comments.Where(IsRemark).Select(comment => comment + "\n"))), rewrite);
            return entry;
        }

        private static bool Unquote(ReadOnlySpan<byte> quoted, ArrayBufferWriter<byte> into)
        {
            if (Trimmed(quoted) is not [(byte)'"', .. var text, (byte)'"']) return false;
            bool unusual = false;
            while (text.IndexOf((byte)'\\') is >= 0 and var at && at + 1 < text.Length)
            {
                byte next = text[at + 1];
                into.Write(text[..at]);
                if (next != 'r') into.Write([next switch { (byte)'n' => (byte)'\n', (byte)'t' => (byte)'\t', _ => next }]);
                unusual |= next is not ((byte)'\\' or (byte)'n' or (byte)'"') || text[..at].Contains((byte)'"');
                text = text[(at + 2)..];
            }
            into.Write(text);
            return unusual || text.Contains((byte)'"');
        }
    }
}
