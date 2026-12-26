using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private void Keys(Workspace work, int mapId, bool stepped)
    {
        var io = ImGui.GetIO();
        bool picked = _picked >= 0 && _picked < _commands.Length, enter = !stepped && EnterKey();
        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.A, false)) ChooseAll();
        else if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.C, false)) CopyChosen(work);
        else if (MenuKey() && picked) (_menuLine, _openMenu) = (_picked, true);
        else if (!Editable)
        {
            if (enter && picked && Follows(_commands[_picked])) Follow(_commands[_picked], work, mapId);
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Delete, false)) DeleteChosen();
        else if (io.KeyCtrl && !_locked && ImGui.IsKeyPressed(ImGuiKey.H, false) && Tops().Count > 0) _openReplace = true;
        else if (io.KeyCtrl && !_locked && ImGui.IsKeyPressed(ImGuiKey.X, false))
        {
            CopyChosen(work);
            DeleteChosen();
        }
        else if (!picked) return;
        else if (ImGui.IsKeyPressed(ImGuiKey.Insert, false)) AskAdd(_picked);
        else if (enter)
        {
            if (CommandEdit.Movable(_commands, _picked)) BeginEdit(work, _picked);
            else AskAdd(_picked);
        }
        else if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.V, false)) Paste(work, _picked);
    }

    private void CopyChosen(Workspace work)
    {
        var tops = Tops();
        if (tops.Count == 0 || work.Game is not { } game) return;
        var block = new List<EventCommand>();
        foreach (int head in tops) block.AddRange(CommandEdit.Whole(_commands, head));
        Clips.Put(CommandClip.Copy(game, block, _text?.Encoding ?? game.Encoding));
    }

    private static CommandClip? Copied => Clips.Held(CommandClip.Kind, CommandClip.Of);

    private void DeleteChosen()
    {
        var tops = Tops();
        if (tops.Count == 0 || Changed == null || _locked) return;
        var list = _commands;
        for (int i = tops.Count - 1; i >= 0; i--) list = CommandEdit.Remove(list, tops[i]);
        (_picked, _takeKeys) = (Math.Min(tops[0], list.Length - 1), true);
        Changed(list);
    }

    private void Paste(Workspace work, int line)
    {
        if (Changed == null || _locked || line < 0 || line >= _commands.Length || work.Game is not { } game || Copied is not { } clip) return;
        if (work.Unpacked(game, "commands", clip.For, out var lost, out var lacks) is not { } pasted) return;
        (_picked, _takeKeys) = (CommandEdit.InsertPoint(_commands, line) + pasted.Length, true);
        Changed(CommandEdit.Insert(_commands, line, pasted));
        work.LogPasted("commands", lost, lacks);
    }

    private static void Follow(EventCommand c, Workspace work, int mapId)
    {
        if (c.PartyTarget is { } to)
        {
            work.OpenMap(new MapTarget(to.Map, to.X, to.Y));
        }
        else if (c.Code == Cmd.CallEvent && c.Arg(0) == 0)
        {
            work.OpenRecord(DbSections.CommonEvents, c.Arg(1));
        }
        else if (c.Code == Cmd.CallEvent && c.Arg(0) == 1 && mapId != 0 && c.Arg(1) <= MapEvent.MostId)
        {
            work.OpenMap(new MapTarget(mapId, -1, -1, c.Arg(1)));
        }
    }

    private void DrawMenu(Workspace work, int mapId)
    {
        OpenAsked("##command_menu", ref _openMenu);
        if (!ImGui.BeginPopup("##command_menu")) return;
        if (_menuLine >= 0 && _menuLine < _commands.Length)
        {
            var c = _commands[_menuLine];
            bool movable = CommandEdit.Movable(_commands, _menuLine), any = Tops().Count > 0;
            if (Editable)
            {
                if (MenuItem("Edit...", "Enter", false, movable)) BeginEdit(work, _menuLine);
                if (MenuItem("Add command above...", "Ins", false, !_locked)) AskAdd(_menuLine);
                if (MenuItem("Cut", "Ctrl+X", false, any && !_locked))
                {
                    CopyChosen(work);
                    DeleteChosen();
                }
                if (MenuItem("Copy", "Ctrl+C", false, any)) CopyChosen(work);
                if (MenuItem("Paste above", "Ctrl+V", false, Copied != null && !_locked)) Paste(work, _menuLine);
                if (MenuItem("Delete", "Del", false, any && !_locked)) DeleteChosen();
                if (MenuItem("Replace...", "Ctrl+H", false, any && !_locked)) _openReplace = true;
                ImGui.Separator();
            }
            else
            {
                if (MenuItem("Copy", "Ctrl+C", false, any)) CopyChosen(work);
                ImGui.Separator();
            }
            if (ImGui.MenuItem("Copy line as text")) ImGui.SetClipboardText(_lines[_menuLine]);
            if (ImGui.MenuItem("Copy all lines as text"))
                ImGui.SetClipboardText(string.Join("\n", _commands.Select((cmd, i) => new string(' ', cmd.DepthAt(i) * 2) + _lines[i])));
            if (Follows(c) && ImGui.MenuItem("Follow")) Follow(c, work, mapId);
            int sw = c.Code == Cmd.Switch && c.Arg(0) == 0 ? c.Arg(1) : c.Code == Cmd.Branch && c.Arg(0) == 0 ? c.Arg(1) : 0;
            int variable = c.Code == Cmd.Variable && c.Arg(0) == 0 ? c.Arg(1) : c.Code == Cmd.Branch && c.Arg(0) == 1 ? c.Arg(1) : 0;
            if (sw > 0 && ImGui.MenuItem($"Show uses of switch {sw:0000}"))
            {
                work.OpenRecord(DbSections.Switches, sw);
            }
            if (variable > 0 && ImGui.MenuItem($"Show uses of variable {variable:0000}"))
            {
                work.OpenRecord(DbSections.Variables, variable);
            }
        }
        ImGui.EndPopup();
    }
}
