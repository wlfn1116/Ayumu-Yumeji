using System.Runtime.InteropServices;
using Hexa.NET.SDL3;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal static unsafe partial class NativeDialogs
{
    private delegate void Asker(SDLDialogFileCallback answer, SDLWindowPtr window, SDLDialogFileFilterPtr filters, int count, byte* start);

    private static partial bool AskFolder(string? initial, out string path) =>
        Ask([], Start(initial), (answer, window, _, _, start) => SDL.ShowOpenFolderDialog(answer, null, window, start, false), out path, out _);

    private static partial bool AskFile(string? initial, (string Name, string Spec)[] types, out string path) =>
        Ask(types, File.Exists(initial) ? initial : Start(initial),
            (answer, window, filters, count, start) => SDL.ShowOpenFileDialog(answer, null, window, filters, count, start, false), out path, out _);

    private static partial bool AskSave(string? folder, string name, (string Name, string Spec)[] types, string extension, out string path, out int type)
    {
        bool picked = Ask(types, Start(folder) is { } start ? start + name : name,
                          (answer, window, filters, count, at) => SDL.ShowSaveFileDialog(answer, null, window, filters, count, at), out path, out type);
        type = Math.Clamp(type, 0, types.Length - 1);
        if (!picked) return false;
        string typed = Path.GetExtension(path).TrimStart('.');
        int named = typed.Length == 0 ? -1 : Array.FindIndex(types, one => Extensions(one.Spec).Contains(typed, StringComparer.OrdinalIgnoreCase));
        if (named >= 0) type = named;
        else if (typed.Length == 0 && (extension.Length > 0 ? extension : Extensions(types[type].Spec).FirstOrDefault()) is { } added)
        {
            path += "." + added;
            if (File.Exists(path)) return AskSave(Path.GetDirectoryName(path), Path.GetFileName(path), types, extension, out path, out type);
        }
        return true;
    }

    public static partial void ShowError(string text) =>
        SDL.ShowSimpleMessageBox((uint)SDLMessageBoxFlags.Error, AppInfo.Name, text, SDL.GetKeyboardFocus());

    private static string? Start(string? initial)
    {
        string? folder = string.IsNullOrWhiteSpace(initial) ? null : Directory.Exists(initial) ? initial : Path.GetDirectoryName(initial);
        return Directory.Exists(folder) ? Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar : null;
    }

    private static string[] Extensions(string spec) =>
        [.. spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(part => part.TrimStart('*').TrimStart('.')).Where(part => part is not ("" or "*"))];

    private static bool Ask((string Name, string Spec)[] types, string? start, Asker show, out string path, out int type)
    {
        string? picked = null, failed = null;
        int chosen = 0;
        using var answered = new ManualResetEventSlim();
        SDLDialogFileCallback answer = (_, files, filter) =>
        {
            if (files == null) failed = SDL.GetErrorS();
            else picked = Marshal.PtrToStringUTF8((nint)(*files));
            chosen = filter;
            answered.Set();
        };
        var held = new List<nint>();
        byte* Held(string text)
        {
            held.Add(Marshal.StringToCoTaskMemUTF8(text));
            return (byte*)held[^1];
        }
        var filters = (SDLDialogFileFilter*)NativeMemory.Alloc((nuint)Math.Max(1, types.Length), (nuint)sizeof(SDLDialogFileFilter));
        for (int i = 0; i < types.Length; i++)
            filters[i] = new SDLDialogFileFilter(Held(types[i].Name), Held(Extensions(types[i].Spec) is { Length: > 0 } some ? string.Join(';', some) : "*"));
        show(answer, SDL.GetKeyboardFocus(), filters, types.Length, start == null ? null : Held(start));
        while (!answered.Wait(8))
        {
            SDL.PumpEvents();
            foreach (var kind in (ReadOnlySpan<SDLEventType>)[SDLEventType.KeyDown, SDLEventType.TextInput, SDLEventType.MouseButtonDown, SDLEventType.MouseWheel])
                SDL.FlushEvent((uint)kind);
        }
        GC.KeepAlive(answer);
        NativeMemory.Free(filters);
        foreach (nint text in held) Marshal.FreeCoTaskMem(text);
        if (failed != null)
            Logger.Current.LogError($"Could not open the file window: {failed}." +
                                                (OperatingSystem.IsLinux() ? " It needs a desktop portal (xdg-desktop-portal) or zenity." : ""));
        (path, type) = (picked ?? "", chosen);
        return path.Length > 0;
    }
}
