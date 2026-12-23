using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Ayumu_Yumeji.GUI;

internal static class SystemFonts
{
    private const string BundledName = "VL-Gothic-Regular.ttf";

    private static readonly string[] MacFolders = ["/System/Library/Fonts", "/System/Library/Fonts/Supplemental", "/Library/Fonts"];
    private static readonly string[] MacMain = ["ヒラギノ角ゴシック W3.ttc", "ヒラギノ角ゴシック W4.ttc", "Hiragino Sans GB.ttc", "Arial Unicode.ttf"];
    private static readonly string[] MacFallbacks = ["Arial Unicode.ttf", "Apple Symbols.ttf", "AppleSDGothicNeo.ttc", "Hiragino Sans GB.ttc"];
    private static readonly string[] LinuxFallbacks = ["sans-serif:charset=2713", "sans-serif:lang=ko", "sans-serif:lang=zh-cn"];

    private static FontFile? Bundled() =>
        new[] { "Fonts", Path.Combine("..", "Resources", "Fonts") }.Select(folder => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, folder, BundledName)))
            .Where(File.Exists).Select(path => new FontFile(path)).Cast<FontFile?>().FirstOrDefault();

    public static FontFile? Text() => (OperatingSystem.IsMacOS() ? Mac(MacMain).Cast<FontFile?>().FirstOrDefault() : Matched("sans-serif:lang=ja", "ja")) ?? Bundled() ?? Latin();

    public static FontFile? Latin() => OperatingSystem.IsMacOS() ? null : Matched("sans-serif:lang=en", "en");

    public static IEnumerable<FontFile> Fallbacks() =>
        OperatingSystem.IsMacOS() ? Mac(MacFallbacks) : LinuxFallbacks.Select(pattern => Matched(pattern, "")).OfType<FontFile>().Distinct();

    public static FontFile? Fixed() => Bundled() ?? (OperatingSystem.IsMacOS() ? null : Matched("monospace:lang=ja", "ja"));

    public static FontFile? FixedLatin() => null;

    public static FontFile? Icons() => null;

    private static IEnumerable<FontFile> Mac(string[] names) =>
        names.Select(name => MacFolders.SelectMany(folder => new[] { Path.Combine(folder, name), Path.Combine(folder, name.Normalize(NormalizationForm.FormD)) })
            .FirstOrDefault(path => File.Exists(path) && Readable(path, 0))).OfType<string>().Select(path => new FontFile(path));

    private static FontFile? Matched(string pattern, string language)
    {
        try
        {
            var start = new ProcessStartInfo("fc-match") { RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8, UseShellExecute = false };
            foreach (string argument in (ReadOnlySpan<string>)["-s", "-f", "%{file}\t%{index}\t|%{lang}|\n", pattern]) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            string[] lines = process.StandardOutput.ReadToEnd().Split('\n');
            foreach (string line in lines)
                if (line.Split('\t') is [var file, var index, var languages] && (language.Length == 0 || languages.Contains($"|{language}|", StringComparison.Ordinal)) &&
                    int.TryParse(index, out int number) && Readable(file, number & 0xFFFF)) return new FontFile(file, number & 0xFFFF);
        }
        catch (Exception ex) when (ex is Win32Exception or IOException) { }
        return null;
    }

    private static bool Readable(string path, int index)
    {
        try
        {
            using var file = File.OpenRead(path);
            Span<byte> part = stackalloc byte[16];
            uint start = 0;
            file.ReadExactly(part);
            if (part.StartsWith("ttcf"u8))
            {
                file.Position = 12 + index * 4;
                file.ReadExactly(part[..4]);
                start = BinaryPrimitives.ReadUInt32BigEndian(part);
                file.Position = start;
                file.ReadExactly(part);
            }
            int tables = BinaryPrimitives.ReadUInt16BigEndian(part[4..]);
            file.Position = start + 12;
            for (int i = 0; i < tables; i++)
            {
                file.ReadExactly(part);
                if (part.StartsWith("glyf"u8) || part.StartsWith("CFF "u8)) return true;
            }
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
