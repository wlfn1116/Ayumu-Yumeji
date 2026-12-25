using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

[SupportedOSPlatform("windows")]
internal static partial class NativeDialogs
{
    // IFileDialog needs an STA thread. Program.Main runs on one.
    private static partial bool AskFolder(string? initial, out string path) =>
        Pick(FosPickFolders | FosForceFileSystem | FosPathMustExist, initial, null, out path);

    private static partial bool AskFile(string? initial, (string Name, string Spec)[] types, out string path) =>
        Pick(FosForceFileSystem | FosPathMustExist | FosFileMustExist, initial, Filters(types), out path);

    private static partial bool AskSave(string? folder, string name, (string Name, string Spec)[] types, string extension, out string path, out int type)
    {
        int chosen = 0;
        bool picked = Show(ClsidFileSaveDialog, FosOverwritePrompt | FosForceFileSystem | FosPathMustExist, Filters(types),
                           dialog =>
                           {
                               if (extension.Length > 0) dialog.SetDefaultExtension(extension);
                               SetFolder(dialog, folder);
                               dialog.SetFileName(name);
                           }, out path,
                           dialog =>
                           {
                               dialog.GetFileTypeIndex(out uint index);
                               chosen = (int)index - 1;
                           });
        type = Math.Clamp(chosen, 0, types.Length - 1);
        return picked;
    }

    private static FilterSpec[] Filters((string Name, string Spec)[] types) => [.. types.Select(type => new FilterSpec { Name = type.Name, Spec = type.Spec })];

    public static partial void ShowError(string text) =>
        MessageBoxW(GetActiveWindow(), text, AppInfo.Name, MbOk | MbIconError);

    private static bool Pick(uint options, string? initial, FilterSpec[]? filters, out string path) =>
        Show(ClsidFileOpenDialog, options, filters, dialog => ApplyInitial(dialog, initial), out path);

    [UnconditionalSuppressMessage("Trimming", "IL2050",
        Justification = "IFileDialog and IShellItem are rooted below.")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(IFileDialog))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(IShellItem))]
    private static bool Show(Guid kind, uint options, FilterSpec[]? filters, Action<IFileDialog> prepare, out string path,
                             Action<IFileDialog>? read = null)
    {
        path = string.Empty;
        var clsid = kind;
        var iid = IidFileDialog;
        int made = CoCreateInstance(ref clsid, IntPtr.Zero, ClsctxInprocServer, ref iid, out IFileDialog dialog);
        if (made < 0)
            return Failed(Marshal.GetExceptionForHR(made));

        try
        {
            dialog.GetOptions(out uint current);
            dialog.SetOptions(current | options);
            if (filters != null)
                dialog.SetFileTypes((uint)filters.Length, filters);
            prepare(dialog);

            int shown = dialog.Show(GetActiveWindow());
            if (shown != 0)
                return shown != Cancelled && Failed(Marshal.GetExceptionForHR(shown));
            read?.Invoke(dialog);

            dialog.GetResult(out IShellItem item);
            try
            {
                item.GetDisplayName(SigdnFileSysPath, out IntPtr name);
                if (name == IntPtr.Zero)
                    return false;
                try { path = Marshal.PtrToStringUni(name) ?? string.Empty; }
                finally { Marshal.FreeCoTaskMem(name); }
                return path.Length > 0;
            }
            finally { Marshal.ReleaseComObject(item); }
        }
        // A failed HRESULT can also come back as the exception the runtime maps it to.
        catch (Exception ex) when (ex is COMException or ArgumentException or UnauthorizedAccessException or IOException)
        {
            return Failed(ex);
        }
        finally { Marshal.ReleaseComObject(dialog); }
    }

    private static bool Failed(Exception? why)
    {
        Logger.Current.LogError($"Could not open the file window: {why?.Message}");
        return false;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2050",
        Justification = "IShellItem is rooted on Show.")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(IShellItem))]
    private static void ApplyInitial(IFileDialog dialog, string? initial)
    {
        if (string.IsNullOrWhiteSpace(initial))
            return;

        bool isFile = File.Exists(initial);
        string? folder = Directory.Exists(initial) ? initial : Path.GetDirectoryName(initial);
        if (isFile)
            dialog.SetFileName(Path.GetFileName(initial));
        SetFolder(dialog, folder);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2050",
        Justification = "IShellItem is rooted on Show.")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(IShellItem))]
    private static void SetFolder(IFileDialog dialog, string? folder)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            return;

        var iid = IidShellItem;
        if (SHCreateItemFromParsingName(folder, IntPtr.Zero, ref iid, out IShellItem item) < 0)
            return;
        try { dialog.SetFolder(item); }
        finally { Marshal.ReleaseComObject(item); }
    }

    private static readonly Guid ClsidFileOpenDialog = new("dc1c5a9c-e88a-4dde-a5a1-60f82a20aef7");
    private static readonly Guid ClsidFileSaveDialog = new("c0b4e2f3-ba21-4773-8dba-335ec946eb8b");
    private static readonly Guid IidFileDialog = new("42f85136-db7e-439c-85f1-e4075d135fc8");
    private static readonly Guid IidShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");

    private const int Cancelled = unchecked((int)0x800704C7);
    private const uint ClsctxInprocServer = 1;
    private const uint FosOverwritePrompt = 0x2;
    private const uint FosPickFolders = 0x20;
    private const uint FosForceFileSystem = 0x40;
    private const uint FosPathMustExist = 0x800;
    private const uint FosFileMustExist = 0x1000;
    private const uint SigdnFileSysPath = 0x80058000;
    private const uint MbOk = 0x0;
    private const uint MbIconError = 0x10;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FilterSpec
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string Name;
        [MarshalAs(UnmanagedType.LPWStr)] public string Spec;
    }

    // Methods must stay in vtable order, IModalWindow first, then IFileDialog. The members the open and save
    // dialogs add after it are left out because nothing calls them.
    [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr owner);
        void SetFileTypes(uint count, [MarshalAs(UnmanagedType.LPArray)] FilterSpec[] filters);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(IntPtr events, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem item);
        void SetFolder(IShellItem item);
        void GetFolder(out IShellItem item);
        void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void GetResult(out IShellItem item);
        void AddPlace(IShellItem item, int place);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
        void Close(int result);
        void SetClientGuid(ref Guid guid);
        void ClearClientData();
        void SetFilter(IntPtr filter);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint form, out IntPtr name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IFileDialog dialog);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
}
