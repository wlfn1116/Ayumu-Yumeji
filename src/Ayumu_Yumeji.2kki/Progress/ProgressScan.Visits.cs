using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public sealed partial class ProgressScan
{
    private readonly record struct CountBlock(bool Skill, int Id, int Add);
    private int _reachedVariable, _mapVariable;

    private sealed record Table(List<CountBlock> Blocks, Dictionary<int, int> CounterMap, List<int> Seeds);

    private Table ReadTable(DatabaseView db, ScanOptions options)
    {
        var table = new Table([], [], []);
        if (Recorder == 0) return table;
        static bool Adds(EventCommand c) => c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(3) == 1 && c.Arg(4) == 0;
        bool AsksRecord(EventCommand c) => c.Code == Cmd.Branch && c.Arg(0) == 5 && c.Arg(1) == Recorder && c.Arg(2) == 4;

        _mapVariable = db.CommonEvents.Values.SelectMany(ce => ce.Commands)
            .Where(c => c.Code == Cmd.Skills && c.Arg(0) == 1 && c.Arg(1) == Recorder && c.Arg(2) == 0 && c.Arg(3) == 1)
            .GroupBy(c => c.Arg(4)).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();

        var bare = db.CommonEvents.Values.Where(ce => !options.SkipCommonEvents.Contains(ce.Id))
            .Select(ce => (Event: ce, Lines: ce.Commands.Select((c, line) => (Command: c, Line: line))
                                                        .Where(l => l.Command.Code is not (Cmd.Comment or Cmd.CommentLine)).ToArray())).ToArray();
        var reachedVotes = new Dictionary<int, int>();
        foreach (var (_, lines) in bare)
            for (int i = 1; i + 1 < lines.Length; i++)
            {
                if (!AsksRecord(lines[i].Command) || !Adds(lines[i + 1].Command)) continue;
                reachedVotes[lines[i + 1].Command.Arg(1)] = reachedVotes.GetValueOrDefault(lines[i + 1].Command.Arg(1)) + 1;
            }
        if (reachedVotes.Count == 0) return table;
        _reachedVariable = reachedVotes.MaxBy(v => v.Value).Key;

        foreach (var (ce, lines) in bare)
        {
            int sample = -1;
            for (int i = 0; i + 1 < lines.Length; i++)
            {
                var (branch, next) = (lines[i].Command, lines[i + 1].Command);
                if (sample >= 0 && branch.Indent <= sample && branch.Code != Cmd.Else) sample = -1;
                if (sample < 0 && branch.Code == Cmd.Branch && branch.Arg(0) == 5 && branch.Arg(2) == 1) sample = branch.Indent;
                if (sample >= 0 || branch.Code != Cmd.Branch || !Adds(next) || next.Indent != branch.Indent + 1) continue;
                if (next.Arg(1) == _reachedVariable)
                {
                    if (AsksRecord(branch)) table.Blocks.Add(new CountBlock(true, branch.Arg(3), next.Arg(5)));
                    else if (branch.Arg(0) == 1 && branch.Arg(2) == 0 && branch.Arg(3) == 1 && branch.Arg(4) == 1)
                        table.Blocks.Add(new CountBlock(false, branch.Arg(1), next.Arg(5)));
                }
                else if (next.Arg(5) == 1 && branch.Arg(0) == 1 && branch.Arg(1) == _mapVariable && branch.Arg(2) == 0 && branch.Arg(4) == 0)
                    table.CounterMap[next.Arg(1)] = branch.Arg(3);
            }
        }
        foreach (var block in table.Blocks)
            if (block.Add > 0 && (block.Skill ? block.Id : table.CounterMap.GetValueOrDefault(block.Id)) is > 0 and int map)
                table.Seeds.Add(map);
        return table;
    }

    private void FindVisits(GameSnapshot game, Table table, Reach reach, Uses uses)
    {
        var db = game.Database;
        if (Recorder == 0) return;
        var listed = new HashSet<int>();
        foreach (var group in table.Blocks.GroupBy(b => (b.Skill, b.Id)))
        {
            var block = group.MaxBy(b => b.Add);
            if (block.Skill)
            {
                listed.Add(block.Id);
                Visits.Add(new VisitFinding(VisitKind.Record, block.Id, game.MapFiles.ContainsKey(block.Id) ? block.Id : 0, reach.Maps.Contains(block.Id)));
            }
            else
            {
                int map = table.CounterMap.GetValueOrDefault(block.Id);
                Visits.Add(new VisitFinding(VisitKind.Counter, block.Id, map, map == 0 || reach.Maps.Contains(map)));
            }
        }
        foreach (int map in reach.Maps.Order())
            if (!listed.Contains(map) && db.Skills.ContainsKey(map) && reach.LedTo.Contains(map) && listed.Add(map))
                Visits.Add(new VisitFinding(VisitKind.Record, map, map, true));
        foreach (var (skill, seen) in uses.Learned.OrderBy(l => l.Key))
            if (!uses.Forgotten.Contains(skill) && listed.Add(skill))
                Visits.Add(new VisitFinding(VisitKind.Record, skill, game.MapFiles.ContainsKey(skill) ? skill : 0, seen.Live));
    }
}
