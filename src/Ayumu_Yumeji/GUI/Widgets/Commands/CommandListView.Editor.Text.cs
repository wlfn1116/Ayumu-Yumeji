using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private static readonly (int Mode, int Length)[] JsonTexts = [(8, 9), (2, 3)];

    private void TakeJson()
    {
        string[] held = TextPieces.Cut(_editText, [_editArgs.ElementAtOrDefault(8) == 0 ? _editArgs.ElementAtOrDefault(9) : 0, 0]);
        (_editPieces[0], _editPieces[1]) = (held[0], held[1]);
    }

    private IEnumerable<(int Piece, int Length)> Pieces(CommandDef def) =>
        _editCode != Cmd.ProcessJson ? def.Pieces(_editArgs).Select(piece => (piece.Index, piece.Reference))
            : JsonTexts.Index().Where(text => _editArgs[text.Item.Mode] == 0).Select(text => (text.Index, text.Item.Length));

    private void DrawJson(float label)
    {
        if (_editArgs[8] == 0)
        {
            FormLabel("Path text", label);
            ImGui.SetNextItemWidth(_field);
            Input("##path", ref _editPieces[0]);
        }
        if (_editArgs[2] == 0)
        {
            FormLabel("JSON text", label);
            ImGui.SetNextItemWidth(_field);
            InputLongLine("##json", ref _editPieces[1]);
        }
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
            Vector2 size = face ? new Vector2(Em(6f)) : new Vector2(Whole(Em(4.5f)), Em(6f));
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
            if (_graphics.Took(field, out string name, out int picked))
            {
                foreach (var (mode, _) in Array.Find(def.Params, param => param.Index == def.TextIndex && param.Used(_editArgs))?.When ?? [])
                    _editArgs[mode.Index] = mode.Written(_editArgs[mode.Index], 0);
                (_editText, _editArgs[def.TextIndex]) = (name, picked);
            }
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
            SoundButton.Draw(work, "##play", folder, Sound.Of(_editCode, _editArgs, _editText));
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
