using System.Diagnostics;
using System.Text;

namespace Ayumu_Yumeji.GUI;

internal sealed class FrameTimes : IDisposable
{
    private readonly string _file;
    private readonly long _start = Stopwatch.GetTimestamp();
    private readonly StringBuilder _lines = new();

    private FrameTimes(string file) => _file = file;

    public static FrameTimes? Asked() => Environment.GetEnvironmentVariable("AYUMU_FRAME_TIMES") is { } file ? new FrameTimes(file) : null;

    public void Add(long began, long built, long rendered) =>
        _lines.Append($"{Stopwatch.GetElapsedTime(_start, began).TotalSeconds:0.000} {Stopwatch.GetElapsedTime(began, built).TotalMilliseconds:0.000} ")
              .Append($"{Stopwatch.GetElapsedTime(built, rendered).TotalMilliseconds:0.000}\n");

    public void Dispose() => File.WriteAllText(_file, _lines.ToString());
}
