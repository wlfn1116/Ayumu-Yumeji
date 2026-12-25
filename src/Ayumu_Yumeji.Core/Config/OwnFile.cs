using System.Text;

using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Config;

internal static class OwnFile
{
    private const int Tries = 4, WaitMs = 50;

    public static string? Read(string path)
    {
        for (int tries = 1; ; tries++)
            try { return File.Exists(path) ? File.ReadAllText(path) : null; }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
            catch (IOException) when (tries < Tries) { Thread.Sleep(WaitMs); }
    }

    public static void Write(string path, string text)
    {
        if (text.Length == 0)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        SafeWrite.Write(path, Encoding.UTF8.GetBytes(text), keep: 0);
    }

    public static string KeepDamaged(string path)
    {
        string copy = path + ".damaged";
        return TryCopy(path, copy) ? $" The damaged file is kept as {Path.GetFileName(copy)}." : "";
    }

    public static void StartOver(string path, string problem) =>
        Logger.Current.LogWarning($"Could not read {path}: {problem.TrimEnd('.')}.{KeepDamaged(path)}");

    public static bool TryCopy(string from, string to)
    {
        try
        {
            SafeWrite.Copy(from, to, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
