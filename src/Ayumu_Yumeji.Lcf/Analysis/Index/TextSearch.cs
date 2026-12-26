using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class TextSearch(string query, Encoding encoding)
{
    private char[] _text = new char[256];

    public bool In(ReadOnlySpan<byte> text)
    {
        int most = encoding.GetMaxCharCount(text.Length);
        if (most > _text.Length) _text = new char[most];
        return _text.AsSpan(0, encoding.GetChars(text, _text)).Contains(query, StringComparison.OrdinalIgnoreCase);
    }
}
