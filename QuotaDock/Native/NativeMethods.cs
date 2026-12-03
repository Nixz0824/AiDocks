using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace QuotaDock.Native;

internal static class NativeMethods
{
    public const int GwlExStyle = -20;
    public const long WsExToolWindow = 0x00000080L;
    public const long WsExNoActivate = 0x08000000L;
    public const int WmNcHitTest = 0x0084;
    public const int WmDisplayChange = 0x007E;
    public const int HtTransparent = -1;

    [StructLayout(LayoutKind.Sequential)]
    public struct PointL
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern nint GetWindowLongPtr64(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr64(nint window, int index, nint newLong);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out PointL point);

    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwcpDoNotRound = 1;
    private const int DwmwaColorNone = unchecked((int)0xFFFFFFFE);

    public static void ConfigureUtilityWindow(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0)
        {
            return;
        }

        var style = GetWindowLongPtr64(handle, GwlExStyle).ToInt64();
        SetWindowLongPtr64(handle, GwlExStyle, new nint(style | WsExToolWindow | WsExNoActivate));
        var corner = DwmwcpDoNotRound;
        DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref corner, sizeof(int));
        var border = DwmwaColorNone;
        DwmSetWindowAttribute(handle, DwmwaBorderColor, ref border, sizeof(int));
    }

    public static int SignedLowWord(nint value) => unchecked((short)(long)value);
    public static int SignedHighWord(nint value) => unchecked((short)((long)value >> 16));

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool InvalidateRect(nint window, nint rect, bool erase);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateWindow(nint window);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    public readonly record struct DisplayScreen(PixelRect WorkingArea, bool IsPrimary);

    [StructLayout(LayoutKind.Sequential)]
    private struct RectL
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfoStruct
    {
        public int Size;
        public RectL Monitor;
        public RectL Work;
        public uint Flags;
    }

    private delegate bool MonitorEnumProc(nint monitor, nint hdc, nint rect, nint data);

    private const uint MonitorDefaultToNearest = 2;
    private const uint MonitorInfoPrimary = 1;

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(PointL point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfoStruct info);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorEnumProc callback, nint data);

    public static DisplayScreen[] AllScreens()
    {
        var list = new List<DisplayScreen>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            if (TryReadMonitor(monitor, out var screen))
            {
                list.Add(screen);
            }

            return true;
        }, 0);
        return list.ToArray();
    }

    public static DisplayScreen PrimaryScreen()
    {
        var all = AllScreens();
        var primary = all.FirstOrDefault(screen => screen.IsPrimary);
        if (primary.WorkingArea.Width > 0 && primary.WorkingArea.Height > 0)
        {
            return primary;
        }

        return all.Length > 0 ? all[0] : ScreenFromPoint(0, 0);
    }

    public static DisplayScreen ScreenFromPoint(int x, int y)
    {
        var handle = MonitorFromPoint(new PointL { X = x, Y = y }, MonitorDefaultToNearest);
        if (handle != 0 && TryReadMonitor(handle, out var screen))
        {
            return screen;
        }

        return new DisplayScreen(new PixelRect(0, 0, 1920, 1080), true);
    }

    private static bool TryReadMonitor(nint monitor, out DisplayScreen screen)
    {
        var info = new MonitorInfoStruct { Size = Marshal.SizeOf<MonitorInfoStruct>() };
        if (!GetMonitorInfoW(monitor, ref info))
        {
            screen = default;
            return false;
        }

        screen = new DisplayScreen(
            new PixelRect(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom),
            (info.Flags & MonitorInfoPrimary) != 0);
        return true;
    }

    public static void RefreshLayeredWindow(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0)
        {
            return;
        }

        InvalidateRect(handle, 0, false);
        UpdateWindow(handle);
        DwmFlush();
    }
}
