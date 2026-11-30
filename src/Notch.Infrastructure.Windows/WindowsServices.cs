using System.Diagnostics;
using System.Runtime.InteropServices;
using Notch.Core;

namespace Notch.Infrastructure.Windows;

public static class WindowsServices
{
    public static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    public static void Reveal(string path) => Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = "/select,\"" + path + "\"", UseShellExecute = true });
    public static bool OpenStickyNotes()
    {
        // Discover the registered AUMID from the public AppsFolder shell namespace, never its private database.
        var type = Type.GetTypeFromProgID("Shell.Application"); if (type is null) return false;
        dynamic? shell = null;
        try
        {
            shell = Activator.CreateInstance(type);
            var folder = shell!.NameSpace("shell:AppsFolder");
            foreach (var item in folder.Items())
            {
                string appId = item.ExtendedProperty("System.AppUserModel.ID") as string ?? "";
                if (appId.StartsWith("Microsoft.MicrosoftStickyNotes_", StringComparison.OrdinalIgnoreCase)) { Open("shell:AppsFolder\\" + appId); return true; }
            }
            return false;
        }
        finally { if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell); }
    }
    public static void SetStartup(bool enabled, string exe)
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup); var path = Path.Combine(folder, "Windows Notch.lnk");
        if (!enabled) { if (File.Exists(path)) File.Delete(path); return; }
        dynamic? shell = null; dynamic? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!); shortcut = shell!.CreateShortcut(path);
            shortcut.TargetPath = exe; shortcut.WorkingDirectory = Path.GetDirectoryName(exe); shortcut.Description = "Windows Notch"; shortcut.Save();
        }
        finally { if (shortcut is not null) Marshal.FinalReleaseComObject(shortcut); if (shell is not null) Marshal.FinalReleaseComObject(shell); }
    }
}

public static class NativeWindow
{
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern nint MonitorFromPoint(System.Drawing.Point point, uint flags);
    [DllImport("user32.dll")] public static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] public static extern nint GetWindow(nint hwnd, uint cmd);
    [DllImport("user32.dll")] public static extern bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, uint attr, out Rect rect, int size);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(nint hwnd);
    public static Screen SelectScreen(string? name)
    {
        var chosen = name is null ? null : Screen.AllScreens.FirstOrDefault(x => x.DeviceName == name);
        // Read the current primary directly rather than retaining a Screen instance
        // from before a dock, resolution change, or primary-display switch.
        var point = chosen is null ? new System.Drawing.Point(0, 0)
            : new System.Drawing.Point(chosen.Bounds.Left + chosen.Bounds.Width / 2, chosen.Bounds.Top + chosen.Bounds.Height / 2);
        return Screen.FromPoint(point);
    }
    public static double Scale(Screen screen)
    {
        var handle = MonitorFromPoint(new(screen.Bounds.Left + 1, screen.Bounds.Top + 1), 2);
        return GetDpiForMonitor(handle, 0, out var dpi, out _) == 0 ? dpi / 96d : 1;
    }
    public static Screen EnsureMonitor(nint hwnd, string? monitor)
    {
        var screen = SelectScreen(monitor); var b = screen.Bounds;
        var target = MonitorFromPoint(new(b.Left + b.Width / 2, b.Top + b.Height / 2), 2);
        if (MonitorFromWindow(hwnd, 2) != target && GetWindowRect(hwnd, out var current))
            SetWindowPos(hwnd, new(-1), b.Left + (b.Width - (current.Right - current.Left)) / 2, b.Top, 0, 0, 0x0011);
        return screen;
    }
    public static void Place(nint hwnd, string? monitor, double width, double height, double topOffset = 0)
    {
        var screen = EnsureMonitor(hwnd, monitor); var b = screen.Bounds;
        // Query the window after moving it: its DPI now belongs to the destination
        // monitor. GetDpiForMonitor is not a DPI-aware placement API.
        var scale = Math.Max(96, GetDpiForWindow(hwnd)) / 96d;
        var w = (int)Math.Round(width * scale); var h = (int)Math.Round(height * scale);
        SetWindowPos(hwnd, new nint(-1), b.Left + (b.Width - w) / 2, b.Top + (int)Math.Round(topOffset * scale), w, h, 0x0010 | 0x0040);
    }
    public static bool ForegroundFullscreen(nint own, string? monitor)
    {
        var hwnd = GetForegroundWindow(); if (hwnd == 0 || hwnd == own || IsIconic(hwnd) || IsZoomed(hwnd)) return false;
        if ((GetWindowLongPtr(hwnd, -16).ToInt64() & 0x00C00000) != 0) return false; // An ordinary maximized app still has a caption.
        var screen = SelectScreen(monitor); var b = screen.Bounds;
        if (DwmGetWindowAttribute(hwnd, 9, out var r, Marshal.SizeOf<Rect>()) != 0 && !GetWindowRect(hwnd, out r)) return false;
        return r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
    }
    public static void SetNoActivate(nint hwnd, bool noActivate)
    {
        var style = GetWindowLongPtr(hwnd, -20).ToInt64();
        style = noActivate ? style | 0x08000000L | 0x80 : style & ~(0x08000000L | 0x80L);
        SetWindowLongPtr(hwnd, -20, new(style));
    }
}
