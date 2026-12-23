using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private void DrawJson(float label)
    {
        bool pathText = _editArgs[8] == 0, jsonText = _editArgs[2] == 0;
        string[] parts = TextPieces.Cut(_editText, [pathText ? _editArgs[9] : 0, 0]);
        string path = parts[0], json = jsonText ? parts[1] : "";
        bool typed = false;
        if (pathText)
        {
            FormLabel("Path text", label);
            ImGui.SetNextItemWidth(_field);
            typed |= Input("##path", ref path);
        }
        if (jsonText)
        {
            FormLabel("JSON text", label);
            ImGui.SetNextItemWidth(_field);
            typed |= Input("##json", ref json, more: LongText);
        }
        if (!typed) return;
        _editText = path + json;
        if (pathText) _editArgs[9] = TextPieces.Length(path);
        if (jsonText) _editArgs[3] = TextPieces.Length(json);
    }

    private void DrawText(Game game, Workspace work, CommandDef def, float label, ref bool focus)
    {
        if (_editCode == Cmd.ProcessJson)
        {
            DrawJson(label);
            return;
        }
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X;
        FormLabel(def.TextLabel, label);
        string folder = def.FolderFor(_editArgs);
        if (def.TextIndex >= 0 && !Resources.IsSound(folder))
        {
            bool face = folder == "FaceSet";
            uint field = ImGui.GetID("##graphic");
            Vector2 size = face ? new Vector2(Em(6f)) : new Vector2(Em(4.5f), Em(6f));
            Vector2 at = GameArt.Box("##graphic", size);
            bool ask = DoubleClicked();
            int index = _editArgs[def.TextIndex];
            if (_editText.Length > 0 && work.Previews.Get(game, folder, _editText) is { } sheet)
                GameArt.Fit(ImGui.GetWindowDrawList(), GameArt.Frame(sheet, face ? GraphicKind.Face : GraphicKind.Character, index, ImGui.GetTime()), at + Vector2.One, size - new Vector2(2f));
            ImGui.SameLine(0, inner);
            ImGui.BeginGroup();
            ImGui.AlignTextToFramePadding();
            string? note = face ? null : work.Previews.CharSetNote(game, _editText);
            BeginNote(note);
            ImGui.TextUnformatted(_editText.Length == 0 ? Words.None : _editText);
            EndNote(note);
            ask |= ImGui.Button("Set...");
            ImGui.EndGroup();
            if (ask) _graphics.Ask(field, def.TextLabel, folder, _editText, index, face ? GraphicKind.Face : GraphicKind.Character);
            if (_graphics.Took(field, out string name, out int picked)) (_editText, _editArgs[def.TextIndex]) = (name, picked);
            return;
        }
        if (focus)
        {
            ImGui.SetKeyboardFocusHere();
            focus = false;
        }
        if (def.Lines)
        {
            if (_editCode == Cmd.ShowMessage) DrawMessage();
            else InputLines("##text", ref _editText, new Vector2(_field, LinesTall(8)));
        }
        else if (folder.Length > 0)
        {
            bool audio = folder is "Music" or "Sound";
            ImGui.SetNextItemWidth(_field);
            NamePicker.File("##text", ref _editText, work, folder, audio ? Words.Silence : Words.None);
            if (!audio) return;
            ImGui.SameLine(0, inner);
            int at = _editCode switch { Cmd.PlayBgm => 1, Cmd.SystemBgm => 2, Cmd.SystemSe => 1, Cmd.AddMoveRoute => 2, _ => 0 };
            int Number(int index, int fallback) => index < _editArgs.Count ? _editArgs[index] : fallback;
            SoundButton.Draw(work, "##play", folder, _editText, Number(at, 100), Number(at + 1, 100), Number(at + 2, 50));
        }
        else
        {
            ImGui.SetNextItemWidth(_field);
            Input("##text", ref _editText);
        }
    }

    private void DrawMessage()
    {
        var guides = TextGuides.Begin(_editText, TextGuides.Message);
        InputLines("##text", ref _editText, new Vector2(_field, LinesTall(4)));
        guides.End("##text");
    }
}
