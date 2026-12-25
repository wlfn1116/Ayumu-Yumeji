using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class ListMerge : LineMerge<FieldPiece>
{
    public IReadOnlyList<FieldPiece> Here { get; }
    public IReadOnlyList<FieldPiece> There { get; }
    public bool Numbered { get; }

    internal ListMerge(string key, bool numbered, FieldPiece[]? was, FieldPiece[] here, FieldPiece[] there, FieldPiece[] made, FieldPiece[] named)
    {
        (Here, There, Numbered) = (here, there, numbered);
        Merge(key, new(was, here, there, made, named));
    }

    private protected override bool Same(FieldPiece a, FieldPiece b) => a.Print == b.Print;

    private protected override List<DiffRow> Diff(ReadOnlySpan<FieldPiece> left, ReadOnlySpan<FieldPiece> right)
    {
        if (!Numbered) return LineDiff.Rows(Prints(left), Prints(right));
        var rows = new List<DiffRow>();
        for (int at = 0; at < left.Length; at++) rows.Add(new(at, at, Same(left[at], right[at]) ? DiffKind.Same : DiffKind.Changed));
        return rows;
    }

    private static string[] Prints(ReadOnlySpan<FieldPiece> pieces) => [.. pieces.ToArray().Select(piece => piece.Print)];

    private protected override List<Stretch> Cut(Lists of)
    {
        if (!Numbered) return base.Cut(of);
        var stretches = new List<Stretch>();
        for (int at = 0; at < of.Here.Length; at++)
            if (!Same(of.Here[at], of.There[at]))
                stretches.Add(new(at, at + 1, at, at + 1, at, at + 1,
                                  of.Was == null ? MergeSide.Unknown : MergePart.SideOf(!Same(of.Was[at], of.Here[at]), !Same(of.Was[at], of.Made[at])) ?? MergeSide.Delta));
        return stretches;
    }

    private protected override string Name(Lists of, IReadOnlyList<Stretch> tied) => Numbered
        ? (tied[0].Here + 1).ToString()
        : DeltaFolder.Hash(Encoding.ASCII.GetBytes(string.Join(' ', tied.SelectMany(stretch => of.Here[stretch.Here..stretch.HereEnd].Concat(of.Named[stretch.There..stretch.ThereEnd]))
                                                                                     .Select(piece => piece.Print))));
}
