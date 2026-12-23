using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class RuntimeLimits
{
    private sealed record Exe((bool, Build)? Engine, int Maniac, int Stated, bool StatDelimiter, bool Italian, bool IsEasyRpg = false)
    {
        public static Exe? Read(string path)
        {
            try { return PeFile.Read(File.ReadAllBytes(path)) is { } file ? Of(file) : null; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        }

        private static Exe Of(PeFile file)
        {
            if (file.Info.IndexOf(Encoding.Unicode.GetBytes("EasyRPG Player")) >= 0) return new(null, 0, 0, false, false, true);
            int stated = StatedManiac(file.Info);
            var (engine, maniac) = EngineOf(file, VersionIn(file.Info));
            bool statDelimiter = file.Code switch
            {
                0x9CC00 => file.HoldsCode(0x07DAA6, "XXX"), 0xC8E00 => file.HoldsCode(0x09D279, "XXX"), 0xC9000 => file.HoldsCode(0x09C5AD, "XXX"), _ => false,
            };
            return new(engine, stated > 0 ? stated : maniac, stated, statDelimiter, file.Code == 0xC8E00 && file.HoldsCode(0x08EBE0, "NoTitolo"));
        }

        private static int[]? VersionIn(ReadOnlySpan<byte> info)
        {
            if (info.IndexOf((ReadOnlySpan<byte>)[0xBD, 0x04, 0xEF, 0xFE]) is not (>= 0 and var sign) || sign + 24 > info.Length) return null;
            int high = BitConverter.ToInt32(info[(sign + 16)..]), low = BitConverter.ToInt32(info[(sign + 20)..]);
            return [high >> 16 & 0xFF, high & 0xFF, low >> 16 & 0xFF, low & 0xFF];
        }

        private static int StatedManiac(ReadOnlySpan<byte> info)
        {
            if (info.IndexOf(Encoding.Unicode.GetBytes("Maniacs, v")) is not (>= 0 and var mark)) return 0;
            var after = info[(mark + 20)..];
            string digits = Encoding.Unicode.GetString(after[..Math.Min(12, after.Length & ~1)]);
            return int.TryParse(string.Concat(digits.Where(char.IsAsciiDigit)), out int number) ? number : 0;
        }

        private static ((bool, Build)? Engine, int Maniac) EngineOf(PeFile file, int[]? version)
        {
            if (version == null)
                return (file.Logos switch
                {
                    3 => (false, Build.Legacy),
                    1 when file.Code > 0xB0000 => (true, file.Code >= 0xC7400 ? Build.Updated : Build.Legacy),
                    1 => (false, Build.Updated),
                    _ => null,
                }, 0);
            bool hacked = version is [1, 1, 2, 1];
            if (file.Logos == 0) return hacked && file is { Code: 0, Cherry: 0 } ? ((true, Build.English), RewrittenManiac) : (null, 0);
            if (file.Logos != 1) return (null, 0);
            (bool, Build)? engine = (version[0], version[1], version[2]) switch
            {
                (1, 6, _) => (false, Build.English),
                (1, 0, < 5) => (true, Build.Legacy),
                (1, 0, _) => (true, Build.Updated),
                (1, 1, _) => (true, Build.English),
                _ => null,
            };
            return (engine, hacked && (file.Geep > 0 || file.Cherry > 0x10000) ? OldManiac : 0);
        }
    }
}
