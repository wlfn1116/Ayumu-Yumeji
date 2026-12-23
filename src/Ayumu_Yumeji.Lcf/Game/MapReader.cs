namespace Ayumu_Yumeji.Lcf;

// Every map is read into the same buffer, so a map is only good until the next one is read.
public sealed class MapReader(GameSnapshot game)
{
    private byte[] _buffer = [];

    public Map Read(int id) => game.LoadMap(id, ref _buffer);
}
