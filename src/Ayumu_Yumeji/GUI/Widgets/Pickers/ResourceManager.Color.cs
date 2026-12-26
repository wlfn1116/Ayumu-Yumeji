using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ResourceManager
{
    private const float Check = 8f;

    private readonly GridCursor _colorCursor = new();

    private void Recolor()
    {
        _shown?.Release();
        var picture = _prepared!.Picture;
        var pixels = new uint[picture.Pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            uint pixel = picture.Pixels[i];
            pixels[i] = pixel >> 24 < 128 || (pixel & 0xFFFFFF) == _transparent ? 0u : pixel | 0xFF000000;
        }
        _shown = new Texture(new Picture(picture.Width, picture.Height, pixels));
    }

    private void DrawColor(Game game, Workspace work, Vector2 grown)
    {
        var picture = _prepared!.Picture;
        var style = ImGui.GetStyle();
        Vector2 view = new Vector2(Em(36f), Em(18f)) + grown;
        float left = ImGui.GetCursorPosX();
        ImGui.BeginChild("##res_color_view", view, ImGuiChildFlags.Borders, ImGuiWindowFlags.HorizontalScrollbar);
        Vector2 size = new(picture.Width * _zoom, picture.Height * _zoom), at = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##res_color_pixels", size, ImGuiButtonFlags.EnableNav);
        var pixel = _colorCursor;
        var io = ImGui.GetIO();
        bool keys = pixel.Update(picture.Width, picture.Height, GridCursor.Shift.Leaves);
        if (keys && io.KeyShift && !io.KeyCtrl && !io.KeyAlt && pixel.Step != (0, 0)) pixel.MoveBy(pixel.Step.X * 8, pixel.Step.Y * 8);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(at, at + size, 0xFFCCCCCC);
        Vector2 from = Vector2.Max(at, ImGui.GetWindowPos()), to = Vector2.Min(at + size, ImGui.GetWindowPos() + ImGui.GetWindowSize());
        for (float y = at.Y + MathF.Floor((from.Y - at.Y) / Check) * Check; y < to.Y; y += Check)
            for (float x = at.X + MathF.Floor((from.X - at.X) / Check) * Check; x < to.X; x += Check)
                if (((int)((x - at.X) / Check) + (int)((y - at.Y) / Check)) % 2 == 1) dl.AddRectFilled(new Vector2(x, y), new Vector2(x + Check, y + Check), 0xFF999999);
        Sampling.Pixel(dl);
        dl.AddImage(_shown!.Ref, at, at + size);
        Sampling.Smooth(dl);
        Vector2 mouse = (io.MousePos - at) / _zoom;
        bool clicked = MouseActivated(), done = pixel.Enter || DoubleClicked();
        if (clicked || pixel.Space || pixel.Enter)
        {
            int x = clicked ? (int)mouse.X : pixel.X, y = clicked ? (int)mouse.Y : pixel.Y;
            if (x >= 0 && y >= 0 && x < picture.Width && y < picture.Height && picture.Pixels[y * picture.Width + x] is var color && color >> 24 >= 128)
            {
                _transparent = color & 0xFFFFFF;
                Recolor();
            }
        }
        if (keys) pixel.Mark(dl, at, new Vector2(_zoom));
        else if (MouseOver()) pixel.Place((int)mouse.X, (int)mouse.Y);
        ImGui.EndChild();

        float wide = Em(7f);
        ImGui.BeginDisabled(_zoom >= 16);
        if (Glyphs.Button("Zoom in", Glyph.ZoomIn, width: wide)) _zoom++;
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(_zoom <= 1);
        if (Glyphs.Button("Zoom out", Glyph.ZoomOut, width: wide)) _zoom--;
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.SetCursorPosX(left + view.X - DialogButton.X * 2f - style.ItemSpacing.X);
        bool accept = Theme.PrimaryButton("OK", DialogButton) || done;
        ImGui.SameLine();
        if (CancelButton())
        {
            _shown?.Release();
            (_prepared, _shown) = (null, null);
        }
        else if (accept)
        {
            ImGui.CloseCurrentPopup();
            Accept(game, work);
        }
        EndGrowing("transparent_colour", grown);
        ImGui.EndPopup();
    }
}
