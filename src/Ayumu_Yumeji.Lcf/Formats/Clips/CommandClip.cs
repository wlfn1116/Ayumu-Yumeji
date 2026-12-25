using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record CommandClip(Clip Source, EventCommand[] Commands)
{
    public const string Kind = "commands";

    public static Clip Copy(Game game, IEnumerable<EventCommand> commands, Encoding encoding) =>
        Clip.From(game, Kind, [EventCommand.WriteList(commands)]) with { CodePage = encoding.CodePage };

    public static CommandClip? Of(Clip clip)
    {
        if (clip.Kind != Kind || clip.Items.Count != 1) return null;
        try { return LcfValue.Commands(clip.Items[0]) is { Length: > 0 } commands ? new CommandClip(clip, commands) : null; }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }

    public EventCommand[]? For(Game game, ICollection<string> lost, ICollection<string> lacks)
    {
        try
        {
            var commands = Transcode.Commands(Commands, Source.Encoding, game.Encoding, lost);
            var found = Lacking.Set();
            Lacking.Commands(game, commands, found);
            Lacking.Add(found, lacks);
            return commands;
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }
}
