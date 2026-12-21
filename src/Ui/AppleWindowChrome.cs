using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace WeGameShoutTool.Ui
{
    /// <summary>
    /// 负责 Windows 10/11 原生窗口质感集成：圆角、深浅色沉浸式标题栏属性、阴影与最大化工作区修正。
    /// </summary>
    internal static class AppleWindowChromeHelper
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        private const int DWMWCP_ROUND = 2;
        private const int DWMSBT_DISABLE = 1;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS pMarInset);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int value);

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int Left;
            public int Right;
            public int Top;
            public int Bottom;
        }

        public static void EnablePerMonitorDpi()
        {
            try
            {
                // PROCESS_PER_MONITOR_DPI_AWARE = 2
                SetProcessDpiAwareness(2);
                return;
            }
            catch
            {
            }
            try
            {
                SetProcessDPIAware();
            }
            catch
            {
            }
        }

        public static void ApplyNativeChrome(Window window, AppleThemeMode mode)
        {
            if (window == null)
            {
                return;
            }
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            try
            {
                int dark = mode == AppleThemeMode.Dark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

                // Round corners natively on Windows 11
                int corner = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

                // Subtle hairline border matching theme
                int borderRgb = mode == AppleThemeMode.Dark
                    ? MakeColorRef(64, 64, 68)
                    : MakeColorRef(212, 212, 218);
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderRgb, sizeof(int));

                // Keep crisp native window shadow while rendering our own macOS surfaces cleanly
                MARGINS margins = new MARGINS { Left = 0, Right = 0, Top = 0, Bottom = 1 };
                DwmExtendFrameIntoClientArea(hwnd, ref margins);

                int backdrop = DWMSBT_DISABLE;
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
            }
            catch
            {
                // Gracefully degrade on Windows 7/8/older Win10
            }
        }

        public static void HookMaximizeBoundsFix(Window window)
        {
            if (window == null)
            {
                return;
            }
            window.SourceInitialized += delegate
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(window).Handle;
                    if (hwnd == IntPtr.Zero)
                    {
                        return;
                    }
                    HwndSource source = HwndSource.FromHwnd(hwnd);
                    if (source != null)
                    {
                        source.AddHook(WindowProc);
                    }
                }
                catch
                {
                }
            };
        }

        private const int WM_GETMINMAXINFO = 0x0024;

        private static IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_GETMINMAXINFO)
            {
                MINMAXINFO mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
                IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                if (monitor != IntPtr.Zero)
                {
                    MONITORINFO mi = new MONITORINFO();
                    mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                    if (GetMonitorInfo(monitor, ref mi))
                    {
                        mmi.ptMaxPosition.x = Math.Abs(mi.rcWork.left - mi.rcMonitor.left);
                        mmi.ptMaxPosition.y = Math.Abs(mi.rcWork.top - mi.rcMonitor.top);
                        mmi.ptMaxSize.x = Math.Abs(mi.rcWork.right - mi.rcWork.left);
                        mmi.ptMaxSize.y = Math.Abs(mi.rcWork.bottom - mi.rcWork.top);
                    }
                }
                Marshal.StructureToPtr(mmi, lParam, true);
            }
            return IntPtr.Zero;
        }

        private const int MONITOR_DEFAULTTONEAREST = 2;

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr handle, int flags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        private static int MakeColorRef(byte r, byte g, byte b)
        {
            return r | (g << 8) | (b << 16);
        }
    }
}
