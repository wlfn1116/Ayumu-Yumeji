using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class RouteEditor
{
    private int _picked = -1;
    private int _cursor = -1;
    private bool _reveal;
    private readonly GraphicPicker _graphics = new();

    private static readonly int[][] Columns =
    [
        [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 28, 29],
        [12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 30, 31],
        [24, 25, 26, 27, 36, 37, 38, 39, 40, 41, 32, 33, 34, 35],
    ];

    public void Reset() => (_picked, _cursor) = (-1, -1);

    private static string StepText(MoveStep step, Workspace work) => step.Code switch
    {
        MoveStep.SwitchOn or MoveStep.SwitchOff => $"{MoveRoute.StepName(step.Code)}: {work.Text!.Switch(step.A)}",
        MoveStep.ChangeGraphic => $"{MoveRoute.StepName(step.Code)}: {(step.Text.Length == 0 ? Words.None : step.Text)}",
        MoveStep.PlaySound => $"{MoveRoute.StepName(step.Code)}: {step.Text}",
        _ => MoveRoute.StepName(step.Code),
    };

    private static float ListWidth => Em(19f);

    public static float Width =>
        ListWidth + ImGui.GetStyle().ItemSpacing.X + (ButtonColumn() + InnerGap) * Columns.Length - InnerGap;

    private static float ButtonColumn()
    {
        float width = 0f;
        foreach (int[] column in Columns)
            foreach (int code in column) width = MathF.Max(width, ButtonWidth(MoveRoute.StepName(code)));
        return MathF.Ceiling(width + Em(0.6f));
    }

    public bool Draw(string id, List<MoveStep> steps, Game game, Workspace work, ref bool repeats, ref bool skips, Vector2 grown = default)
    {
        bool locked = work.ReadOnly;
        float spacing = ImGui.GetStyle().ItemSpacing.Y, listWidth = ListWidth + grown.X, row = ImGui.GetFrameHeight() + spacing;
        ImGui.PushID(id);
        if (_picked >= steps.Count) _picked = steps.Count - 1;

        ImGui.BeginGroup();
        bool delete = DrawSteps(steps, work, new Vector2(listWidth, row * 11f - spacing + grown.Y));
        bool changed = DrawStepButtons(steps, delete && !locked, listWidth, locked);
        Vector2 carried = ImGui.GetCursorPos();
        if (Picks(steps)) changed |= DrawCarried(steps, game, work, listWidth, row, locked);
        ImGui.SetCursorPos(carried);
        ImGui.Dummy(new Vector2(listWidth, row * 4f - spacing));
        ImGui.EndGroup();

        ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.BeginDisabled(locked);
        changed |= DrawNewSteps(steps);
        changed |= ImGui.Checkbox("Repeat action", ref repeats);
        changed |= ImGui.Checkbox("Skip if cannot move", ref skips);
        ImGui.EndDisabled();
        ImGui.EndGroup();

        _graphics.Draw(game, work);
        ImGui.PopID();
        return changed;
    }

    private bool Picks(List<MoveStep> steps) => _picked >= 0 && _picked < steps.Count;

    private bool DrawSteps(List<MoveStep> steps, Workspace work, Vector2 size)
    {
        ImGui.BeginChild("##steps", size, ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        foreach (int i in VisibleRows(steps.Count, ImGui.GetTextLineHeightWithSpacing(), _reveal ? _picked : -1))
        {
            ImGui.PushID(i);
            if (ImGui.Selectable("##step", i == _picked, ImGuiSelectableFlags.AllowOverlap) || (ImGui.IsItemFocused() && _cursor != i))
                (_picked, _cursor) = (i, i);
            if (_reveal && i == _picked) ImGui.SetScrollHereY(1f);
            ImGui.SameLine(0, 0);
            TextFitted(StepText(steps[i], work));
            ImGui.PopID();
        }
        _reveal = false;
        bool delete = ImGui.IsWindowFocused() && !ImGui.GetIO().WantTextInput && ImGui.IsKeyPressed(ImGuiKey.Delete, false);
        ImGui.EndChild();
        return delete;
    }

    private bool DrawStepButtons(List<MoveStep> steps, bool delete, float width, bool locked)
    {
        bool changed = false, any = Picks(steps);
        ImGui.BeginDisabled(!any || locked);
        delete |= ImGui.Button("Delete");
        ImGui.EndDisabled();
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(steps.Count == 0 || locked);
        if (ImGui.Button("Delete all"))
        {
            steps.Clear();
            (_picked, changed) = (-1, true);
        }
        ImGui.EndDisabled();
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(InnerGap, width - ButtonWidth("Delete") - ButtonWidth("Delete all") - ButtonWidth("Up") - ButtonWidth("Down") - InnerGap * 2f));
        ImGui.BeginDisabled(!any || _picked <= 0 || locked);
        bool up = ImGui.Button("Up");
        ImGui.EndDisabled();
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(!any || _picked >= steps.Count - 1 || locked);
        bool down = ImGui.Button("Down");
        ImGui.EndDisabled();
        any = Picks(steps);
        if (any && delete)
        {
            steps.RemoveAt(_picked);
            if (_picked >= steps.Count) _picked = steps.Count - 1;
            changed = true;
        }
        else if (any && (up || down))
        {
            int to = _picked + (up ? -1 : 1);
            if (to >= 0 && to < steps.Count)
            {
                (steps[_picked], steps[to]) = (steps[to], steps[_picked]);
                (_picked, _reveal, changed) = (to, true, true);
            }
        }
        return changed;
    }

    private bool DrawNewSteps(List<MoveStep> steps)
    {
        bool added = false;
        float button = ButtonColumn();
        for (int line = 0; line < Columns[0].Length; line++)
            for (int column = 0; column < Columns.Length; column++)
            {
                if (column > 0) ImGui.SameLine(0, InnerGap);
                int code = Columns[column][line];
                if (!ImGui.Button(MoveRoute.StepName(code), new Vector2(button, 0f))) continue;
                int at = Picks(steps) ? _picked + 1 : steps.Count;
                steps.Insert(at, MoveStep.New(code));
                (_picked, _reveal, added) = (at, true, true);
            }
        return added;
    }

    private bool DrawCarried(List<MoveStep> steps, Game game, Workspace work, float width, float row, bool locked)
    {
        var step = steps[_picked];
        var to = step;
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X;

        if (step.HasSwitch)
        {
            int number = step.A;
            ImGui.BeginDisabled(locked);
            if (NamePicker.Number("##switch", ref number, work.Records(DbSections.Switches), width - NumberWidth - inner)) to = to with { A = number };
            ImGui.EndDisabled();
        }
        else if (step.Code == MoveStep.ChangeGraphic)
        {
            uint field = ImGui.GetID("##graphic");
            Vector2 size = new(row * 4f - style.ItemSpacing.Y);
            Vector2 at = GameArt.Box("##graphic", size);
            bool ask = !locked && DoubleClicked();
            if (work.Previews.Get(game, "CharSet", step.Text) is { } sheet)
                GameArt.Fit(ImGui.GetWindowDrawList(), GameArt.Frame(sheet, GraphicKind.Character, step.A, ImGui.GetTime()), at + Vector2.One, size - new Vector2(2f));
            ImGui.SameLine(0, inner);
            ImGui.BeginGroup();
            ImGui.AlignTextToFramePadding();
            string? note = work.Previews.CharSetNote(game, step.Text);
            BeginNote(note);
            TextFitted(step.Text.Length == 0 ? Words.None : step.Text);
            EndNote(note);
            ImGui.BeginDisabled(locked);
            ask |= ImGui.Button("Set...");
            ImGui.EndDisabled();
            ImGui.EndGroup();
            if (ask) _graphics.Ask(field, "Change graphic", "CharSet", step.Text, step.A, GraphicKind.Character);
            if (_graphics.Took(field, out string name, out int index)) to = to with { Text = name, A = index };
        }
        else if (step.Code == MoveStep.PlaySound)
        {
            string name = step.Text;
            ImGui.SetNextItemWidth(width - ImGui.GetFrameHeight() - inner);
            ImGui.BeginDisabled(locked);
            if (NamePicker.File("##sound", ref name, work, "Sound", Words.Silence)) to = to with { Text = name };
            ImGui.EndDisabled();
            ImGui.SameLine(0, inner);
            ImGui.PushID(_picked);
            SoundButton.Draw(work, "##play", "Sound", new Sound(step.Text, step.A, step.B, step.C));
            ImGui.PopID();
            float label = LabelWidth("Volume", "Tempo", "Balance");
            ImGui.BeginDisabled(locked);
            int Number(string text, string id, int value, int least, int most)
            {
                FormLabel(text, label);
                return SliderBox(id, ref value, least, most, width - label) ? Math.Clamp(value, least, most) : value;
            }
            int volume = Number("Volume", "##volume", step.A, 0, 100);
            int tempo = Number("Tempo", "##tempo", step.B, PlayerLimits.LeastTempo, PlayerLimits.MostTempo);
            int balance = Number("Balance", "##balance", step.C, 0, 100);
            ImGui.EndDisabled();
            if ((volume, tempo, balance) != (step.A, step.B, step.C)) to = to with { A = volume, B = tempo, C = balance };
        }
        if (locked || to == step) return false;
        steps[_picked] = to;
        return true;
    }
}
