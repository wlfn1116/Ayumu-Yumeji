using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class RecordForm(Workspace work)
{
    private Game? _game;
    private readonly ByBytes<SortedDictionary<int, ChunkList>> _arrays = new();
    private readonly ByBytes<ChunkList> _structs = new();
    private readonly ByBytes<string> _texts = new();
    private readonly FrameKept<long, CommandListView> _commandLists = new();
    private (ChunkList Record, FieldDef Field)? _commandsOf;
    private bool _commandsChanged;
    private readonly ByBytes<EventCommand[]> _commandsRead = new();

    private sealed class ByBytes<T> where T : class
    {
        private readonly ConditionalWeakTable<byte[], Dictionary<(int Offset, int Length), T>> _kept = [];

        public T? Find(ReadOnlyMemory<byte> data) =>
            MemoryMarshal.TryGetArray(data, out var part) && part.Array != null && _kept.TryGetValue(part.Array, out var at)
                && at.TryGetValue((part.Offset, part.Count), out var made) ? made : null;

        public void Put(ReadOnlyMemory<byte> data, T made)
        {
            if (MemoryMarshal.TryGetArray(data, out var part) && part.Array != null)
                _kept.GetOrCreateValue(part.Array)[(part.Offset, part.Count)] = made;
        }

        public void Forget(ReadOnlyMemory<byte>? data)
        {
            if (data is { } bytes && MemoryMarshal.TryGetArray(bytes, out var part) && part.Array != null && _kept.TryGetValue(part.Array, out var at))
                at.Remove((part.Offset, part.Count));
        }
    }

    private const int MostCommandLists = 64;

    private Database Db => _game!.Database;

    public RecordText Said => new((table, id) => work.Records(table).Name(id), Db.Encoding, Is2003);

    public void Bind(Game? game)
    {
        if (ReferenceEquals(_game, game)) return;
        _game = game;
        _commandLists.Clear();
    }

    private SortedDictionary<int, ChunkList> Array(ReadOnlyMemory<byte>? data)
    {
        if (data is not { } bytes) return [];
        if (_arrays.Find(bytes) is not { } parsed) _arrays.Put(bytes, parsed = Parsed(bytes, LcfIO.ReadArray));
        return parsed;
    }

    private ChunkList Struct(ReadOnlyMemory<byte>? data)
    {
        if (data is not { } bytes) return [];
        if (_structs.Find(bytes) is not { } parsed) _structs.Put(bytes, parsed = Parsed(bytes, LcfIO.ReadStruct));
        return parsed;
    }

    private static T Parsed<T>(ReadOnlyMemory<byte> bytes, Func<ReadOnlyMemory<byte>?, T> read) where T : class, new() => LcfIO.Readable(() => read(bytes)) ?? new T();

    private void Store(ChunkList c, int id, SortedDictionary<int, ChunkList> records)
    {
        byte[] data = LcfIO.ArrayBytes(records);
        _arrays.Forget(c.Get(id));
        c.Set(id, data);
        _arrays.Put(data, records);
    }

    private void Store(ChunkList c, int id, ChunkList nested)
    {
        byte[] data = LcfIO.StructBytes(nested);
        _structs.Forget(c.Get(id));
        c.Set(id, data);
        _structs.Put(data, nested);
    }

    private string Text(ChunkList c, FieldDef f)
    {
        if (c.Get(f.Id) is not { } data) return f.DefaultText;
        if (_texts.Find(data) is not { } text) _texts.Put(data, text = Db.Encoding.GetString(data.Span));
        return text;
    }

    private static int Add(SortedDictionary<int, ChunkList> records)
    {
        int id = records.Count == 0 ? 1 : records.Keys.Max() + 1;
        records[id] = [];
        return id;
    }

    private static bool Remove(SortedDictionary<int, ChunkList> records, int id)
    {
        if (!records.Remove(id)) return false;
        foreach (int later in records.Keys.Where(key => key > id).ToList())
        {
            records[later - 1] = records[later];
            records.Remove(later);
        }
        return true;
    }

    private void ApplyCommands(EventCommand[] list)
    {
        if (_commandsOf is not { } target) return;
        LcfValue.SetCommands(target.Record, target.Field, list);
        _commandsChanged = true;
    }

    public bool DrawCommands(FieldDef f, ChunkList c, long path, float height, bool battle = false)
    {
        long frame = ImGui.GetFrameCount();
        if (!_commandLists.TryGet(path, frame, out var view))
            _commandLists.Add(path, view = new CommandListView { Changed = ApplyCommands }, frame, MostCommandLists);
        view.Battle = battle;
        var data = c.Get(f.Id);
        view.Set(CommandsOf(data), work.Text!, work, 0);
        (_commandsOf, _commandsChanged) = ((c, f), false);
        view.Draw("##commands", work, 0, height);
        _commandsOf = null;
        return _commandsChanged;
    }

    private static readonly EventCommand[] NoCommands = [new EventCommand(Cmd.EmptyLine, 0, [], [])];

    private EventCommand[] CommandsOf(ReadOnlyMemory<byte>? data)
    {
        if (data is not { } bytes) return NoCommands;
        if (_commandsRead.Find(bytes) is not { } commands) _commandsRead.Put(bytes, commands = EventCommand.ReadList(bytes));
        return commands;
    }
}
