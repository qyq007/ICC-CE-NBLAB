using System;
using System.Runtime.InteropServices;

namespace ICCNBLab.UI
{
    public struct MonitorBounds
    {
        public int Left;
        public int Top;
        public int Width;
        public int Height;
    }

    /// <summary>全屏窗口与悬浮控制栏用到的少量 Win32 调用。</summary>
    internal static class Native
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;

        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;

        public const int WM_SYSCOMMAND = 0x0112;
        public const int SC_CLOSE = 0xF060;

        private const uint MONITOR_DEFAULTTONEAREST = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT pt);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        /// <summary>取宿主所在显示器（没有宿主窗口时取鼠标所在显示器）的完整边界（物理像素）。</summary>
        public static MonitorBounds GetMonitorForWindowOrCursor(IntPtr preferredWindow)
        {
            try
            {
                IntPtr monitor = IntPtr.Zero;

                if (preferredWindow != IntPtr.Zero)
                    monitor = MonitorFromWindow(preferredWindow, MONITOR_DEFAULTTONEAREST);

                if (monitor == IntPtr.Zero && GetCursorPos(out POINT point))
                    monitor = MonitorFromPoint(point, MONITOR_DEFAULTTONEAREST);

                if (monitor == IntPtr.Zero)
                    monitor = MonitorFromWindow(IntPtr.Zero, MONITOR_DEFAULTTONEAREST);

                var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
                {
                    return new MonitorBounds
                    {
                        Left = info.rcMonitor.Left,
                        Top = info.rcMonitor.Top,
                        Width = info.rcMonitor.Right - info.rcMonitor.Left,
                        Height = info.rcMonitor.Bottom - info.rcMonitor.Top
                    };
                }
            }
            catch
            {
                // 落到下面的兜底值
            }

            return new MonitorBounds { Left = 0, Top = 0, Width = 1920, Height = 1080 };
        }

        /// <summary>给悬浮控制栏加上「不抢焦点、不进 Alt+Tab」的扩展样式。</summary>
        public static void MakeNoActivate(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;

            try
            {
                long style = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
                style |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                SetWindowLongPtr64(hwnd, GWL_EXSTYLE, new IntPtr(style));
            }
            catch
            {
                // 样式设置失败时仍可点击，只是可能抢焦点
            }
        }

        // ─────────────── 结束本进程残留的 WebView2 子进程（降级重建浏览器前用） ───────────────

        private const uint TH32CS_SNAPPROCESS = 0x00000002;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool Process32First(IntPtr snapshot, ref PROCESSENTRY32 entry);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool Process32Next(IntPtr snapshot, ref PROCESSENTRY32 entry);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        /// <summary>
        /// 结束当前进程名下残留的 msedgewebview2.exe。
        /// 首次初始化失败后这些子进程会一直占着用户数据目录，
        /// 不清掉的话兼容参数的重建会因为状态冲突失败。
        /// </summary>
        public static void KillWebView2Children()
        {
            try
            {
                int self = System.Diagnostics.Process.GetCurrentProcess().Id;
                var parentOf = new System.Collections.Generic.Dictionary<int, int>();

                IntPtr snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
                if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1)) return;

                try
                {
                    var entry = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32)) };
                    if (Process32First(snapshot, ref entry))
                    {
                        do
                        {
                            parentOf[(int)entry.th32ProcessID] = (int)entry.th32ParentProcessID;

                            if (!string.Equals(entry.szExeFile, "msedgewebview2.exe", StringComparison.OrdinalIgnoreCase))
                                continue;

                            // 只杀「本进程的后代」，别动别的应用（比如宿主里其它插件、系统里的浏览器）
                            int pid = (int)entry.th32ProcessID;
                            int p = pid;
                            bool descendant = false;
                            for (int depth = 0; depth < 8; depth++)
                            {
                                if (!parentOf.TryGetValue(p, out p)) break;
                                if (p == self) { descendant = true; break; }
                            }

                            // 快照遍历顺序不保证父进程在前，补一轮：父进程链在后面扫到时再判断
                            if (!descendant) continue;

                            try
                            {
                                System.Diagnostics.Process.GetProcessById(pid).Kill();
                            }
                            catch
                            {
                                // 已经退出就算了
                            }
                        }
                        while (Process32Next(snapshot, ref entry));
                    }
                }
                finally
                {
                    CloseHandle(snapshot);
                }

                // 第二轮：快照里后出现的父进程补齐后再补杀漏网的
                var survivors = System.Diagnostics.Process.GetProcessesByName("msedgewebview2");
                foreach (var proc in survivors)
                {
                    try
                    {
                        int p = proc.Id;
                        bool descendant = false;
                        for (int depth = 0; depth < 8; depth++)
                        {
                            if (!parentOf.TryGetValue(p, out p)) break;
                            if (p == self) { descendant = true; break; }
                        }
                        if (descendant) proc.Kill();
                    }
                    catch
                    {
                        // 忽略
                    }
                    finally
                    {
                        proc.Dispose();
                    }
                }
            }
            catch
            {
                // 杀失败不阻塞初始化流程
            }
        }
    }
}
