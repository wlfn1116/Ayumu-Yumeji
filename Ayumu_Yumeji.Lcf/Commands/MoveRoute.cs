using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record MoveStep(int Code, int A = 0, int B = 0, int C = 0, string Text = "")
{
    public const int SwitchOn = 32, SwitchOff = 33, ChangeGraphic = 34, PlaySound = 35;

    public bool HasSwitch => Code is SwitchOn or SwitchOff;

    public static MoveStep New(int code) => code switch
    {
        SwitchOn or SwitchOff => new MoveStep(code, 1),
        PlaySound => new MoveStep(code, 100, 100, 50, "(OFF)"),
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

    public static string StepName(int code) => code >= 0 && code < StepNames.Length ? StepNames[code] : code.ToString();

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

    public static List<MoveStep> StepsFromArgs(int[] args, int start, Encoding encoding)
    {
        if (start >= args.Length) return [];
        var data = new byte[args.Length - start];
        for (int i = 0; i < data.Length; i++) data[i] = (byte)args[start + i];
        return ParseSteps(data, encoding);
    }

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
            int a = 0, b = 0, c = 0;
            string text = "";
            bool whole = code switch
            {
                MoveStep.SwitchOn or MoveStep.SwitchOff => Int(out a),
                MoveStep.ChangeGraphic => Name(out text) && Int(out a),
                MoveStep.PlaySound => Name(out text) && Int(out a) && Int(out b) && Int(out c),
                _ => true,
            };
            if (!whole) break;
            steps.Add(new MoveStep(code, a, b, c, text));
        }
        return steps;
    }

    public static byte[] StepBytes(IEnumerable<MoveStep> steps, Encoding encoding)
    {
        using var ms = new MemoryStream();
        foreach (var step in steps)
        {
            Ber.Write(ms, step.Code);
            if (step.Code is MoveStep.ChangeGraphic or MoveStep.PlaySound)
            {
                byte[] name = encoding.GetBytes(step.Text);
                Ber.Write(ms, name.Length);
                ms.Write(name);
            }
            if (step.Code is MoveStep.SwitchOn or MoveStep.SwitchOff or MoveStep.ChangeGraphic or MoveStep.PlaySound) Ber.Write(ms, step.A);
            if (step.Code == MoveStep.PlaySound)
            {
                Ber.Write(ms, step.B);
                Ber.Write(ms, step.C);
            }
        }
        return ms.ToArray();
    }
}
