using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;

namespace WeGameShoutTool.Ui
{
    /// <summary>
    /// 单实例与端口冲突协调器：
    /// 1. 使用命名 Mutex + 同名/同标题进程 + 27777 监听 PID 精准识别已有本软件实例（兼容旧版 exe 与改名 exe）。
    /// 2. 检测到已有本软件正在运行时弹窗询问「已经有软件在运行，是否强制关闭？」：
    ///    - 点「取消」：把已有窗口还原并拉到最前台展现给用户，退出当前进程。
    ///    - 点「是」：强制关闭旧实例，等待端口 27777 释放后继续启动当前实例。
    /// 3. 支持 --elevate-restart 提权重启静默交接，避免管理员重开时误弹窗。
    /// </summary>
    internal sealed class SingleInstanceGuard : IDisposable
    {
        public const string ElevateRestartArg = "--elevate-restart";
        private const string MutexName = @"Local\WeGameShoutTool.SingleInstance.v1";
        private const string ProductProcessPrefix = "WAGAME喊话自定义工具";
        private const string ProductTitlePrefix = "WAGAME 喊话自定义工具";
        private const string LegacyProcessPrefix = "WeGame喊话自定义工具";
        private const string LegacyTitlePrefix = "WeGame 喊话自定义工具";
        private const int SyncPort = 27777;

        private static bool MatchesProductProcessName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.StartsWith(ProductProcessPrefix, StringComparison.OrdinalIgnoreCase)
                || name.StartsWith(LegacyProcessPrefix, StringComparison.OrdinalIgnoreCase);
        }

