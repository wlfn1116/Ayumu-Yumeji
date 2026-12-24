namespace Ayumu_Yumeji.Lcf;

public sealed partial class YnfgTemplate
{
    public readonly record struct Door(int X, int Y, int InX, int InY)
    {
        internal static Door Upright(int x, int y) => new(x, y, x, y + 1);

        internal int Way => X == InX ? EventPage.Up : X > InX ? EventPage.Right : EventPage.Left;
    }

    public readonly record struct NexusPlan(int Width, int Height, Door Home, Door[] Doors, bool Loops = false);

    public NexusPlan PlanNexus()
    {
        const int Apart = 4, LeastRadius = 7, GridApart = 6, GridColumns = 4, GridRows = 3, CorridorApart = 3, ToSide = 3;
        switch (Layout)
        {
            case NexusLayout.Circle:
            {
                int radius = Math.Max(LeastRadius, (int)Math.Ceiling(Worlds * Apart / Math.Tau)), x = radius + LeastWidth / 2 - 1, y = radius + LeastHeight / 2;
                double turned = Worlds % 2 == 0 ? 0.5 : 0;
                return new(2 * x + 1, 2 * y + 1, Door.Upright(x, y - 1), Doors(i =>
                {
                    var (across, up) = Math.SinCos(Math.Tau * (i + turned) / Worlds);
                    return Door.Upright(x + (int)Math.Round(radius * across), y - (int)Math.Round(radius * up));
                }));
            }
            case NexusLayout.Grid:
            {
                int columns = Math.Max(GridColumns, (int)Math.Ceiling(Math.Sqrt(Worlds + 1))), rows = Math.Max(GridRows, Worlds / columns + 1);
                Door At(int i) => Door.Upright(GridApart * (i % columns) + GridApart / 2, GridApart * (i / columns) + GridApart / 2);
                return new(GridApart * columns, GridApart * rows, At(0), Doors(i => At(i + 1)), Loops: true);
            }
            case NexusLayout.Corridor:
                return new(LeastWidth, Math.Max(LeastHeight, CorridorApart * ((Worlds + 1) / 2) + 5), AtTop, Doors(i =>
                {
                    int side = i % 2 == 0 ? -1 : 1, x = Middle + side * ToSide, y = CorridorApart * (i / 2) + 4;
                    return new Door(x, y, x - side, y);
                }));
            default:
            {
                int width = Math.Max(LeastWidth, Apart * Worlds + 2), first = (width - 1 - Apart * (Worlds - 1)) / 2;
                return new(width, LeastHeight, Door.Upright((width - 1) / 2, BedY + 1), Doors(i => Door.Upright(first + Apart * i, 2)));
            }
        }

        Door[] Doors(Func<int, Door> at) => [.. Enumerable.Range(0, Worlds).Select(at)];
    }
}
