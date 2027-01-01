using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    private static int _escapeTaken = -1, _filterTyped = -1;
    private static int _keyboardFrame = -1;
    private static uint _keyboardWas, _keyboardNow, _pressedIn;

    public static int BackOrForward()
    {
        var io = ImGui.GetIO();
        bool alt = io.KeyAlt && !(io.ConfigMacOSXBehaviors && io.WantTextInput);
        int step = (alt && ImGui.IsKeyPressed(ImGuiKey.LeftArrow, false)) || ImGui.IsMouseClicked((ImGuiMouseButton)3) ? -1
                 : (alt && ImGui.IsKeyPressed(ImGuiKey.RightArrow, false)) || ImGui.IsMouseClicked((ImGuiMouseButton)4) ? 1 : 0;
        if (step != 0) ImGuiP.ClearActiveID();
        return step;
    }

    public static bool InputHint(string label, string hint, ref string value, ImGuiInputTextFlags flags = ImGuiInputTextFlags.None)
    {
        value ??= "";
        return ImGui.InputTextWithHint(label, hint, ref value, Room(label, value), flags);
    }

    public const ImGuiFocusedFlags InDialog = ImGuiFocusedFlags.RootAndChildWindows | ImGuiFocusedFlags.NoPopupHierarchy;

    public static bool FilterBox(string label, string hint, ref string value)
    {
        if (ImGui.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.F)) && ImGui.IsWindowFocused(InDialog)) StartTyping(label);
        bool changed = InputHint(label, hint, ref value);
        if (ImGui.IsItemActive()) _filterTyped = ImGui.GetFrameCount();
        return changed;
    }

    public static bool EscapePressed()
    {
        int frame = ImGui.GetFrameCount();
        if (_keyboardFrame != frame) (_keyboardWas, _keyboardNow, _keyboardFrame) = (_keyboardNow, KeyboardRoot(), frame);
        if (_escapeTaken == frame || _filterTyped >= frame - 1 || !ImGui.IsKeyPressed(ImGuiKey.Escape, false) ||
            !ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows | ImGuiFocusedFlags.NoPopupHierarchy) ||
            _keyboardWas != ImGuiP.GetCurrentWindow().RootWindow.ID)
            return false;
        _escapeTaken = frame;
        return true;
    }

    private static uint KeyboardRoot()
    {
        var window = ImGui.GetCurrentContext().NavWindow;
        return window.IsNull ? 0 : window.RootWindow.ID;
    }

    public static void FollowKeyboard() => _pressedIn = KeyboardRoot();

    private static bool PressedHere(ImGuiKey key) => _pressedIn == KeyboardRoot() && ImGui.IsKeyPressed(key, false);

    public static bool SpaceKey() => PressedHere(ImGuiKey.Space);

    public static bool EnterPressed() => ImGui.IsItemDeactivated() && EnterKey();

    public static bool EnterKey() => !ImGui.IsWindowAppearing() && (PressedHere(ImGuiKey.Enter) || PressedHere(ImGuiKey.KeypadEnter));

    public static bool EnterInBox()
    {
        if (!EnterKey()) return false;
        var context = ImGui.GetCurrentContext();
        uint box = context.ActiveIdPreviousFrame;
        return box != 0 && context.ActiveId != box && context.NavId == box && context.InputTextState.ID == box &&
               ImGui.IsWindowFocused(InDialog);
    }

    // ImGui also activates items on Space and Enter. Canvases that act at the mouse position use this instead of IsItemActivated.
    public static bool MouseActivated() =>
        ImGui.IsItemActivated() && ImGui.GetCurrentContext().ActiveIdSource == ImGuiInputSource.Mouse;

    public static bool MouseActive() =>
        ImGui.IsItemActive() && ImGui.GetCurrentContext().ActiveIdSource == ImGuiInputSource.Mouse;

    public static bool MouseOver() => ImGui.IsItemHovered(ImGuiHoveredFlags.NoNavOverride);

    public static bool MouseUsedLast
    {
        get
        {
            var context = ImGui.GetCurrentContext();
            return !context.NavCursorVisible || !context.NavHighlightItemUnderNav;
        }
    }

    public static int UndoPressed()
    {
        var io = ImGui.GetIO();
        return !io.KeyCtrl || io.WantTextInput ? 0 : ImGui.IsKeyPressed(ImGuiKey.Y) ? 1 : !ImGui.IsKeyPressed(ImGuiKey.Z) ? 0 : io.KeyShift ? 1 : -1;
    }

    public static bool CtrlNotAltGr => ImGui.GetIO() is { KeyCtrl: true, KeyAlt: false };

    public static bool SavePressed()
    {
        if (!CtrlNotAltGr || !ImGui.IsKeyPressed(ImGuiKey.S, false) || AnyPopup) return false;
        TakeTyped();
        KeepTypedOnEscape();
        return true;
    }

    public static bool Inside(Vector2 at, Vector2 min, Vector2 max) => at.X >= min.X && at.Y >= min.Y && at.X < max.X && at.Y < max.Y;

    public static bool DoubleClicked() => ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);

    public static bool ItemOpened() => DoubleClicked() || EnterOnItem();

    public static void FocusOnItem()
    {
        ImGui.SetWindowFocus();
        ImGuiP.FocusItem();
    }

    public static bool EnterOnItem() => EnterKey() && !ImGui.GetIO().WantTextInput && KeyboardOnItem();

    public static bool KeyboardOnItem()
    {
        if (ImGui.IsItemFocused()) return true;
        if (ImGui.GetItemID() != 0 || !KeyboardRect(out var on)) return false;
        return Inside((on.Min + on.Max) * 0.5f, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    private static bool KeyboardRect(out ImRect rect)
    {
        rect = default;
        var context = ImGui.GetCurrentContext();
        var window = ImGuiP.GetCurrentWindow();
        if (context.NavId == 0 || context.NavLayer != ImGuiNavLayer.Main || context.NavWindow != window) return false;
        rect = ImGuiP.WindowRectRelToAbs(window, window.NavRectRel[0]);
        return true;
    }

    public static bool EnterOn(string label)
    {
        if (!EnterKey()) return false;
        var context = ImGui.GetCurrentContext();
        uint id = ImGui.GetID(label);
        if (context.NavId != id || ImGui.GetIO().WantTextInput) return false;
        DropPress(context, id);
        return true;
    }

    public static bool CtrlEnterInDialog()
    {
        if (!CtrlNotAltGr || !EnterKey() || !ImGui.IsWindowFocused(InDialog)) return false;
        var context = ImGui.GetCurrentContext();
        DropPress(context, context.NavId);
        return true;
    }

    private static void DropPress(ImGuiContextPtr context, uint id)
    {
        if (context.NavActivateId == id) context.NavActivateId = 0;
        if (context.NavActivatePressedId == id) context.NavActivatePressedId = 0;
        if (context.NavActivateDownId == id) context.NavActivateDownId = 0;
    }

    public static bool MenuKey() =>
        !ImGui.GetIO().WantTextInput &&
        (ImGui.IsKeyPressed(ImGuiKey.Menu, false) || ImGui.IsKeyChordPressed((int)(ImGuiKey.ModShift | ImGuiKey.F10)));

    public static bool MenuKeyOnItem() => MenuKey() && KeyboardOnItem();

    public static bool DeleteOnItem() =>
        ImGui.IsKeyPressed(ImGuiKey.Delete, false) && !ImGui.GetIO().WantTextInput && KeyboardOnItem();
}
