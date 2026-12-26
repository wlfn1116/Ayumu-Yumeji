namespace Ayumu_Yumeji.GUI;

// ImGui's own undo keeps 99 steps and forgets them all once about 1,000 letters go at the same time.
internal sealed class TextHistory
{
    private readonly List<(int At, string Gone, string Put)> _steps = [];
    private string _text = "";
    private uint _box;
    private int _done;

    public void Start(uint box, string text)
    {
        if (box == _box && text == _text) return;
        Clear();
        (_box, _text) = (box, text);
    }

    public void Clear()
    {
        _steps.Clear();
        (_box, _text, _done) = (0, "", 0);
    }

    public void Add(string text)
    {
        if (text == _text) return;
        int at = _text.AsSpan().CommonPrefixLength(text), most = Math.Min(_text.Length, text.Length) - at, end = 0;
        while (end < most && _text[^(end + 1)] == text[^(end + 1)]) end++;
        _steps.RemoveRange(_done, _steps.Count - _done);
        _steps.Add((at, _text[at..^end], text[at..^end]));
        (_text, _done) = (text, _done + 1);
    }

    public int? Undo(ref string text)
    {
        if (_done == 0) return null;
        var (at, gone, put) = _steps[--_done];
        return Put(out text, at, put.Length, gone);
    }

    public int? Redo(ref string text)
    {
        if (_done == _steps.Count) return null;
        var (at, gone, put) = _steps[_done++];
        return Put(out text, at, gone.Length, put);
    }

    private int Put(out string text, int at, int length, string put)
    {
        text = _text = string.Concat(_text.AsSpan(0, at), put, _text.AsSpan(at + length));
        return at + put.Length;
    }
}