        private static bool MatchesProductWindowTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return false;
            return title.StartsWith(ProductTitlePrefix, StringComparison.OrdinalIgnoreCase)
                || title.StartsWith(LegacyTitlePrefix, StringComparison.OrdinalIgnoreCase);
        }

        private Mutex mutex;
        private bool ownsMutex;

        public static bool IsElevateRestart(string[] args)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], ElevateRestartArg, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public static SingleInstanceGuard TryAcquireOrHandleConflict(string[] args, out bool shouldExit)
        {
            shouldExit = false;
            SingleInstanceGuard guard = new SingleInstanceGuard();
            bool elevateRestart = IsElevateRestart(args);

            // Fast path: if this is an elevated relaunch, wait quietly for the old parent to exit first
            if (elevateRestart)
            {
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(3500);
                while (DateTime.UtcNow < deadline)
                {
                    if (guard.TryCreateAndAcquireMutex() && !HasOtherRunningAppProcesses() && IsPortFree(SyncPort))
                    {
                        return guard;
                    }
                    Thread.Sleep(120);
                }
            }

            bool acquired = guard.TryCreateAndAcquireMutex();
            List<Process> existing = FindExistingAppProcesses();

            // Check if no mutex conflict AND no existing same-app process AND port is free
            if (acquired && existing.Count == 0 && IsPortFree(SyncPort))
            {
                return guard;
            }

            // If port is occupied by a completely unrelated app (no mutex conflict and no matching process),
            // let the main window open and display the exact third-party port conflict warning.
            if (acquired && existing.Count == 0 && !IsPortFree(SyncPort))
            {
                int ownerPid = GetTcpListenerPid(SyncPort);
                if (ownerPid <= 0 || !IsLikelyOurProcess(ownerPid))
                {
                    return guard;
                }
                try
                {
                    Process p = Process.GetProcessById(ownerPid);
                    if (p.Id != Process.GetCurrentProcess().Id) existing.Add(p);
                    else p.Dispose();
                }
                catch
                {
                }
            }

            // Existing instance of THIS software is running!
            try
            {
                Version selfVer = VersionAuthority.GetCurrentAppVersion();
                bool anyNewerRunning = false;
                bool anyOlderRunning = false;
                bool anySameOrUnknownRunning = false;
                string oldestDetectedVer = null;

                foreach (Process p in existing)
                {
                    Version runVer = VersionAuthority.TryReadProcessVersion(p);
                    if (runVer != null)
                    {
                        int cmp = runVer.CompareTo(selfVer);
                        if (cmp > 0)
                        {
                            anyNewerRunning = true;
                        }
                        else if (cmp < 0)
                        {
                            anyOlderRunning = true;
                            oldestDetectedVer = VersionAuthority.FormatShortVersion(runVer);
                        }
                        else
                        {
                            anySameOrUnknownRunning = true;
                        }
                    }
                    else
                    {
                        anySameOrUnknownRunning = true;
                    }
                }

                // Rule 1: NEVER let an older build kill a running newer build; always bring newer to foreground.
                if (anyNewerRunning)
                {
                    BringExistingToForeground(existing);
                    guard.Dispose();
                    shouldExit = true;
                    return null;
                }

                // Rule 2: Newer build automatically force-closes running older build(s) and takes over seamlessly.
                if (anyOlderRunning && !anySameOrUnknownRunning)
                {
                    string upgradeKillError;
                    bool closedOld = TerminateExistingInstances(existing, out upgradeKillError);
                    if (!closedOld)
                    {
                        BringExistingToForeground(FindExistingAppProcesses());
                        MessageBox.Show(
                            "检测到旧版本（V" + (oldestDetectedVer ?? "未知") + "）正在运行，但无法自动关闭：\r\n"
                            + (upgradeKillError ?? "权限不足或进程无响应。")
                            + "\r\n\r\n请先手动关闭旧版本后重新打开新版。",
                            "WAGAME 喊话自定义工具",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                        guard.Dispose();
                        shouldExit = true;
                        return null;
                    }

                    DateTime upgradeWaitEnd = DateTime.UtcNow.AddMilliseconds(4500);
                    while (DateTime.UtcNow < upgradeWaitEnd)
                    {
                        if (!guard.ownsMutex) guard.TryCreateAndAcquireMutex();
                        if (IsPortFree(SyncPort) && guard.ownsMutex) break;
                        Thread.Sleep(100);
                    }

                    VersionAuthority.PendingUpgradeNotice = "已强制关闭旧版本（V" + (oldestDetectedVer ?? "未知")
                        + "）并自动升级至 V" + ToolCompatibility.ToolVersion + "，新版本已设为默认主版本。";
                    return guard;
                }

                // Rule 3: Same-version instance hidden in system tray OR redirected from an older build
                //         -> smoothly restore/bring the running instance to foreground without asking to kill it.
                if (!elevateRestart && (VersionAuthority.HasRedirectedArg(args) || !HasVisibleMainWindow(existing)))
                {
                    bool signaled = DesktopIntegration.TrySignalShowMain();
                    if (!signaled)
                    {
                        BringExistingToForeground(existing);
                        if (!HasVisibleMainWindow(existing))
                        {
                            MessageBox.Show(
                                "软件已在后台运行（可能在系统托盘或以管理员权限运行）。\r\n请点击右下角托盘图标打开主页。",
                                "WAGAME 喊话自定义工具",
                                MessageBoxButton.OK,
                                MessageBoxImage.Information);
                        }
                    }
                    guard.Dispose();
                    shouldExit = true;
                    return null;
                }

                // Rule 4: Same-version visible window -> ask user (Cancel=bring forward / Yes=restart).
                bool forceClose = ShowConflictChoiceDialog(existing);
                if (!forceClose)
                {
                    // Cancel: bring existing window to foreground and exit this new instance
                    BringExistingToForeground(existing);
                    guard.Dispose();
                    shouldExit = true;
                    return null;
                }

                // OK ("是"): close/kill existing instances and take over
                string killError;
                bool closedAll = TerminateExistingInstances(existing, out killError);
                if (!closedAll)
                {
                    BringExistingToForeground(FindExistingAppProcesses());
                    MessageBox.Show(
                        "无法强制关闭已运行的窗口：\r\n" + (killError ?? "权限不足或进程无响应。")
                        + "\r\n\r\n已尝试将原有窗口拉到最前台，请先手动关闭后再重开。",
                        "WAGAME 喊话自定义工具",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    guard.Dispose();
                    shouldExit = true;
                    return null;
                }

                // Wait briefly for OS to release Mutex and TCP port 27777
                DateTime waitEnd = DateTime.UtcNow.AddMilliseconds(4000);
                while (DateTime.UtcNow < waitEnd)
                {
                    if (!guard.ownsMutex)
                    {
                        guard.TryCreateAndAcquireMutex();
                    }
                    if (IsPortFree(SyncPort) && guard.ownsMutex)
                    {
                        break;
                    }
                    Thread.Sleep(100);
                }

                return guard;
            }
            finally
            {
                DisposeList(existing);
            }
        }

        private static bool ShowConflictChoiceDialog(List<Process> existing)
        {
            bool result = false;
            try
            {
                Window dlg = new Window
                {
                    Title = "WAGAME 喊话自定义工具",
                    Width = 420,
                    SizeToContent = SizeToContent.Height,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = System.Windows.Media.Brushes.Transparent,
                    Topmost = true,
                    ShowInTaskbar = true,
                    ResizeMode = ResizeMode.NoResize
                };

                System.Windows.Controls.Border card = new System.Windows.Controls.Border
                {
                    Background = System.Windows.Media.Brushes.White,
                    BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(26, 0, 0, 0)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(18),
                    Padding = new Thickness(24, 22, 24, 20),
                    Margin = new Thickness(16),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        BlurRadius = 24,
                        ShadowDepth = 6,
                        Opacity = 0.16,
                        Color = System.Windows.Media.Colors.Black
                    }
                };

                System.Windows.Controls.StackPanel stack = new System.Windows.Controls.StackPanel();
                stack.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = "已经有软件在运行，是否强制关闭？",
                    FontFamily = new System.Windows.Media.FontFamily("Noto Sans SC, Microsoft YaHei UI"),
                    FontSize = 16.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(29, 29, 31)),
                    Margin = new Thickness(0, 0, 0, 8)
                });

                string pidText = existing != null && existing.Count > 0 ? "（PID " + existing[0].Id + "）" : string.Empty;
                stack.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = "检测到本地同步窗口正在运行" + pidText + "。\n点击“取消”将把已有窗口拉到最前台；点击“是”将关闭旧窗口并重新启动当前窗口。",
                    FontFamily = new System.Windows.Media.FontFamily("Noto Sans SC, Microsoft YaHei UI"),
                    FontSize = 12.5,
                    LineHeight = 19,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 110, 115)),
                    Margin = new Thickness(0, 0, 0, 20)
                });

                System.Windows.Controls.StackPanel btnRow = new System.Windows.Controls.StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right
                };

                System.Windows.Controls.Button cancelBtn = BuildPillButton("取消", false, delegate
                {
                    result = false;
                    dlg.Close();
                });
                cancelBtn.IsCancel = true;
                cancelBtn.IsDefault = true;
                cancelBtn.Margin = new Thickness(0, 0, 10, 0);

                System.Windows.Controls.Button yesBtn = BuildPillButton("是", true, delegate
                {
                    result = true;
                    dlg.Close();
                });

                btnRow.Children.Add(cancelBtn);
                btnRow.Children.Add(yesBtn);
                stack.Children.Add(btnRow);
                card.Child = stack;
                dlg.Content = card;
                card.MouseLeftButtonDown += delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
                {
                    if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) dlg.DragMove();
                };
                dlg.ShowDialog();
                return result;
            }
            catch
            {
                MessageBoxResult fallback = MessageBox.Show(
                    "已经有软件在运行，是否强制关闭？",
                    "WAGAME 喊话自定义工具",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question,
                    MessageBoxResult.No);
                return fallback == MessageBoxResult.Yes;
            }
        }

        private static System.Windows.Controls.Button BuildPillButton(string text, bool primary, Action onClick)
        {
            System.Windows.Controls.Button btn = new System.Windows.Controls.Button
            {
                Content = text,
                MinWidth = 84,
                Height = 32,
                Padding = new Thickness(18, 0, 18, 0),
                FontFamily = new System.Windows.Media.FontFamily("Noto Sans SC, Microsoft YaHei UI"),
                FontSize = 13,
                FontWeight = primary ? FontWeights.Medium : FontWeights.Normal,
                Cursor = System.Windows.Input.Cursors.Hand,
                Foreground = primary
                    ? System.Windows.Media.Brushes.White
                    : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(29, 29, 31)),
                Background = primary
                    ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 113, 227))
                    : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 245, 247)),
                BorderThickness = new Thickness(0)
            };
            btn.Template = System.Windows.Markup.XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>"
                + "<Border x:Name='B' CornerRadius='16' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>"
                + "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>"
                + "</Border>"
                + "<ControlTemplate.Triggers>"
                + "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Opacity' Value='0.88'/></Trigger>"
                + "<Trigger Property='IsPressed' Value='True'><Setter TargetName='B' Property='Opacity' Value='0.75'/></Trigger>"
                + "</ControlTemplate.Triggers>"
                + "</ControlTemplate>") as System.Windows.Controls.ControlTemplate;
            btn.Click += delegate { onClick(); };
            return btn;
        }

        private bool TryCreateAndAcquireMutex()
        {
            if (ownsMutex) return true;
            try
            {
                if (mutex == null)
                {
                    bool createdNew;
                    mutex = new Mutex(true, MutexName, out createdNew);
                    ownsMutex = createdNew;
                    if (createdNew) return true;
                }
                // Wait 0ms just in case previous holder exited or abandoned the mutex
                try
                {
                    ownsMutex = mutex.WaitOne(0, false);
                }
                catch (AbandonedMutexException)
                {
                    ownsMutex = true;
                }
                return ownsMutex;
            }
            catch
            {
                return false;
            }
        }

        public void Dispose()
        {
            if (mutex != null)
            {
                if (ownsMutex)
                {
                    try { mutex.ReleaseMutex(); } catch { }
                    ownsMutex = false;
                }
                try { mutex.Dispose(); } catch { }
                mutex = null;
            }
        }

        private static bool HasOtherRunningAppProcesses()
        {
            List<Process> list = FindExistingAppProcesses();
            bool any = list.Count > 0;
            DisposeList(list);
            return any;
        }

        private static List<Process> FindExistingAppProcesses()
        {
            List<Process> matches = new List<Process>();
            HashSet<int> seenPids = new HashSet<int>();
            int selfPid = Process.GetCurrentProcess().Id;

            // 1. Check exact listener PID on port 27777 first
            int listenerPid = GetTcpListenerPid(SyncPort);
            if (listenerPid > 0 && listenerPid != selfPid && IsLikelyOurProcess(listenerPid))
            {
                try
                {
                    Process p = Process.GetProcessById(listenerPid);
                    if (seenPids.Add(p.Id)) matches.Add(p);
                    else p.Dispose();
                }
                catch { }
            }

            // 2. Scan all processes matching product name or main window title prefix (handles renamed exe / legacy builds)
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    bool keep = false;
                    try
                    {
                        if (p.Id != selfPid && !seenPids.Contains(p.Id))
                        {
                            string name = p.ProcessName ?? string.Empty;
                            string title = string.Empty;
                            try { title = p.MainWindowTitle ?? string.Empty; } catch { }
                            if (MatchesProductProcessName(name) || MatchesProductWindowTitle(title))
                            {
                                seenPids.Add(p.Id);
                                matches.Add(p);
                                keep = true;
                            }
                        }
                    }
                    catch { }
                    if (!keep)
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            catch { }

            return matches;
        }

        private static bool IsLikelyOurProcess(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    string name = p.ProcessName ?? string.Empty;
                    if (MatchesProductProcessName(name)) return true;
                    string title = p.MainWindowTitle ?? string.Empty;
                    if (MatchesProductWindowTitle(title)) return true;
                    IntPtr hwnd = FindTopWindowForProcess(pid);
                    if (hwnd != IntPtr.Zero)
                    {
                        string winText = GetWindowTextSafe(hwnd);
                        if (MatchesProductWindowTitle(winText)) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool TerminateExistingInstances(List<Process> processes, out string error)
        {
            error = null;
            if (processes == null || processes.Count == 0) return true;

            // Graceful close first
            foreach (Process p in processes)
            {
                try
                {
                    if (!p.HasExited)
                    {
                        p.CloseMainWindow();
                    }
                }
                catch { }
            }

            DateTime graceEnd = DateTime.UtcNow.AddMilliseconds(1500);
            while (DateTime.UtcNow < graceEnd)
            {
                bool anyAlive = false;
                foreach (Process p in processes)
                {
                    try { if (!p.HasExited) { anyAlive = true; break; } } catch { }
                }
                if (!anyAlive) return true;
                Thread.Sleep(100);
            }

            // Force kill any remaining
            foreach (Process p in processes)
            {
                try
                {
                    if (!p.HasExited)
                    {
                        p.Kill();
                        if (!p.WaitForExit(4000))
                        {
                            error = "进程 PID " + p.Id + " 未在预期时间内退出。";
                            return false;
                        }
                    }
                }
                catch (InvalidOperationException)
                {
                    // Already exited
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    error = "旧窗口可能是以管理员权限运行的（拒绝访问：" + ex.Message + "）。";
                    return false;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    return false;
                }
            }
            return true;
        }

        private static bool HasVisibleMainWindow(List<Process> processes)
        {
            if (processes == null || processes.Count == 0) return false;
            foreach (Process p in processes)
            {
                try
                {
                    IntPtr h = FindTopWindowForProcess(p.Id, true);
                    if (h != IntPtr.Zero) return true;
                }
                catch { }
            }
            return false;
        }

        private static void BringExistingToForeground(List<Process> processes)
        {
            if (DesktopIntegration.TrySignalShowMain())
            {
                return;
            }
            if (processes == null || processes.Count == 0) return;

            IntPtr target = IntPtr.Zero;
            foreach (Process p in processes)
            {
                try
                {
                    IntPtr h = p.MainWindowHandle;
                    if (h == IntPtr.Zero) h = FindTopWindowForProcess(p.Id, true);
                    if (h == IntPtr.Zero) h = FindTopWindowForProcess(p.Id, false);
                    if (h != IntPtr.Zero)
                    {
                        target = h;
                        break;
                    }
                }
                catch { }
            }
            if (target == IntPtr.Zero) return;

            try
            {
                if (IsIconic(target))
                {
                    ShowWindowAsync(target, SW_RESTORE);
                }
                else
                {
                    ShowWindowAsync(target, SW_SHOW);
                }

                // Temporarily bypass Windows foreground lock cleanly using topmost pulse + AttachThreadInput
                IntPtr fgWindow = GetForegroundWindow();
                uint fgThread = fgWindow != IntPtr.Zero ? GetWindowThreadProcessId(fgWindow, out _) : 0;
                uint curThread = GetCurrentThreadId();
                uint targetThread = GetWindowThreadProcessId(target, out _);

                bool attachedFg = false;
                bool attachedTarget = false;
                try
                {
                    if (fgThread != 0 && fgThread != curThread)
                        attachedFg = AttachThreadInput(curThread, fgThread, true);
                    if (targetThread != 0 && targetThread != curThread && targetThread != fgThread)
                        attachedTarget = AttachThreadInput(curThread, targetThread, true);

                    SetWindowPos(target, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    SetWindowPos(target, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    BringWindowToTop(target);
                    SetForegroundWindow(target);
                }
                finally
                {
                    if (attachedTarget) AttachThreadInput(curThread, targetThread, false);
                    if (attachedFg) AttachThreadInput(curThread, fgThread, false);
                }
            }
            catch { }
        }

        private static bool IsPortFree(int port)
        {
            try
            {
                TcpListener probe = new TcpListener(System.Net.IPAddress.Loopback, port);
                probe.Start();
                probe.Stop();
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
        }

        private static void DisposeList(List<Process> list)
        {
            if (list == null) return;
            foreach (Process p in list)
            {
                try { p.Dispose(); } catch { }
            }
            list.Clear();
        }

        // ---- Win32 TCP listener PID lookup (GetExtendedTcpTable) ----

        private const int AF_INET = 2;
        private const int TCP_TABLE_OWNER_PID_LISTENER = 3;

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int pdwSize, bool bOrder, int ulAf, int tableClass, uint reserved);

        [StructLayout(LayoutKind.Sequential)]
        private struct MIB_TCPROW_OWNER_PID
        {
            public uint state;
            public uint localAddr;
            public uint localPort;
            public uint remoteAddr;
            public uint remotePort;
            public int owningPid;
        }

        private static int GetTcpListenerPid(int targetPort)
        {
            int bufferSize = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref bufferSize, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0);
            if (bufferSize <= 0) return -1;

            IntPtr buffer = Marshal.AllocHGlobal(bufferSize);
            try
            {
                uint ret = GetExtendedTcpTable(buffer, ref bufferSize, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0);
                if (ret != 0) return -1;
                int rowCount = Marshal.ReadInt32(buffer);
                IntPtr rowPtr = IntPtr.Add(buffer, 4);
                int rowSize = Marshal.SizeOf(typeof(MIB_TCPROW_OWNER_PID));
                for (int i = 0; i < rowCount; i++)
                {
                    MIB_TCPROW_OWNER_PID row = (MIB_TCPROW_OWNER_PID)Marshal.PtrToStructure(rowPtr, typeof(MIB_TCPROW_OWNER_PID));
                    int port = ((int)(row.localPort & 0xFF) << 8) | ((int)((row.localPort >> 8) & 0xFF));
                    if (port == targetPort)
                    {
                        return row.owningPid;
                    }
                    rowPtr = IntPtr.Add(rowPtr, rowSize);
                }
            }
            catch { }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
            return -1;
        }

        // ---- Win32 window enumeration & reliable foreground activation ----

        private const int SW_RESTORE = 9;
        private const int SW_SHOW = 5;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        private static IntPtr FindTopWindowForProcess(int targetPid)
        {
            IntPtr visible = FindTopWindowForProcess(targetPid, true);
            if (visible != IntPtr.Zero) return visible;
            return FindTopWindowForProcess(targetPid, false);
        }

        private static IntPtr FindTopWindowForProcess(int targetPid, bool requireVisible)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                if (pid == (uint)targetPid && (!requireVisible || IsWindowVisible(hWnd)))
                {
                    string winText = GetWindowTextSafe(hWnd);
                    if (!requireVisible)
                    {
                        if (!string.IsNullOrEmpty(winText) && MatchesProductWindowTitle(winText))
                        {
                            found = hWnd;
                            return false;
                        }
                        return true;
                    }
                    if (!string.IsNullOrEmpty(winText))
                    {
                        found = hWnd;
                        return false;
                    }
                    if (found == IntPtr.Zero) found = hWnd;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private static string GetWindowTextSafe(IntPtr hWnd)
        {
            try
            {
                int len = GetWindowTextLength(hWnd);
                if (len <= 0) return string.Empty;
                StringBuilder sb = new StringBuilder(len + 1);
                GetWindowText(hWnd, sb, sb.Capacity);
                return sb.ToString();
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
