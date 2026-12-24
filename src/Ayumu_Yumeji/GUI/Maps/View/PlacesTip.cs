using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class PlacesTip
{
    public readonly record struct Picture(SceneLoader Loader, int Map, int X, int Y, IPageState Pages);

    public readonly record struct Place(string Name, string Square, ThemeColor Color, string Needs, string Mark, Picture? Picture = null)
    {
        public string Title(float wide)
        {
            if (Square.Length == 0) return Name;
            string line = $"{Name} {Square}", broken = $"{Name}\n{Square}";
            return High(line, wide) < High(broken, wide) ? line : broken;
        }
    }

    public sealed class Side
    {
        public readonly List<Place> Places = [];
        public readonly List<string> Needs = [];
        public int More, Pictured;
        private int _pictures;

        public void Clear()
        {
            Places.Clear();
            (More, _pictures) = (0, 0);
        }

        public void Add(in Place place) => Places.Insert(place.Picture == null ? Places.Count : _pictures++, place);

        public void Limit(float listed, int letters, bool pictures)
        {
            Needs.Clear();
            foreach (var place in Places.Take((int)MathF.Ceiling(Places.Count * listed)))
            {
                string text = place.Needs;
                if (text.Length > letters)
                {
                    int end = text.LastIndexOf(' ', letters);
                    text = text[..(end > 0 ? end : letters)].TrimEnd(',', ';') + Ellipsis;
                }
                Needs.Add(place.Mark.Length > 0 ? $"{text} {place.Mark}" : text);
            }
            Pictured = pictures ? Math.Min(_pictures, Needs.Count) : 0;
        }
    }

    private readonly record struct Shape(int To, int From, bool Beside);

    private static readonly Shape[] Shapes =
    [
        new(1, 1, false), new(2, 2, false), new(3, 3, false), new(4, 4, false), new(5, 5, false),
        new(1, 1, true), new(2, 1, true), new(3, 1, true), new(4, 1, true), new(1, 2, true), new(2, 2, true),
    ];

    private static readonly (float Listed, int Letters, float Zoom)[] Details =
        [(1f, 300, 1f), (1f, 150, 1f), (0.75f, 120, 1f), (0.5f, 90, 1f), (0.25f, 60, 1f), (0.25f, 60, 0.75f), (0.25f, 30, 0.5f), (0.25f, 30, 0f)];

    public readonly Side To = new(), From = new();
    private readonly List<(string Name, string Page)> _heads = [];

    private readonly List<(string Text, ThemeColor Color, Vector2 At, float Wide)> _texts = [];
    private readonly List<(Picture Picture, Vector2 At)> _pictures = [];
    private (Vector2 At, bool Down)? _line;
    private Vector2 _size, _screen, _gap;
    private float _above, _wide;

    public void Clear()
    {
        _heads.Clear();
        To.Clear();
        From.Clear();
    }

    public void Head(string name, string page) => _heads.Add((name, page));

    public void Show((Vector2 Min, Vector2 Max)? beside = null)
    {
        var (window, half) = TooltipRoom(beside?.Max - beside?.Min);
        Fit(window, half);
        if (beside is { } square) ImGui.SetNextWindowPos(GridCursor.Beside(square.Min, square.Max, _size + ImGui.GetStyle().WindowPadding * 2f));
        ImGui.SetNextWindowContentSize(_size);
        ImGui.BeginTooltip();
        var dl = ImGui.GetWindowDrawList();
        Vector2 origin = ImGui.GetCursorScreenPos() + new Vector2(0f, _above);
        foreach (var (text, color, at, wide) in _texts)
        {
            ImGui.SetCursorScreenPos(Snap(origin + at));
            WrappedText(color, text, wide);
        }
        foreach (var (picture, at) in _pictures) picture.Loader.Draw(dl, picture.X, picture.Y, picture.Pages, Snap(origin + at), _screen);
        if (_line is { } line)
        {
            Vector2 from = origin + line.At;
            uint color = ImGui.GetColorU32(ImGuiCol.Separator);
            if (line.Down) dl.AddVLine(from.X, from.Y, from.Y + _size.Y - _above, color);
            else dl.AddHLine(from.Y, from.X, from.X + _size.X, color);
        }
        ImGui.EndTooltip();
    }

    private void Fit(Vector2 window, Vector2 half)
    {
        var style = ImGui.GetStyle();
        _gap = new Vector2(style.WindowPadding.X, style.ItemSpacing.Y);
        var best = Shapes[0];
        foreach (var (listed, letters, zoom) in Details)
        {
            To.Limit(listed, letters, zoom > 0f);
            From.Limit(listed, letters, zoom > 0f);
            _screen = GameArt.Screen * PixelZoom(1f) * zoom;
            _wide = To.Pictured + From.Pictured > 0 ? _screen.X : Em(TooltipWrapFontSizes);
            float least = float.MaxValue;
            foreach (var shape in Shapes)
            {
                if (shape.Beside && (To.Places.Count == 0 || From.Places.Count == 0)) continue;
                Arrange(shape);
                float share = _size.X / window.X + _size.Y / window.Y;
                if (share < least && (_size.X <= half.X && _size.Y <= window.Y || _size.X <= window.X && _size.Y <= half.Y)) (best, least) = (shape, share);
            }
            if (least < float.MaxValue) break;
        }
        Arrange(best);
    }

    private void Arrange(Shape shape)
    {
        bool to = To.Places.Count > 0, from = From.Places.Count > 0;
        _texts.Clear();
        _pictures.Clear();
        (_line, _size) = (null, Vector2.Zero);
        if (shape.Beside)
        {
            float names = MathF.Max(NamesHeight(To, 0, shape.To), NamesHeight(From, 0, shape.From));
            Put(To, 0f, 0f, shape.To, names);
            float x = _size.X + _gap.X;
            _line = (new Vector2(x, 0f), true);
            Put(From, x + 1f + _gap.X, 0f, shape.From, names);
        }
        else
        {
            if (to) Put(To, 0f, 0f, shape.To, 0f);
            float y = to ? _size.Y + _gap.Y : 0f;
            if (from && (to || _heads.Count > 0))
            {
                _line = (new Vector2(0f, y), false);
                y += 1f + _gap.Y;
            }
            if (from) Put(From, 0f, y, shape.From, 0f);
        }

        float room = _pictures.Count > 0 ? _size.X : MathF.Max(_size.X, _wide);
        foreach (var (_, page) in _heads)
        {
            float line = ImGui.CalcTextSize(page).X;
            if (line <= _size.X * 1.25f) room = MathF.Max(room, line);
        }
        _above = 0f;
        foreach (var (name, page) in _heads) _above += High(name, room) + High(page, room) + _gap.Y;
        float at = -_above;
        foreach (var (name, page) in _heads) at = Put(page, Gray, 0f, Put(name, TextColor, 0f, at, room), room) + _gap.Y;
        _size.Y = to || from ? _size.Y + _above : _above - _gap.Y;
    }

    private float NamesHeight(Side side, int first, int columns)
    {
        float high = 0f;
        for (int i = first; i < Math.Min(first + columns, side.Pictured); i++) high = MathF.Max(high, High(side.Places[i].Title(_wide), _wide));
        return high;
    }

    private void Put(Side side, float x, float y, int columns, float names)
    {
        float pitch = _wide + _gap.X, next = y;
        for (int i = 0; i < side.Pictured; i++)
        {
            int column = i % columns;
            if (column == 0) (y, names) = (next, MathF.Max(i == 0 ? names : 0f, NamesHeight(side, i, columns)));
            var place = side.Places[i];
            Vector2 at = new(x + column * pitch, y + names + _gap.Y);
            Put(place.Title(_wide), place.Color, at.X, y, _wide);
            _pictures.Add((place.Picture!.Value, at));
            _size = Vector2.Max(_size, at + _screen);
            float under = at.Y + _screen.Y + _gap.Y;
            next = MathF.Max(next, side.Needs[i].Length > 0 ? Put(side.Needs[i], Gray, at.X, under, _wide) + _gap.Y : under);
        }

        int used = side.Pictured % columns, more = side.More + side.Places.Count - side.Needs.Count;
        float room = (columns - used) * pitch - _gap.X;
        x += used * pitch;
        if (used == 0) y = next;
        for (int i = side.Pictured; i < side.Needs.Count; i++)
            y = Put(side.Needs[i], Gray, x, Put(side.Places[i].Title(room), side.Places[i].Color, x, y, room), room) + _gap.Y;
        if (more > 0) Put($"and {more} more", Gray, x, y, room);
    }

    private static float High(string text, float wide) => text.Length > 0 ? WrappedHeight(text, wide) : 0f;

    private float Put(string text, ThemeColor color, float x, float y, float wide)
    {
        if (text.Length == 0) return y;
        Vector2 at = new(x, y), size = ImGui.CalcTextSize(text, false, wide);
        _texts.Add((text, color, at, wide));
        _size = Vector2.Max(_size, at + size);
        return y + size.Y;
    }
}
