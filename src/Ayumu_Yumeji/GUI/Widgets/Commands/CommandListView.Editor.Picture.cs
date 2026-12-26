using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private readonly PicturePreview _picture = new();

    private void DrawPicture(Game game, CommandDef def, bool is2003, Vector2 rows, float label)
    {
        var (text, args) = Assembled(def);
        var shown = ShownPicture.In(_editList, _editHead, new EventCommand(_editCode, 0, game.Encoding.GetBytes(text), args), game.Encoding, game.Runtime);
        if (shown.Place is not { } place) return;
        var style = ImGui.GetStyle();
        Vector2 under = ImGui.GetCursorPos();
        float left = rows.X + label + _field + Tail(def, is2003) + Em(1f), tall = under.Y - style.ItemSpacing.Y - rows.Y;
        Vector2 size = PicturePreview.SizeIn(new(DialogRoom.X + rows.X - left, MathF.Min(tall, BodySeen)));
        if (size == default) return;
        ImGui.SetCursorPos(new(left, rows.Y + MathF.Min(ImGui.GetScrollY(), tall - size.Y)));
        _picture.Draw(game, shown, place, _editArgs, size);
        ImGui.SetCursorPos(under with { Y = under.Y - style.ItemSpacing.Y });
        ImGui.Dummy(Vector2.Zero);
    }
}
