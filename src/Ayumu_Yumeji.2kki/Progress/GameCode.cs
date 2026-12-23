using System.Text;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

internal sealed class GameCode(GameSnapshot game)
{
    public GameSnapshot Game { get; } = game;
    public DatabaseView Db => Game.Database;
    public Encoding Encoding => Game.Encoding;

    private readonly Dictionary<int, Map?> _maps = [];
    private readonly Dictionary<EventCommand, string> _texts = new(ReferenceEqualityComparer.Instance);

    public Map? Map(int id)
    {
        lock (_maps)
        {
            if (!_maps.TryGetValue(id, out var map)) _maps[id] = map = Load(id);
            return map;
        }
    }

    private Map? Load(int id) => Game.MapFiles.ContainsKey(id) ? LcfIO.Readable(() => Game.LoadMap(id)) : null;

    public string Text(EventCommand c)
    {
        lock (_texts)
        {
            if (!_texts.TryGetValue(c, out string? text)) _texts[c] = text = c.Text(Encoding);
            return text;
        }
    }
}
