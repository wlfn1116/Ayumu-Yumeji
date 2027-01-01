using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal sealed class TreeCursor
{
    private int _focused, _picked, _marked;

    public bool HasKeys { get; private set; }

    public int Row => _focused != 0 && ImGui.GetCurrentContext().NavCursorVisible ? _focused : _picked;

    public void Begin() => (HasKeys, _focused) = (false, 0);

    public void On(int id)
    {
        if (ImGui.IsItemFocused()) _focused = id;
        if (ImGui.IsItemClicked()) _picked = id;
    }

    public void End(int marked)
    {
        HasKeys = ImGui.IsWindowFocused();
        if (_marked != marked) (_marked, _picked) = (marked, marked);
    }
}
