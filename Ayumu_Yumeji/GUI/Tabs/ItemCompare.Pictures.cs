using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ItemCompare
{
    private sealed record Sight(Vector2 Ems, Func<Vector2?> Pixels, Action<ImDrawListPtr, Vector2, float> Draw)
    {
        public Vector2? Middle { get; init; }

        public Vector2 Size => new(MathF.Floor(Em(Ems.X)), MathF.Floor(Em(Ems.Y)));

        public float Fitting(Vector2 box) => Pixels() is { } pixels ? PixelFit(box - new Vector2(2f), Middle ?? pixels, PixelZoom(4f)) : 0f;

        public void Show(ImDrawListPtr dl, Vector2 at, Vector2 size, float zoom)
        {
            if (Pixels() is not { } pixels) return;
            dl.PushClipRect(at + Vector2.One, at + size - Vector2.One, true);
            Draw(dl, Snap(at + (size - pixels * zoom) * 0.5f), zoom);
            dl.PopClipRect();
        }
    }

    private sealed record Tune(string Folder, string Name, ChunkList Sound, Game Game);

    private sealed record Cell(string Text)
    {
        public IReadOnlyList<Sight> Sights { get; init; } = [];
        public IReadOnlyList<Tune> Tunes { get; init; } = [];

        public bool Plain => Sights.Count + Tunes.Count == 0;
        public float Tall => Sights.Take(MostBeside).Select(sight => sight.Size.Y).Append(ImGui.GetFrameHeight()).Max();

        public float Beside(int most) => Sights.Take(most).Select(sight => sight.Size.X).Concat(Tunes.Take(most).Select(_ => ImGui.GetFrameHeight()))
                                               .Sum(wide => wide + ImGui.GetStyle().ItemInnerSpacing.X);

        public static implicit operator Cell(string text) => new(text);
    }

    private sealed record Widths(float Text, float Whole, float[] Beside)
    {
        public static Widths Of(IReadOnlyList<Cell> cells)
        {
            float text = cells.Where(cell => !cell.Plain).Select(cell => TextWidth(cell.Text)).DefaultIfEmpty().Max();
            float[] beside = [.. Enumerable.Range(0, MostBeside + 1).Select(most => cells.Select(cell => cell.Beside(most)).DefaultIfEmpty().Max())];
            return new(text, cells.Select(cell => cell.Plain ? TextWidth(cell.Text) : text + beside[^1]).DefaultIfEmpty().Max(), beside);
        }

        public (float Text, int Most) Within(float room)
        {
            float least = MathF.Min(Text, Em(3f));
            int most = MostBeside;
            while (most > 1 && room - Beside[most] < MathF.Min(Text, Em(8f))) most--;
            return (Math.Clamp(room - Beside[most], least, MathF.Max(least, Text)), most);
        }
    }

    private const int MostBeside = 3;
    private static readonly Vector2 SmallSight = new(2.125f), SquareSight = new(6.125f), WideSight = new(10.125f, 6.125f);

    private readonly TilePalettes _palettes = new();

    private static Sight Part(Vector2 ems, Func<Cut?> cut) => new(ems, () => cut()?.Size, (dl, at, zoom) =>
    {
        if (cut() is { } found) GameArt.Draw(dl, found, at, zoom);
    });

    private static Sight Part(Func<Texture?> sheet, GraphicKind kind = GraphicKind.Whole, int index = 0) =>
        Part(kind == GraphicKind.Whole ? WideSight : SquareSight, () => sheet() is { } picture ? GameArt.Frame(picture, kind, index) : null);

    private Func<Texture?>? Sheet(Game game, string folder, string name, int hue = 0)
    {
        if (game.Asset(folder, name) == null) return null;
        bool keyed = folder is "Monster" or "Battle" or "Battle2" or "Frame" or "ChipSet";
        return () => work.Previews.Get(game, folder, name, keyed, hue);
    }

    private Cell NameCell(RecordChange change, string text)
    {
        if (change is not { List: not null, Fields: [{ Key: "terrain_data" or "passable_data_lower" or "passable_data_upper" } field] }) return new(text);
        var (game, tile, upper) = (_of!.Here, change.Place.Here, field.Key == "passable_data_upper");
        string file = _record!.Here.Str(LcfSchema.Struct("Chipset").Field("chipset_name")!.Id, game.Encoding);
        return new(text)
        {
            Sights = [Part(SmallSight, () => _palettes.Tiles(game, file, upper) is { } tiles
                ? new Cut(tiles, new Vector2(tile % TilePalettes.Columns, tile / TilePalettes.Columns) * TileSet.Size, new Vector2(TileSet.Size)) : null)],
        };
    }

    private Cell ValueCell(RecordChange change, string text, bool here)
    {
        var (game, record) = here ? (_of!.Here, _record!.Here) : (_of!.There, _record!.There);
        bool is2003 = _of.Here.Database.Is2003;
        var section = LcfSchema.Struct(_record.Section.Struct);
        if (change.List == null) return Beside([(section, change.Fields, record)]);
        var field = change.Fields[0];
        if (field.Kind == FieldKind.Parameters && (change.Pieces(here)[0].Curve, change.Pieces(!here)[0].Curve, change.Place.Here) is ({ } curve, { } other, var stat))
        {
            Vector2 edge = new(2f);
            Sight sight = null!;
            sight = new(WideSight, () => sight.Size - edge, (dl, at, zoom) => CurveEditor.Graph(dl, curve, other, stat, is2003, at - edge * 0.5f, (sight.Size - edge) * zoom + edge));
            return new(text) { Sights = [sight] };
        }
        if (field.Kind != FieldKind.Records) return new(text);
        var def = LcfSchema.Struct(field.Of);
        return Beside(change.Pieces(here).Select(piece => piece.Row).OfType<ChunkList>().Select(row => (def, def.Fields, row)));

        Cell Beside(IEnumerable<(StructDef Def, IReadOnlyList<FieldDef> Fields, ChunkList Row)> rows) => new(text)
        {
            Sights = [.. rows.SelectMany(row => Sights(row.Def, row.Fields, row.Row))],
            Tunes = [.. rows.SelectMany(row => row.Fields.Where(part => part.Kind == FieldKind.Struct).Select(part => TuneOf(part, row.Row))).OfType<Tune>().Take(MostBeside)],
        };

        IEnumerable<Sight> Sights(StructDef of, IReadOnlyList<FieldDef> fields, ChunkList row)
        {
            if (of.Name == "AnimationFrame")
            {
                if (Picture(section, section.Field("animation_name")!, record) is not { } sheet) yield break;
                var (cells, large) = (LcfIO.ReadArray(row.Get(of.Field("cells")!.Id)), Int(section, record, "large") != 0);
                yield return new(SquareSight, () => sheet() != null ? GameArt.Screen : null, (dl, at, zoom) =>
                {
                    if (zoom >= 1f) Sampling.Pixel(dl);
                    GameArt.AnimationFrame(dl, sheet()!, cells, large, at + GameArt.Screen * zoom * 0.5f, zoom);
                    if (zoom >= 1f) Sampling.Smooth(dl);
                }) { Middle = new(192f) };
                yield break;
            }
            bool off = fields is [{ Kind: FieldKind.Flag } flag, ..] && LcfValue.Int(row, flag, is2003) == 0 || of.Name == "BattlerAnimationPose" && Int(of, row, "animation_type") != 0;
            foreach (var part in fields.Where(part => !off && part.Kind == FieldKind.Text && part.Of.Length > 0))
            {
                if (Picture(of, part, row) is not { } sheet) continue;
                var kind = part.Of switch { "FaceSet" => GraphicKind.Face, "CharSet" => GraphicKind.Character, "BattleCharSet" or "BattleWeapon" => GraphicKind.Pose, _ => GraphicKind.Whole };
                yield return Part(sheet, kind, Int(of, row, part.Key.Replace("_name", "_index")));
            }
        }

        Func<Texture?>? Picture(StructDef of, FieldDef part, ChunkList row) =>
            Sheet(game, part.Of == "Battle" && Int(of, row, "large") != 0 ? "Battle2" : part.Of, row.Str(part.Id, game.Encoding), Int(of, row, "battler_hue"));

        Tune? TuneOf(FieldDef part, ChunkList row)
        {
            var sound = LcfIO.ReadStruct(row.Get(part.Id));
            string name = sound.Str(LcfSchema.Struct(part.Of).Field("name")!.Id, game.Encoding);
            return game.FilePath(part.Of, name) != null ? new(part.Of, name, sound, game) : null;
        }

        int Int(StructDef of, ChunkList row, string key) => of.Field(key) is { } part ? LcfValue.Int(row, part, is2003) : 0;
    }

    private bool DrawBeside(Cell cell, Vector2 at, float tall, float room, int most = MostBeside)
    {
        bool pressed = false;
        float gap = ImGui.GetStyle().ItemInnerSpacing.X, right = at.X + room;
        foreach (var (i, sight) in cell.Sights.Take(most).Index())
        {
            Vector2 size = Vector2.Min(sight.Size, new Vector2(MathF.Max(3f, right - at.X), tall));
            Place(size.Y);
            pressed |= DrawSight(Id("##picture", i.ToString()), sight, size);
            at.X += size.X + gap;
        }
        foreach (var (i, tune) in cell.Tunes.Take(most).Index())
        {
            Place(ImGui.GetFrameHeight());
            SoundButton.Draw(work, Id("##play", i.ToString()), tune.Folder, tune.Name, tune.Sound, tune.Game, exact: true);
            at.X += ImGui.GetFrameHeight() + gap;
        }
        return pressed;

        void Place(float high) => ImGui.SetCursorScreenPos(new Vector2(at.X, at.Y + MathF.Floor((tall - high) * 0.5f)));
    }

    private bool DrawSight(string id, Sight sight, Vector2 size)
    {
        float zoom = sight.Fitting(size);
        Vector2 at = GameArt.Box(id, size);
        sight.Show(ImGui.GetWindowDrawList(), at, size, zoom);
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) DrawLarge(sight, at, at + size, zoom);
        _twice |= ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        return MouseActivated();
    }

    private static void DrawLarge(Sight sight, Vector2 min, Vector2 max, float shown)
    {
        if (sight.Pixels() is not { } whole) return;
        Vector2 pixels = sight.Middle ?? whole;
        var viewport = ImGui.GetMainViewport();
        var (at, pivot) = GridCursor.Beside(min, max);
        Vector2 room = Vector2.Abs(viewport.WorkPos + viewport.WorkSize * (Vector2.One - pivot) - at) - ImGui.GetStyle().WindowPadding * 2f - new Vector2(4f);
        float zoom = PixelFit(room, pixels, MathF.Max(PixelZoom(2f), PixelFit(GameArt.Screen * PixelZoom(2f), pixels, PixelZoom(6f))));
        if (zoom <= shown) return;
        Vector2 size = Snap(pixels * zoom) + new Vector2(2f);
        ImGui.SetNextWindowPos(at, ImGuiCond.Always, pivot);
        ImGui.BeginTooltip();
        sight.Show(ImGui.GetWindowDrawList(), GameArt.Box("##large", size), size, zoom);
        ImGui.EndTooltip();
    }
}
