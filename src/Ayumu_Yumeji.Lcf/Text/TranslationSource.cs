using System.Collections.Concurrent;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal sealed record SourceEntry(string Context, IReadOnlyList<string> Info, IReadOnlyList<string> Lines);

public sealed class TranslationSource
{
    private const int LinesPerMessage = 4;
    private const string DefaultTerm = "default_term";
    private static readonly (DbSection Section, string[] Keys)[] BeforeTerms =
    [
        (DbSections.Actors, ["name", "title", "skill_name"]),
        (DbSections.Skills, ["name", "description", "using_message1", "using_message2"]),
        (DbSections.Items, ["name", "description"]),
        (DbSections.Enemies, ["name"]),
        (DbSections.States, ["name", "message_actor", "message_enemy", "message_already", "message_affected", "message_recovery"]),
    ];

    private readonly GameSnapshot _game;
    private readonly List<SourceEntry> _database = [], _common, _battle, _tree;
    private readonly ConcurrentBag<int> _unread = [];

    public IReadOnlyCollection<int> Unread => _unread;

    private TranslationSource(Game game)
    {
        _game = GameSnapshot.Take(game);
        var db = game.Database;
        db.RequireWhole();
        foreach (var (section, keys) in BeforeTerms) AddRecords(db, section, keys);
        AddTerms(db);
        AddRecords(db, DbSections.Classes, ["name"]);
        var common = new EventScan(db.Encoding);
        foreach (var ce in db.CommonEvents.Values) common.Add(new Owner(ce.Id), ce.Commands);
        var battle = new EventScan(db.Encoding);
        foreach (var (troop, record) in db.Table(DbSections.Troops))
            foreach (var (page, chunks) in LcfIO.ReadItems(record.Get(0x0B)))
                battle.Add(new Owner(troop, page), EventCommand.ReadList(chunks.Get(0x0C)));
        (_common, _battle) = (common.Finish(), battle.Finish());
        _tree = [.. _game.Tree.Maps.Keys.Order().Select((id, at) => (Node: _game.Tree.Maps[id], At: at)).Where(map => map.Node.Type == 1)
                    .Select(map => new SourceEntry("", [$"ID {map.At + 1}"], [map.Node.Name]))];
    }

    public static TranslationSource Take(Game game) => new(game);

    private void AddRecords(Database db, DbSection section, string[] keys)
    {
        var fields = LcfSchema.Struct(section.Struct);
        foreach (var (id, record) in db.Table(section))
            foreach (string key in keys)
                if (record.Str(fields.Field(key)!.Id, db.Encoding) is { Length: > 0 } value)
                    _database.Add(new SourceEntry($"{section.Key}.{key}", [$"ID {id}"], [value]));
    }

    private void AddTerms(Database db)
    {
        var terms = db.Single(DbSections.Terms);
        foreach (var field in LcfSchema.Struct(DbSections.Terms.Struct).Fields.Where(f => f.Kind == FieldKind.Text).OrderBy(f => f.Id))
        {
            string value = terms.Get(field.Id) == null && DefaultsToTerm(field) ? DefaultTerm : terms.Str(field.Id, db.Encoding);
            if (value.Length > 0) _database.Add(new SourceEntry($"{DbSections.Terms.Key}.{field.Key}", [], [value]));
        }
    }

    private static bool DefaultsToTerm(FieldDef field) =>
        field.Key.StartsWith("easyrpg_", StringComparison.Ordinal) && field.Key != "easyrpg_battle2k3_special_combat_back";

    public List<PoFile> Build(CancellationToken cancel, Action<int, int>? progress = null)
    {
        var files = new List<PoFile>
        {
            PoFile.Fresh(Translation.DatabaseFile, Group(_database)),
            PoFile.Fresh(Translation.CommonFile, Group(_common)),
            PoFile.Fresh(Translation.BattleFile, Group(_battle)),
        };
        var tree = PoFile.Fresh(Translation.TreeFile, Group(_tree));
        if (tree.Entries.Count > 0) files.Add(tree);
        var ids = _game.MapFiles.Keys.Order().ToList();
        var maps = new PoFile?[ids.Count];
        int done = 0;
        Parallel.For(0, ids.Count, Workers.Options(cancel), () => new MapReader(_game), (i, _, reader) =>
        {
            maps[i] = Map(reader, ids[i]);
            progress?.Invoke(Interlocked.Increment(ref done), ids.Count);
            return reader;
        }, _ => { });
        files.AddRange(maps.OfType<PoFile>());
        return files;
    }

    private PoFile? Map(MapReader reader, int id)
    {
        if (LcfIO.Readable(() => reader.Read(id)) is not { } map)
        {
            _unread.Add(id);
            return null;
        }
        var scan = new EventScan(_game.Encoding);
        foreach (var ev in map.Events.Values)
            foreach (var page in ev.Pages)
                scan.Add(new Owner(ev.Id, page.Number, (ev.X, ev.Y)), page.Commands);
        var entries = Group(scan.Finish());
        return entries.Count == 0 ? null : PoFile.Fresh(Translation.MapFile(id), entries);
    }

