using System.Text;
using System.Text.Unicode;

namespace Ayumu_Yumeji.Lcf;

// EasyRPG Player reads the names inside a Move Event command with the encoding of RPG_RT.ini, everything else in a project as UTF-8.
internal sealed class ProjectEncoding : UTF8Encoding
{
    private const char FirstOfThreeBytes = '\u0800';
    private static readonly UTF8Encoding Utf8Only = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly Encoding _names;

    private ProjectEncoding(int codePage) : base(encoderShouldEmitUTF8Identifier: true) =>
        _names = GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

    public int NamesCodePage => _names.CodePage;

    public static Encoding Of(int codePage) => codePage == 0 || codePage == UTF8.CodePage ? UTF8 : new ProjectEncoding(codePage);

    public int[] InGame(int code, int[] args) => Renamed(code, args, name => IsUtf8(name) ? name : Moved(name, _names, Utf8Only));

    public int[] InProject(int code, int[] args) => Renamed(code, args, name => Moved(name, Utf8Only, _names));

    private static bool IsUtf8(byte[] name) => Utf8.IsValid(name) && UTF8.GetString(name).AsSpan().ContainsAnyInRange(FirstOfThreeBytes, char.MaxValue);

    private static byte[] Moved(byte[] name, Encoding from, Encoding to)
    {
        try
        {
            string text = from.GetString(name);
            return from.GetBytes(text).AsSpan().SequenceEqual(name) ? to.GetBytes(text) : name;
        }
        catch (Exception ex) when (ex is DecoderFallbackException or EncoderFallbackException) { return name; }
    }

    private static int[] Renamed(int code, int[] args, Func<byte[], byte[]> name)
    {
        if (code != Cmd.MoveEvent || !MoveRoute.MayNameFiles(args)) return args;
        var steps = MoveRoute.StepsFromArgs(args, Latin1);
        if (steps.TrueForAll(step => Ascii.IsValid(step.Text)) || !MoveRoute.WithSteps(args, steps, Latin1).AsSpan().SequenceEqual(args)) return args;
        return MoveRoute.WithSteps(args, steps.Select(step => step with { Text = Latin1.GetString(name(Latin1.GetBytes(step.Text))) }), Latin1);
    }
}
