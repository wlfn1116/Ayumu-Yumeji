using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static unsafe class Credits
{
    private const int Width = 320, ScreenHeight = 240, Margin = 8, LineHeight = 18, LinesInPicture = 26;
    private const float Size = 16f, PixelsPerSecond = 30f;

    private static ImFontBakedPtr Font => ImGui.GetFont().GetFontBaked(Size, 1f);

    private static IEnumerable<uint> Letters(string line) => line.EnumerateRunes().Select(rune => (uint)rune.Value);

    private static float Measure(string line)
    {
        var font = Font;
        return Letters(line).Sum(letter => font.FindGlyph(letter)->AdvanceX);
    }

    private static int Fitting(string text)
    {
        var font = Font;
        float width = 0f;
        int fits = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            width += font.FindGlyph((uint)rune.Value)->AdvanceX;
            if (width > Width - Margin * 2) return Math.Max(1, fits);
            fits += rune.Utf16SequenceLength;
        }
        return text.Length;
    }

    private static List<string> Lines(string text)
    {
        var lines = new List<string>();
        foreach (string typed in text.ReplaceLineEndings("\n").TrimEnd().Split('\n'))
        {
            string rest = typed.TrimEnd();
            while (Fitting(rest) is var fits && fits < rest.Length)
            {
                (string line, rest) = Words.Broken(rest, fits);
                lines.Add(line);
            }
            lines.Add(rest);
        }
        return lines;
    }

    public static void Preview(string text, Vector2 size)
    {
        Vector2 at = GameArt.Box("##credits_preview", size);
        if (string.IsNullOrWhiteSpace(text)) return;
        var lines = Lines(text);
        float scale = size.Y / ScreenHeight, middle = at.X + size.X * 0.5f;
        float rolled = (float)(ImGui.GetTime() * PixelsPerSecond % (lines.Count * LineHeight + ScreenHeight));
        var dl = ImGui.GetWindowDrawList();
        GameArt.ClipInside(dl, at, size);
        foreach (var (i, line) in lines.Index())
        {
            float y = ScreenHeight - rolled + i * LineHeight;
            if (y > -LineHeight && y < ScreenHeight) dl.AddText(ImGui.GetFont(), Size * scale, new Vector2(middle - Measure(line) * 0.5f * scale, at.Y + y * scale), Rgba(255, 255, 255, 255), line);
        }
        dl.PopClipRect();
    }

    private static ResourceFolder FolderOf(Game game) => Resources.FoldersOf(game.Database.Is2003).First(folder => folder.Name == "Picture");

    public static List<CreditsPicture> Pictures(Game game, string text)
    {
        var pictures = new List<CreditsPicture>();
        if (string.IsNullOrWhiteSpace(text)) return pictures;
        var folder = FolderOf(game);
        int number = 1;
        foreach (string[] lines in Lines(text).Chunk(LinesInPicture))
        {
            string name;
            do name = number == 1 ? "Credits" : $"Credits {number}";
            while (number++ > 0 && Resources.Existing(game, folder, name).Count > 0);
            pictures.Add(new CreditsPicture(name, lines.Length * LineHeight));
        }
        return pictures;
    }

    public static void With(Workspace work, Game game, string text, List<CreditsPicture> pictures, Action make)
    {
        var folder = FolderOf(game);
        var saved = new List<string>();
        try
        {
            foreach (var (picture, lines) in pictures.Zip(Lines(text).Chunk(LinesInPicture)))
            {
                Resources.ImportPicture(game, folder, picture.Name, Picture(lines, picture.Height), xyz: false, replace: false, work.Settings.SaveBackups, work.Settings.KeepDeleted);
                saved.Add(picture.Name);
            }
            make();
        }
        catch
        {
            foreach (string path in saved.SelectMany(name => Resources.Existing(game, folder, name)))
                try { Resources.Delete(game, path, keepDeleted: false); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        if (saved.Count > 0) work.Log.Log($"Saved the credits in the Picture folder: {string.Join(", ", saved.Select(name => $"{name}.png"))}.");
    }

    private static byte[] Picture(string[] lines, int height)
    {
        var pixels = new byte[Width * height];
        foreach (var (i, line) in lines.Index())
        {
            float x = MathF.Round((Width - Measure(line)) * 0.5f);
            foreach (uint letter in Letters(line)) x += Draw(pixels, letter, (int)MathF.Round(x), i * LineHeight + (LineHeight - (int)Size) / 2, height);
        }
        var grays = new byte[256 * 3];
        for (int i = 0; i < grays.Length; i++) grays[i] = (byte)(i / 3);
        return PngWriter.EncodeIndexed(pixels, grays, Width, height);
    }

    private static float Draw(byte[] pixels, uint letter, int left, int top, int height)
    {
        var glyph = Font.FindGlyph(letter);
        if (glyph->Visible == 0) return glyph->AdvanceX;
        var atlas = ImGui.GetIO().Fonts.TexData;
        float u = glyph->U0 * atlas.Width, v = glyph->V0 * atlas.Height;
        float across = (glyph->U1 - glyph->U0) * atlas.Width / (glyph->X1 - glyph->X0), down = (glyph->V1 - glyph->V0) * atlas.Height / (glyph->Y1 - glyph->Y0);
        for (int y = (int)MathF.Floor(glyph->Y0); y < glyph->Y1; y++)
            for (int x = (int)MathF.Floor(glyph->X0); x < glyph->X1; x++)
            {
                if ((uint)(left + x) >= Width || (uint)(top + y) >= (uint)height) continue;
                ref byte pixel = ref pixels[(top + y) * Width + left + x];
                pixel = Math.Max(pixel, Shade(atlas, u + (x + 0.5f - glyph->X0) * across - 0.5f, v + (y + 0.5f - glyph->Y0) * down - 0.5f));
            }
        return glyph->AdvanceX;
    }

    private static byte Shade(ImTextureDataPtr atlas, float x, float y)
    {
        int left = (int)MathF.Floor(x), top = (int)MathF.Floor(y);
        float right = x - left, below = y - top;
        float At(int column, int row) => column < 0 || row < 0 || column >= atlas.Width || row >= atlas.Height ? 0f : ((byte*)atlas.GetPixelsAt(column, row))[atlas.BytesPerPixel - 1];
        return (byte)MathF.Round((At(left, top) * (1f - right) + At(left + 1, top) * right) * (1f - below) + (At(left, top + 1) * (1f - right) + At(left + 1, top + 1) * right) * below);
    }
}