    private static List<PoEntry> Group(IEnumerable<SourceEntry> entries)
    {
        var order = new List<PoEntry>();
        var seen = new Dictionary<(string Context, string Text), PoEntry>();
        foreach (var source in entries)
        {
            if (source.Lines.All(line => line.Length == 0)) continue;
            var key = (source.Context, string.Join('\n', source.Lines));
            if (!seen.TryGetValue(key, out var entry))
            {
                seen[key] = entry = PoEntry.Fresh(source.Context.Length == 0 ? null : source.Context, key.Item2);
                order.Add(entry);
            }
            entry.Notes.AddRange(source.Info);
        }
        return order;
    }

    private readonly record struct Owner(int Id, int? Page = null, (int X, int Y)? Square = null)
    {
        public string Place(int line)
        {
            string place = Page is { } page ? $"ID {Id}, Page {page}, Line {line}" : $"ID {Id}, Line {line}";
            return Square is var (x, y) ? $"{place}, Pos ({x},{y})" : place;
        }
    }

    private sealed class EventScan(Encoding encoding)
    {
        private readonly List<SourceEntry> _entries = [];
        private readonly List<string> _lines = [], _info = [];
        private string _context = "";
        private int _owner, _line, _indent;

        public void Add(Owner owner, EventCommand[] commands)
        {
            for (int index = 0; index < commands.Length; index++)
            {
                var command = commands[index];
                int line = index + 1;
                if (_owner != owner.Id || _line != line - 1 || _indent != command.Indent) Flush();
                Visit(command, commands, line, owner);
                (_owner, _line, _indent) = (owner.Id, line, command.Indent);
            }
        }

        public List<SourceEntry> Finish()
        {
            Flush();
            return _entries;
        }

        private void Visit(EventCommand command, EventCommand[] commands, int line, Owner owner)
        {
            switch (command.Code)
            {
                case Cmd.ShowMessage:
                    Flush();
                    _info.Add(owner.Place(line));
                    _lines.Add(Plain(command.Text(encoding)));
                    break;
                case Cmd.MessageLine:
                    _lines.Add(Plain(command.Text(encoding)));
                    break;
                case Cmd.ShowChoice:
                    Choice(commands, line, owner.Place(line));
                    break;
                case Cmd.HeroName:
                    Single(owner.Place(line), $"ChangeHeroName (Actor {command.Arg(0)})", [Plain(command.Text(encoding))], "actors.name");
                    break;
                case Cmd.HeroTitle:
                    Single(owner.Place(line), $"ChangeHeroTitle (Actor {command.Arg(0)})", [Plain(command.Text(encoding))], "actors.title");
                    break;
                case Cmd.Branch when command.Arg(0) == 5 && command.Arg(2) == 1:
                    string name = command.Text(encoding);
                    Single(owner.Place(line), $"Condition (Actor Name = {name})", [Plain(name)], "actors.name");
                    break;
                case Cmd.ShowStringPicture when command.Text(encoding) is var text && text.Count(c => c is >= '\u0001' and <= '\u0003') >= 3:
                    Single(owner.Place(line), "Show String Picture", [.. TextPieces.Split(text).Texts[0].Split('\n').Select(Plain)], "strpic");
                    break;
            }
        }

        private void Single(string place, string note, IEnumerable<string> lines, string context)
        {
            Flush();
            _info.AddRange([place, note]);
            _lines.AddRange(lines);
            _context = context;
            Flush();
        }

        private void Choice(EventCommand[] commands, int line, string place)
        {
            var choices = Choices(commands, line);
            bool inMessage = _lines.Count > 0 && choices.Count + _lines.Count <= LinesPerMessage;
            if (inMessage) _info.Add($"Contains choice at line {_lines.Count + 1} ({choices.Count} options)");
            Flush();
            _info.Add(place);
            _info.Add($"Choice ({choices.Count} options{(inMessage ? ", embedded in a message)" : ")")}");
            _lines.AddRange(choices);
            Flush();
        }

        private List<string> Choices(EventCommand[] commands, int start)
        {
            var choices = new List<string>();
            if (start >= commands.Length) return choices;
            int indent = commands[start].Indent;
            for (int i = start; i < commands.Length; i++)
            {
                var command = commands[i];
                if (command.Indent != indent) continue;
                if (command.Code == Cmd.ChoiceCase && command.Args.Length > 0 && command.Args[0] < 4) choices.Add(Plain(command.Text(encoding)));
                if (command.Code == Cmd.ChoiceEnd) break;
            }
            return choices;
        }

        private static string Plain(string text) =>
            text.AsSpan().ContainsAnyInRange('\0', '\u001F') || text.Contains('\u007F') ? string.Concat(text.Where(c => c > 0x1F && c != 0x7F)) : text;

        private void Flush()
        {
            if (_lines.Count > 0)
            {
                _entries.Add(new SourceEntry(_context, [.. _info], [.. _lines]));
                _lines.Clear();
                _context = "";
            }
            _info.Clear();
        }
    }
}
