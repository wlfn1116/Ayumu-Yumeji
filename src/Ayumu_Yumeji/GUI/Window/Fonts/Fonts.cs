using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal static unsafe class Fonts
{
    private const float Size = 17f;

    private static readonly nint LinkTip = Marshal.StringToCoTaskMemUTF8("%s"), CopyLink = Marshal.StringToCoTaskMemUTF8("Copy link###CopyLink");

    private static void LinkWords()
    {
        Span<ImGuiLocEntry> words =
        [
            new() { Key = ImGuiLocKey.OpenLinkS, Text = (byte*)LinkTip },
            new() { Key = ImGuiLocKey.CopyLink, Text = (byte*)CopyLink },
        ];
        ImGuiP.LocalizeRegisterEntries(in words[0], words.Length);
    }

    public static void Setup(ImGuiIOPtr io, Logger log)
    {
        LinkWords();
        var (found, latin) = (SystemFonts.Text(), SystemFonts.Latin());
        ImFontPtr font = default;
        if (found is { } chosen)
        {
            var main = ImGui.ImFontConfig();
            main.FontNo = (uint)chosen.Index;
            if (latin != null && latin != found)
            {
                const uint backslash = 0x5C, degree = 0xB0;
                // Japanese fonts draw the backslash as a yen sign and the degree sign at full width, so the Latin font supplies both.
                // ImGui keeps this pointer, so it is never freed.
                uint* left = (uint*)NativeMemory.Alloc(5, sizeof(uint));
                left[0] = left[1] = backslash;
                left[2] = left[3] = degree;
                left[4] = 0;
                main.GlyphExcludeRanges = left;
            }
            font = io.Fonts.AddFontFromFileTTF(chosen.Path, Size, main);
            ImGui.Destroy(main);
        }
        if (font.IsNull)
        {
            io.Fonts.AddFontDefault();
            log.LogWarning(found == null
                ? "No CJK system font found; Japanese text and special symbols may not display."
                : $"Could not read {found?.Path}; Japanese text and special symbols may not display.");
            return;
        }

        var merged = ImGui.ImFontConfig();
        merged.MergeMode = true;
        foreach (var fallback in SystemFonts.Fallbacks().Prepend(latin ?? found.GetValueOrDefault()).Distinct())
        {
            if (fallback == found) continue;
            merged.FontNo = (uint)fallback.Index;
            io.Fonts.AddFontFromFileTTF(fallback.Path, Size, merged);
        }
        ImGui.Destroy(merged);
        var icons = ImGui.ImFontConfig();
        icons.MergeMode = true;
        icons.PixelSnapH = true;
        icons.OversampleH = 1;
        Glyphs.Available = Glyphs.Drawn || SystemFonts.Icons() is { } drawn && io.Fonts.AddFontFromFileTTF(drawn.Path, Size * Glyphs.Scale, icons) != null;
        ImGui.Destroy(icons);
        font.AddRemapChar(0xFE0E, 0x200B);
        font.AddRemapChar(0xFE0F, 0x200B);
        (font.EllipsisChar, font.EllipsisAutoBake) = (0x85, true);
        SetupFixed(io);
    }

    public static ImFontPtr Fixed { get; private set; }

    private static void SetupFixed(ImGuiIOPtr io)
    {
        if (SystemFonts.Fixed() is not { } gothic) return;
        var latin = SystemFonts.FixedLatin();
        var main = ImGui.ImFontConfig();
        main.FontNo = (uint)gothic.Index;
        if (latin != null)
        {
            // MS Gothic draws the backslash as a yen sign, which breaks message control codes, so Consolas supplies it.
            // ImGui keeps this pointer, so it is never freed.
            uint* left = (uint*)NativeMemory.Alloc(3, sizeof(uint));
            left[0] = left[1] = 0x5C;
            left[2] = 0;
            main.GlyphExcludeRanges = left;
        }
        ImFontPtr font = io.Fonts.AddFontFromFileTTF(gothic.Path, Size, main);
        ImGui.Destroy(main);
        if (font.IsNull) return;
        if (latin is { } supplied)
        {
            var merged = ImGui.ImFontConfig();
            merged.MergeMode = true;
            merged.GlyphMinAdvanceX = merged.GlyphMaxAdvanceX = Size * 0.5f;
            merged.PixelSnapH = true;
            io.Fonts.AddFontFromFileTTF(supplied.Path, Size, merged);
            ImGui.Destroy(merged);
        }
        Fixed = font;
    }
}
