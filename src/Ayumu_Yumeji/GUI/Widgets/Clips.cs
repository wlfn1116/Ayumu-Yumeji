using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using Hexa.NET.SDL3;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static partial class Clips
{
    private static uint _read = uint.MaxValue;
    private static string? _text;
    private static Clip? _held;
    private static readonly Dictionary<string, (Clip Of, object? Read)> Typed = [];

    public static unsafe T? Held<T>(string kind, Func<Clip, T?> read) where T : class
    {
        uint count = Changes();
        if (count != _read)
        {
            string text = Marshal.PtrToStringUTF8((nint)ImGui.GetClipboardText()) ?? "";
            if (text.Length > 0 || !SDL.HasClipboardText()) _read = count;
            if (text.Length > 0 && text != _text) (_text, _held) = (text, Clip.Of(text));
        }
        if (_held is not { } clip || clip.Kind != kind) return null;
        if (Typed.TryGetValue(kind, out var kept) && ReferenceEquals(kept.Of, clip)) return (T?)kept.Read;
        var typed = read(clip);
        Typed[kind] = (clip, typed);
        return typed;
    }

    public static void Put(Clip clip)
    {
        (_held, _text) = (clip, clip.Text());
        ImGui.SetClipboardText(_text);
    }

    public static partial bool PutPicture(uint[] pixels, int width, int height);

    private static partial uint Changes();
}
