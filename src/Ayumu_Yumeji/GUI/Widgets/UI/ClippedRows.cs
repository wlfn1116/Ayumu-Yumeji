using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal struct ClippedRows : IDisposable
{
    private readonly ImGuiListClipperPtr _clipper;
    private int _end;

    public ClippedRows(int count, float height, ReadOnlySpan<int> also)
    {
        _clipper = ImGui.ImGuiListClipper();
        _clipper.Begin(count, height);
        foreach (int row in also)
            if (row >= 0) _clipper.IncludeItemByIndex(row);
    }

    public int Current { get; private set; }

    public readonly ClippedRows GetEnumerator() => this;

    public bool MoveNext()
    {
        if (++Current < _end) return true;
        while (_clipper.Step())
        {
            (Current, _end) = (_clipper.DisplayStart, _clipper.DisplayEnd);
            if (Current < _end) return true;
        }
        return false;
    }

    public readonly void Dispose()
    {
        _clipper.End();
        _clipper.Destroy();
    }
}
