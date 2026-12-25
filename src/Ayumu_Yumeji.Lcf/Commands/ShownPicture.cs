using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record ShownPicture
{
    public const int XAt = 2, YAt = 3, ZoomAt = 5, MostZoom = 2000;

    private const int Relative = 2, KeepsTint = 4, KeepsEffects = 8, KeepsFlips = 32, FollowsZoom = 256, FixedAngle = 3;

    private static readonly (float X, float Y)[] Origins =
        [(0.5f, 0.5f), (0f, 0f), (0f, 1f), (1f, 0f), (1f, 1f), (0.5f, 0f), (0.5f, 1f), (0f, 0.5f), (1f, 0.5f)];

    public string Name { get; private init; } = "";
    public bool Keyed { get; private init; }
    public int Columns { get; private init; } = 1;
    public int Rows { get; private init; } = 1;
    public int Frame { get; private init; }
    public int TicksPerFrame { get; private init; }
    public (int X, int Y)? Place { get; private init; }
    public (float X, float Y) Origin { get; private init; } = Origins[0];
    public bool OriginFollowsZoom { get; private init; }
    public (int Width, int Height)? Zoom { get; private init; }
    public int? HeightAt { get; private init; }
    public Tone Tone { get; private init; } = Tone.None;
    public int Transparency { get; private init; }
    public int LowerTransparency { get; private init; }
    public bool FlipsAcross { get; private init; }
    public bool FlipsDown { get; private init; }
    public int Angle { get; private init; }

    public static ShownPicture In(EventCommand[] list, int line, EventCommand command, Encoding encoding, RuntimeLimits runtime)
    {
        ShownPicture? before = null;
        if (command.Code == Cmd.MovePicture && line > 0)
            for (int i = Array.FindLastIndex(list, line - 1, other => other.Code == Cmd.ShowPicture && SameNumber(other, command)); i >= 0 && i < line; i++)
                if (list[i].Code is Cmd.ShowPicture or Cmd.MovePicture && SameNumber(list[i], command)) before = After(before, list[i], encoding, runtime);
        return After(before, command, encoding, runtime);
    }

    private static bool SameNumber(EventCommand one, EventCommand other) => one.Arg(0) == other.Arg(0) && (one.Arg(17) & 15) == (other.Arg(17) & 15);

    private static ShownPicture After(ShownPicture? before, EventCommand command, Encoding encoding, RuntimeLimits runtime)
    {
        int A(int index) => command.Arg(index);
        bool maniac = runtime.Maniac, newer = (maniac || runtime.Commands2003) && command.Args.Length > 17, moves = command.Code == Cmd.MovePicture;
        int Part(int index, int nibble) => newer ? A(index) >> nibble * 4 & 15 : 0;
        int ManiacPart(int index, int nibble) => maniac ? Part(index, nibble) : 0;
        var (flags, angleModes, divisor) = moves ? (16, 4, 7) : (14, 16, 15);
        int options = moves && maniac ? A(15) : 0, height = ManiacPart(20, 1), flips = ManiacPart(flags, 3), origin = maniac && newer ? A(1) >> 8 : 0;
        int? across = Part(20, 0) == 0 ? Math.Clamp(A(ZoomAt), 0, MostZoom) : null, heightAt = height == 1 ? moves ? 18 : 31 : null;
        int? down = heightAt is { } at ? Math.Clamp(A(at), 0, MostZoom) : height == 0 ? across : null;
        int transparency = newer && A(21) != 0 ? 0 : Math.Clamp(A(6), 0, 100);
        var picture = (moves ? before ?? new() : Loaded()) with
        {
            Place = Placed(),
            Origin = origin >= 0 && origin < Origins.Length ? Origins[origin] : Origins[0],
            OriginFollowsZoom = (options & FollowsZoom) != 0,
            Zoom = across is { } wide && down is { } tall ? (wide, tall) : null,
            HeightAt = heightAt,
            Transparency = transparency,
            LowerTransparency = runtime.Commands2003 && !newer && command.Args.Length > flags ? Math.Clamp(maniac ? A(flags) & 255 : A(flags), 0, 100) : transparency,
        };
        if ((options & KeepsTint) == 0) picture = picture with { Tone = ManiacPart(17, 3) != 0 ? Tone.None : new(A(8), A(9), A(10), A(11)) };
        if ((options & KeepsFlips) == 0) picture = picture with { FlipsAcross = (flips & 1) != 0, FlipsDown = (flips & 2) != 0 };
        if ((options & KeepsEffects) == 0)
            picture = picture with { Angle = maniac && A(12) == FixedAngle && Part(angleModes, 0) == 0 && Part(angleModes, 1) == 0 ? (int)((long)A(13) / (A(divisor) == 0 ? 1 : A(divisor))) : 0 };
        return picture;

        (int, int)? Placed() =>
            (A(1) & 255) != 0 ? null
            : (options & Relative) == 0 ? (A(XAt), A(YAt))
            : before?.Place is { } from ? (from.X + A(XAt), from.Y + A(YAt)) : null;

        ShownPicture Loaded()
        {
            bool sheet = newer && A(22) > 0 && A(23) > 0;
            return new()
            {
                Name = ManiacPart(17, 2) == 0 ? command.Text(encoding) : "",
                Keyed = A(7) > 0,
                Columns = sheet ? A(22) : 1,
                Rows = sheet ? A(23) : 1,
                Frame = sheet && A(24) == 0 ? A(25) - 1 : 0,
                TicksPerFrame = sheet && A(24) == 2 ? A(25) : 0,
            };
        }
    }

    public (float X, float Y) MiddleFrom((int X, int Y) place, int width, int height)
    {
        var (across, down) = OriginFollowsZoom && Zoom is { } zoom ? (zoom.Width / 100f, zoom.Height / 100f) : (1f, 1f);
        return (MathF.Floor(place.X + (0.5f - Origin.X) * width * across), MathF.Floor(place.Y + (0.5f - Origin.Y) * height * down));
    }
}
