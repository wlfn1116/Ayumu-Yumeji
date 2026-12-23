using System.Numerics;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private ExpressionBox?[] _expressions = [];

    private sealed class ExpressionBox(ParamDef param)
    {
        public readonly ParamDef Param = param;
        public string Text = "", Error = "";
        public int[] Words = [];

        public bool Many => Param.Kind == ParamKind.ExpressionList;

        public int Count => Param.Kind == ParamKind.Expression ? 1 : 0;
    }

    private IEnumerable<ExpressionBox> UsedExpressions =>
        _expressions.OfType<ExpressionBox>().Where(box => box.Param.Used(_editArgs)).OrderBy(box => box.Param.Shift);

    private void TakeExpressions(CommandDef? def, bool is2003)
    {
        _expressions = [.. def?.Params.Select(param => param.IsExpression ? new ExpressionBox(param) : null) ?? []];
        if (!Array.Exists(_expressions, box => box != null)) return;
        int fields = FieldsEnd(def!, param => param.Used(_editArgs)), end = _editArgs.Count;
        foreach (var box in UsedExpressions)
            if (box.Param.At(_editArgs) is var at && at - box.Count >= fields && at - box.Count < _editArgs.Count)
            {
                box.Words = [.. _editArgs.GetRange(at, box.Param.Length(_editArgs))];
                end = Math.Min(end, at - box.Count);
            }
        foreach (var box in _expressions)
        {
            if (box == null) continue;
            if (!ManiacExpression.TryRead(box.Words, box.Many, out box.Text, out string error)) box.Error = error;
            if (box.Param.Shift >= 0 && box.Param.Used(_editArgs) && box.Param.Shift < _editArgs.Count) _editArgs[box.Param.Shift] = 1;
        }
        if (end == _editArgs.Count) return;
        _editArgs.RemoveRange(end, _editArgs.Count - end);
        Pad(def!, CommandEdit.NewCommand(_editCode, is2003)[0].Args.Length);
    }

    private void AddExpressions(CommandDef def, List<int> args)
    {
        int end = -1;
        foreach (var box in UsedExpressions)
        {
            int start = box.Param.Shift < 0 ? box.Param.Index - box.Count : Math.Max(end, FieldsEnd(def, param => param.Used(_editArgs)));
            if (args.Count > start) args.RemoveRange(start, args.Count - start);
            while (args.Count < start) args.Add(def.Absent(args, args.Count));
            if (box.Param.Shift >= 0) args[box.Param.Shift] = start;
            if (box.Count > 0) args.Add(box.Words.Length);
            args.AddRange(box.Words);
            end = args.Count;
        }
    }

    private void DrawExpression(ParamDef param, int row, float label)
    {
        if (_expressions[row] is not { } box) return;
        FormLabel(param.Label, label);
        if (!InputLines(Id("##expression", row.ToString()), ref box.Text, new Vector2(_field, LinesTall(3)))) return;
        if (ManiacExpression.TryWrite(box.Text, box.Many, out int[] words, out box.Error)) box.Words = words;
    }
}
