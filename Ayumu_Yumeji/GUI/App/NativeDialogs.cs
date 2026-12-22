namespace Ayumu_Yumeji.GUI;

internal static partial class NativeDialogs
{
    private static readonly (string Name, string Spec) AllFiles = ("All files (*.*)", "*.*");

    public static Queue<string> Scripted { get; } = new();

    private static bool TakeScripted(out string path) => Scripted.TryDequeue(out path!);

    public static bool PickFolder(string? initial, out string path) => TakeScripted(out path) || AskFolder(initial, out path);

    public static bool PickFile(string? initial, string name, string spec, out string path) =>
        TakeScripted(out path) || AskFile(initial, [(name, spec), AllFiles], out path);

    public static bool SaveAnyFile(string? folder, string name, out string path) =>
        TakeScripted(out path) || AskSave(folder, name, [AllFiles], "", out path, out _);

    public static bool SavePngFile(string? folder, string name, out string path) =>
        TakeScripted(out path) || AskSave(folder, name, [("PNG image (*.png)", "*.png"), AllFiles], "png", out path, out _);

    public static bool SaveTextFile(string? folder, string name, out string path) =>
        TakeScripted(out path) || AskSave(folder, name, [("Text file (*.txt)", "*.txt"), AllFiles], "txt", out path, out _);

    public static bool SaveTypedFile(string? folder, string name, (string Name, string Spec)[] types, out string path, out int type)
    {
        type = 0;
        return TakeScripted(out path) || AskSave(folder, name, types, "", out path, out type);
    }

    private static partial bool AskFolder(string? initial, out string path);
    private static partial bool AskFile(string? initial, (string Name, string Spec)[] types, out string path);
    private static partial bool AskSave(string? folder, string name, (string Name, string Spec)[] types, string extension, out string path, out int type);
    public static partial void ShowError(string text, string caption);
}
