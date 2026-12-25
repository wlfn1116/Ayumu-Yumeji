using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Hexa.NET.SDL3;

namespace Ayumu_Yumeji.GUI;

// SDL lets Windows shut down or sign out without telling the program.
[SupportedOSPlatform("windows")]
internal static unsafe partial class SessionEnd
{
    private const int WindowProcedure = -4;
    private const uint WmQueryEndSession = 0x0011, WmEndSession = 0x0016;

    private static Func<bool> _unsaved = static () => false;
    private static nint _next;

    public static void Watch(SDLWindowPtr window, Func<bool> unsaved)
    {
        nint handle = (nint)SDL.GetPointerProperty(SDL.GetWindowProperties(window), SDL.SDL_PROP_WINDOW_WIN32_HWND_POINTER, null);
        if (handle == 0) return;
        _unsaved = unsaved;
        _next = SetWindowLongPtrW(handle, WindowProcedure, (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Answer);
    }

    [UnmanagedCallersOnly]
    private static nint Answer(nint window, uint message, nint wParam, nint lParam)
    {
        if (message == WmQueryEndSession && _unsaved())
        {
            ShutdownBlockReasonCreate(window, "There are unsaved changes.");
            var quit = new SDLEvent { Type = (uint)SDLEventType.Quit };
            SDL.PushEvent(&quit);
            return 0;
        }
        if (message is WmQueryEndSession or WmEndSession) ShutdownBlockReasonDestroy(window);
        return CallWindowProcW(_next, window, message, wParam, lParam);
    }

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowLongPtrW(nint window, int index, nint value);

    [LibraryImport("user32.dll")]
    private static partial nint CallWindowProcW(nint procedure, nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShutdownBlockReasonCreate(nint window, string reason);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShutdownBlockReasonDestroy(nint window);
}
