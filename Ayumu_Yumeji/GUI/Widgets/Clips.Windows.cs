using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.GUI;

internal static partial class Clips
{
    private static partial uint Changes() => GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();
}
