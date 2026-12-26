using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    private static (int Frame, Action<bool> Take)? _typed;

    public static void StartTyping(string label)
    {
        ImGuiP.ActivateItemByID(ImGui.GetID(label));
        ImGui.GetCurrentContext().NavNextActivateFlags = ImGuiActivateFlags.PreferInput;
    }

    // ImGui puts what was typed in a box into whatever that box shows next.
    public static void StopTyping()
    {
        var context = ImGui.GetCurrentContext();
        uint active = context.ActiveId;
        if (active != 0 && active == context.InputTextState.ID &&
            ImGuiP.IsWindowChildOf(context.ActiveIdWindow, ImGuiP.GetCurrentWindow(), popupHierarchy: false, dockHierarchy: false)) ImGuiP.ClearActiveID();
        context.InputTextDeactivatedState.ID = 0;
        LongHistory.Clear();
    }

    public static void TypeInto<T>(ref T shown, T now) where T : struct, IEquatable<T>
    {
        if (shown.Equals(now)) return;
        shown = now;
        StopTyping();
    }

    // ImGui keeps the last number of a box that was emptied. A box that starts from its own number each time gets that one back.
    public static bool WasTyping(string label) => ImGui.GetCurrentContext().ActiveIdPreviousFrame == ImGui.GetID(label);

    public static bool Editing => ImGui.IsAnyItemActive() && ImGui.GetCurrentContext().ActiveIdHasBeenEditedBefore;

    public static bool TypedIn(out bool left)
    {
        left = ImGui.IsItemDeactivatedAfterEdit();
        return left || (ImGui.IsItemActive() && Editing);
    }

    public static void WhenLeft(bool left, Action<bool> take)
    {
        _typed = left ? null : (ImGui.GetFrameCount(), take);
        if (left) take(false);
    }

    public static unsafe void KeepTypedOnEscape()
    {
        var context = ImGui.GetCurrentContext();
        ref var box = ref context.InputTextState;
        if (context.ActiveId == 0 || context.ActiveId != box.ID || box.Flags.HasFlag(ImGuiInputTextFlags.ReadOnly)) return;
        int size = box.TextLen + 1;
        box.TextToRevertTo.Resize(size);
        new Span<byte>(box.TextA.Data, size).CopyTo(new Span<byte>(box.TextToRevertTo.Data, size));
    }

    public static void TakeTyped(bool all = true)
    {
        if (_typed is not { } typed || (!all && typed.Frame >= ImGui.GetFrameCount() - 1)) return;
        _typed = null;
        typed.Take(true);
    }
}
