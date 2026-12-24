using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record MoveStep(int Code, int A = 0, int B = 0, int C = 0, string Text = "")
{
    public const int SwitchOn = 32, SwitchOff = 33, ChangeGraphic = 34, PlaySound = 35;
    internal const int Down = 2, TowardPlayer = 9, FromPlayer = 10, Forward = 11, FaceUp = 12, FaceRight = 13, FaceDown = 14, TurnRight = 16, TurnLeft = 17, TurnAround = 18, FacePlayer = 21, Pause = 23, Jump = 24, Land = 25,
                       DirectionFixOn = 26, DirectionFixOff = 27, Faster = 28, Slower = 29, ThroughOn = 36, ThroughOff = 37, AnimationOff = 38, LessOpaque = 40;

    public bool HasSwitch => Code is SwitchOn or SwitchOff;

    public bool HasText => Code is ChangeGraphic or PlaySound;

    public int[] Values => Code switch { SwitchOn or SwitchOff or ChangeGraphic => [A], PlaySound => [A, B, C], _ => [] };

    public static MoveStep Of(int code, string text, IReadOnlyList<int> values) =>
        new(code, values.Count > 0 ? values[0] : 0, values.Count > 1 ? values[1] : 0, values.Count > 2 ? values[2] : 0, text);

    public static MoveStep New(int code) => code switch
    {
        SwitchOn or SwitchOff => new MoveStep(code, 1),
        PlaySound => new MoveStep(code, 100, 100, 50, Words.Silence),
        _ => new MoveStep(code),
    };
}

public sealed class MoveRoute
{
    public List<MoveStep> Steps { get; init; } = [];
    public bool Repeats { get; set; } = true;
    public bool Skips { get; set; }

    public static readonly string[] StepNames =
    [
        "Move up", "Move right", "Move down", "Move left", "Move upper right", "Move lower right", "Move lower left", "Move upper left",
        "Move at random", "Move toward player", "Move away from player", "1 step forward", "Turn up", "Turn right", "Turn down",
        "Turn left", "Turn 90° right", "Turn 90° left", "Turn 180°", "Turn 90° left or right", "Turn at random", "Turn toward player",
        "Turn away from player", "Wait", "Jump", "Land", "Direction fix ON", "Direction fix OFF", "Increase speed", "Decrease speed",
        "Increase frequency", "Decrease frequency", "Switch ON", "Switch OFF", "Change graphic", "Play SE", "Through ON", "Through OFF",
        "Animation OFF", "Animation ON", "Decrease opacity", "Increase opacity",
    ];

    public static string StepName(int code) => Words.Named(StepNames, code);

    private const int SizeField = 0x0B, StepsField = 0x0C, RepeatsField = 0x15, SkipsField = 0x16;

    public static MoveRoute Read(ReadOnlyMemory<byte>? data, Encoding encoding)
    {
        var raw = LcfIO.ReadStruct(data);
        return new MoveRoute { Steps = ParseSteps(raw.Get(StepsField), encoding), Repeats = raw.Flag(RepeatsField, true), Skips = raw.Flag(SkipsField) };
    }

    public byte[] Write(ReadOnlyMemory<byte>? old, Encoding encoding)
    {
        var raw = LcfIO.ReadStruct(old);
        byte[] steps = StepBytes(Steps, encoding);
        if (steps.Length > 0 || raw.Has(SizeField)) raw.SetInt(SizeField, steps.Length);
        raw.Set(StepsField, steps);
        if (!Repeats || raw.Has(RepeatsField)) raw.SetInt(RepeatsField, Repeats ? 1 : 0);
        if (Skips || raw.Has(SkipsField)) raw.SetInt(SkipsField, Skips ? 1 : 0);
        return LcfIO.StructBytes(raw);
    }

    public const int FirstStepArg = 4;

    public static List<MoveStep> StepsFromArgs(int[] args, Encoding encoding)
    {
        if (args.Length <= FirstStepArg) return [];
        var data = new byte[args.Length - FirstStepArg];
        for (int i = 0; i < data.Length; i++) data[i] = (byte)args[FirstStepArg + i];
        return ParseSteps(data, encoding);
    }

    internal static MoveStep[] Switches(EventCommand c) =>
        MayHold(c.Args, MoveStep.SwitchOn, MoveStep.SwitchOff) ? [.. StepsFromArgs(c.Args, Encoding.Latin1).Where(step => step.HasSwitch)] : [];

    internal static bool MayNameFiles(int[] args) => MayHold(args, MoveStep.ChangeGraphic, MoveStep.PlaySound);

    private static bool MayHold(int[] args, int code, int otherCode)
    {
        for (int i = FirstStepArg; i < args.Length; i++)
            if ((byte)args[i] == code || (byte)args[i] == otherCode) return true;
        return false;
    }

    public static int[] WithSteps(int[] args, IEnumerable<MoveStep> steps, Encoding encoding) =>
        [.. args.AsSpan(0, FirstStepArg), .. ArgsFromSteps(steps, encoding)];

    public static int[] ArgsFromSteps(IEnumerable<MoveStep> steps, Encoding encoding)
    {
        byte[] data = StepBytes(steps, encoding);
        var args = new int[data.Length];
        for (int i = 0; i < data.Length; i++) args[i] = data[i];
        return args;
    }

    public static List<MoveStep> ParseSteps(ReadOnlyMemory<byte>? bytes, Encoding encoding)
    {
        var steps = new List<MoveStep>();
        if (bytes is not { } data) return steps;
        int pos = 0;
        bool Int(out int value) => Ber.TryRead(data.Span, ref pos, out value);
        bool Name(out string text)
        {
            text = "";
            if (!Int(out int length) || (uint)length > (uint)(data.Length - pos)) return false;
            text = encoding.GetString(data.Span.Slice(pos, length));
            pos += length;
            return true;
        }
        while (pos < data.Length)
        {
            if (!Int(out int code)) break;
            var shape = new MoveStep(code);
            string text = "";
            var values = new int[shape.Values.Length];
            bool whole = !shape.HasText || Name(out text);
            for (int i = 0; whole && i < values.Length; i++) whole = Int(out values[i]);
            if (!whole) break;
            steps.Add(MoveStep.Of(code, text, values));
        }
        return steps;
    }

    public static byte[] StepBytes(IEnumerable<MoveStep> steps, Encoding encoding)
    {
        using var ms = new MemoryStream();
        foreach (var step in steps)
        {
            Ber.Write(ms, step.Code);
            if (step.HasText)
            {
                byte[] name = encoding.GetBytes(step.Text);
                Ber.Write(ms, name.Length);
                ms.Write(name);
            }
            foreach (int value in step.Values) Ber.Write(ms, value);
        }
        return ms.ToArray();
    }
}
