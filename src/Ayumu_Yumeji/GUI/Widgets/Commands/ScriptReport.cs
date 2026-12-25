using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class ScriptReport
{
    private const int Shown = 4;

    private readonly List<CommandProblem> _problems = [];
    private readonly Dictionary<int, CommandProblem> _marks = [];
    private float[] _tall = [];
    private float _wrap;

    public IReadOnlyDictionary<int, CommandProblem> Marks => _marks;

    public bool Any => _problems.Count > 0;

    public bool Blocks => _problems.Exists(p => p.Error);

    public void Clear()
    {
        _problems.Clear();
        _marks.Clear();
        _wrap = 0f;
    }

    public void Show(ScriptRead read, IEnumerable<CommandProblem> rules)
    {
        var found = new List<CommandProblem>(read.Problems);
        foreach (var problem in rules)
        {
            var placed = problem with { Line = problem.Line >= 0 && problem.Line < read.Lines.Length ? read.Lines[problem.Line] : -1 };
            if (!found.Contains(placed)) found.Add(placed);
        }
        Show(found);
    }

    public void Tell(string text)
    {
        _problems.RemoveAll(p => p.Text == text);
        _problems.Insert(0, new CommandProblem(-1, false, text));
        _wrap = 0f;
    }

    private void Show(IEnumerable<CommandProblem> problems)
    {
        Clear();
        _problems.AddRange(problems.OrderBy(p => p.Line).Select(p => p.Line >= 0 ? p with { Text = $"Line {p.Line + 1}: {p.Text}" } : p));
        foreach (var problem in _problems)
        {
            if (problem.Line < 0) continue;
            _marks[problem.Line] = _marks.TryGetValue(problem.Line, out var held)
                ? new CommandProblem(problem.Line, held.Error || problem.Error, held.Text + "\n" + problem.Text) : problem;
        }
    }

    public float Height(float width)
    {
        var style = ImGui.GetStyle();
        float wrap = width - style.WindowPadding.X * 2f, rows = -style.ItemSpacing.Y, most = Shown * ImGui.GetTextLineHeightWithSpacing() - style.ItemSpacing.Y;
        for (int i = 0; i < _problems.Count && rows < most; i++) rows += WrappedHeight(_problems[i].Text, wrap) + style.ItemSpacing.Y;
        return MathF.Min(rows, most) + style.WindowPadding.Y * 2f;
    }

    public void Draw(float height, ScriptBox box)
    {
        ImGui.BeginChild("##problems", new Vector2(0f, height), ImGuiChildFlags.Borders);
        float wrap = ImGui.GetContentRegionAvail().X, seen = ImGui.GetScrollY();
        if (_wrap != wrap) (_wrap, _tall) = (wrap, [.. _problems.Select(problem => WrappedHeight(problem.Text, wrap))]);
        ImGui.PushTextWrapPos(0f);
        for (int i = 0; i < _problems.Count; i++)
        {
            var problem = _problems[i];
            float top = ImGui.GetCursorPosY();
            if (top + _tall[i] < seen - height || top > seen + height * 2f)
            {
                ImGui.Dummy(new Vector2(0f, _tall[i]));
                continue;
            }
            var at = ImGui.GetCursorScreenPos();
            ImGui.PushID(i);
            if (ImGui.Selectable("##problem", false, ImGuiSelectableFlags.None, new Vector2(0f, _tall[i])) && problem.Line >= 0) box.GoTo(problem.Line);
            ImGui.PopID();
            ImGui.SetCursorScreenPos(at);
            ColoredText(problem.Error ? Red : Yellow, problem.Text);
        }
        ImGui.PopTextWrapPos();
        ImGui.EndChild();
    }
}
