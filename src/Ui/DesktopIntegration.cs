using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows.Forms;

namespace WeGameShoutTool.Ui
{
    /// <summary>
    /// Windows 免安装桌面集成：
    /// 1. 统一设置进程 AppUserModelID，确保任务栏图标分组与快捷方式精准关联。
    /// 2. 自动创建/修复「桌面」与「开始菜单 → 程序」快捷方式（.lnk），内嵌应用图标与 AppUserModelID。
    ///    说明：Windows 10/11 禁止程序后台静默固定到任务栏，需用户在任务栏右键手动选择「固定到任务栏」。
    /// 3. 提供基于 System.Windows.Forms.NotifyIcon 的系统托盘图标与右键菜单（打开主页 / 退出）。
    /// </summary>
    internal static class DesktopIntegration
    {
        public const string AppUserModelId = "BiaLiBiaLi.WAGAMEShoutTool.V6";
        public const string ShortcutFileName = "WAGAME 喊话自定义工具.lnk";
        public const string LegacyShortcutFileName = "WeGame 喊话自定义工具.lnk";
        public const string EmbeddedIconName = "WeGameShoutTool.assets.app.ico";
        public const string ShowMainEventName = @"Local\WeGameShoutTool.ShowMain.v1";

        public static volatile bool IsSessionEnding;

        public static System.Threading.EventWaitHandle CreateShowMainEvent()
        {
            try
            {
                var security = new System.Security.AccessControl.EventWaitHandleSecurity();
                var user = System.Security.Principal.WindowsIdentity.GetCurrent().User;
                if (user != null)
                {
                    security.AddAccessRule(new System.Security.AccessControl.EventWaitHandleAccessRule(
                        user,
                        System.Security.AccessControl.EventWaitHandleRights.FullControl,
                        System.Security.AccessControl.AccessControlType.Allow));
                }
                var authUsers = new System.Security.Principal.SecurityIdentifier(
                    System.Security.Principal.WellKnownSidType.AuthenticatedUserSid, null);
                security.AddAccessRule(new System.Security.AccessControl.EventWaitHandleAccessRule(
                    authUsers,
                    System.Security.AccessControl.EventWaitHandleRights.Modify | System.Security.AccessControl.EventWaitHandleRights.Synchronize,
                    System.Security.AccessControl.AccessControlType.Allow));

                bool createdNew;
                return new System.Threading.EventWaitHandle(
                    false,
                    System.Threading.EventResetMode.AutoReset,
                    ShowMainEventName,
                    out createdNew,
                    security);
            }
            catch
            {
                bool createdNew;
                return new System.Threading.EventWaitHandle(
                    false,
                    System.Threading.EventResetMode.AutoReset,
                    ShowMainEventName,
                    out createdNew);
            }
        }

        public static bool TrySignalShowMain()
        {
            try
            {
                using (System.Threading.EventWaitHandle evt = System.Threading.EventWaitHandle.OpenExisting(
                    ShowMainEventName,
                    System.Security.AccessControl.EventWaitHandleRights.Modify | System.Security.AccessControl.EventWaitHandleRights.Synchronize))
                {
                    return evt.Set();
                }
            }
            catch
            {
                try
                {
                    using (System.Threading.EventWaitHandle evt = System.Threading.EventWaitHandle.OpenExisting(ShowMainEventName))
                    {
                        return evt.Set();
                    }
                }
                catch
                {
                    return false;
                }
            }
        }

        [DllImport("shell32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern int SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string appId);

        public static void ApplyProcessAppUserModelId()
        {
            try
            {
                SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
            }
            catch
            {
            }
        }

        public static string GetCurrentExecutablePath()
        {
            try
            {
                using (Process current = Process.GetCurrentProcess())
                {
                    if (current.MainModule != null && !string.IsNullOrWhiteSpace(current.MainModule.FileName))
                    {
                        return Path.GetFullPath(current.MainModule.FileName);
                    }
                }
            }
            catch
            {
            }
            try
            {
                string loc = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrWhiteSpace(loc)) return Path.GetFullPath(loc);
            }
            catch
            {
            }
            return null;
        }

        public static bool EnsureShortcuts(bool forceOverwrite, out bool desktopCreated, out bool startMenuCreated, out string error)
        {
            desktopCreated = false;
            startMenuCreated = false;
            error = null;

            string exePath = GetCurrentExecutablePath();
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                error = "无法定位当前程序文件路径。";
                return false;
            }

            // Skip shortcut creation inside test runners / temp builds
            string fileName = Path.GetFileName(exePath) ?? string.Empty;
            if (!forceOverwrite && fileName.IndexOf("Tests", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            string workDir = Path.GetDirectoryName(exePath) ?? AppDomain.CurrentDomain.BaseDirectory;
            string description = "WAGAME 喊话自定义工具 · 由 B 站用户 bia哩bia哩 制作";

            try
            {
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!string.IsNullOrWhiteSpace(desktopDir))
                {
                    string desktopLnk = Path.Combine(desktopDir, ShortcutFileName);
                    if (CreateOrUpdateShortcut(desktopLnk, exePath, workDir, description, forceOverwrite))
                    {
                        desktopCreated = true;
                    }
                    TryDeleteLegacyShortcut(Path.Combine(desktopDir, LegacyShortcutFileName));
                }
            }
            catch (Exception ex)
            {
                error = "桌面快捷方式创建失败：" + ex.Message;
            }

            try
            {
                string programsDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                if (!string.IsNullOrWhiteSpace(programsDir))
                {
                    Directory.CreateDirectory(programsDir);
                    string startMenuLnk = Path.Combine(programsDir, ShortcutFileName);
                    if (CreateOrUpdateShortcut(startMenuLnk, exePath, workDir, description, forceOverwrite))
                    {
                        startMenuCreated = true;
                    }
                    TryDeleteLegacyShortcut(Path.Combine(programsDir, LegacyShortcutFileName));
                }
            }
            catch (Exception ex)
            {
                error = (error == null ? string.Empty : error + "；") + "开始菜单快捷方式创建失败：" + ex.Message;
            }

            return string.IsNullOrEmpty(error);
        }

        private static void TryDeleteLegacyShortcut(string legacyPath)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(legacyPath) && File.Exists(legacyPath))
                {
                    File.Delete(legacyPath);
                }
            }
            catch
            {
            }
        }

        private static bool CreateOrUpdateShortcut(string lnkPath, string exePath, string workDir, string description, bool forceOverwrite)
        {
            if (!forceOverwrite && File.Exists(lnkPath))
            {
                string existingTarget = TryReadShortcutTarget(lnkPath);
                if (!string.IsNullOrWhiteSpace(existingTarget)
                    && string.Equals(Path.GetFullPath(existingTarget), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            IShellLinkW link = null;
            try
            {
                link = (IShellLinkW)new ShellLinkCoClass();
                link.SetPath(exePath);
                link.SetWorkingDirectory(workDir);
                link.SetDescription(description);
                link.SetIconLocation(exePath, 0);

                // Stamp System.AppUserModel.ID so Windows taskbar pins & groups identically
                IPropertyStore propStore = link as IPropertyStore;
                if (propStore != null)
                {
                    PROPERTYKEY key = new PROPERTYKEY
                    {
                        fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
                        pid = 5 // System.AppUserModel.ID
                    };
                    PROPVARIANT pv = PROPVARIANT.FromString(AppUserModelId);
                    try
                    {
                        propStore.SetValue(ref key, ref pv);
                        propStore.Commit();
                    }
                    finally
                    {
                        pv.Clear();
                    }
                }

                IPersistFile persist = (IPersistFile)link;
                persist.Save(lnkPath, true);
                return true;
            }
            finally
            {
                if (link != null && Marshal.IsComObject(link))
                {
                    try { Marshal.ReleaseComObject(link); } catch { }
                }
            }
        }

        private static string TryReadShortcutTarget(string lnkPath)
        {
            IShellLinkW link = null;
            try
            {
                link = (IShellLinkW)new ShellLinkCoClass();
                IPersistFile persist = (IPersistFile)link;
                persist.Load(lnkPath, 0 /* STGM_READ */);
                StringBuilder sb = new StringBuilder(520);
                WIN32_FIND_DATAW data = new WIN32_FIND_DATAW();
                int hr = link.GetPath(sb, sb.Capacity, out data, 0);
                return hr == 0 ? sb.ToString() : null;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (link != null && Marshal.IsComObject(link))
                {
                    try { Marshal.ReleaseComObject(link); } catch { }
                }
            }
        }

        public static Icon LoadEmbeddedTrayIcon()
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedIconName))
                {
                    if (stream != null)
                    {
                        // Select crisp 32x32/16x16 frame for Windows tray
                        using (Icon raw = new Icon(stream))
                        {
                            return new Icon(raw, SystemInformation.SmallIconSize);
                        }
                    }
                }
            }
            catch
            {
            }

            try
            {
                string exePath = GetCurrentExecutablePath();
                if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
                {
                    return Icon.ExtractAssociatedIcon(exePath);
                }
            }
            catch
            {
            }
            return SystemIcons.Application;
        }

        // ---- ShellLink COM interop ----

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLinkCoClass
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, out WIN32_FIND_DATAW pfd, int fFlags);
            int GetIDList(out IntPtr ppidl);
            int SetIDList(IntPtr pidl);
            int GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            int GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            int GetHotkey(out short pwHotkey);
            int SetHotkey(short wHotkey);
            int GetShowCmd(out int piShowCmd);
            int SetShowCmd(int iShowCmd);
            int GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            int Resolve(IntPtr hwnd, int fFlags);
            int SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WIN32_FIND_DATAW
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
        private interface IPropertyStore
        {
            int GetCount(out uint cProps);
            int GetAt(uint iProp, out PROPERTYKEY pkey);
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            int SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
            int Commit();
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public IntPtr ptrVal;

            public static PROPVARIANT FromString(string value)
            {
                return new PROPVARIANT
                {
                    vt = 31, // VT_LPWSTR
                    ptrVal = Marshal.StringToCoTaskMemUni(value ?? string.Empty)
                };
            }

            public void Clear()
            {
                if (vt == 31 && ptrVal != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(ptrVal);
                    ptrVal = IntPtr.Zero;
                }
                vt = 0;
            }
        }
    }

    /// <summary>
    /// 系统托盘图标与右键菜单：
    /// - 左键单击 / 双击托盘图标：唤起主页
    /// - 右键菜单：打开主页 / 打开 B 站主页 / 更新快捷方式 / 退出
    /// </summary>
    internal sealed class TrayIconManager : IDisposable
    {
        private readonly NotifyIcon notifyIcon;
        private readonly ContextMenuStrip menu;
        private readonly Icon ownedIcon;
        private bool shownMinimizeHint;
        private bool disposed;

        public TrayIconManager(Action onOpenHome, Action onOpenAuthor, Action onEnsureShortcuts, Action onExit)
        {
            ownedIcon = DesktopIntegration.LoadEmbeddedTrayIcon();

            menu = new ContextMenuStrip
            {
                ShowImageMargin = false,
                Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular)
            };
            menu.Renderer = new CleanTrayMenuRenderer();

            ToolStripMenuItem openItem = new ToolStripMenuItem("打开主页")
            {
                Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold),
                Padding = new Padding(4, 3, 12, 3)
            };
            openItem.Click += delegate { if (onOpenHome != null) onOpenHome(); };

            ToolStripMenuItem authorItem = new ToolStripMenuItem("打开 B 站主页（bia哩bia哩）")
            {
                Padding = new Padding(4, 3, 12, 3)
            };
            authorItem.Click += delegate { if (onOpenAuthor != null) onOpenAuthor(); };

            ToolStripMenuItem shortcutItem = new ToolStripMenuItem("更新桌面与开始菜单快捷方式")
            {
                Padding = new Padding(4, 3, 12, 3)
            };
            shortcutItem.Click += delegate { if (onEnsureShortcuts != null) onEnsureShortcuts(); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出")
            {
                ForeColor = Color.FromArgb(201, 24, 28),
                Padding = new Padding(4, 3, 12, 3)
            };
            exitItem.Click += delegate { if (onExit != null) onExit(); };

            menu.Items.Add(openItem);
            menu.Items.Add(authorItem);
            menu.Items.Add(shortcutItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            notifyIcon = new NotifyIcon
            {
                Icon = ownedIcon,
                Text = "WAGAME 喊话自定义工具（运行中）",
                ContextMenuStrip = menu,
                Visible = true
            };

            notifyIcon.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && onOpenHome != null)
                {
                    onOpenHome();
                }
            };
            notifyIcon.DoubleClick += delegate
            {
                if (onOpenHome != null) onOpenHome();
            };
        }

        public void ShowMinimizedHintOnce()
        {
            if (disposed || shownMinimizeHint) return;
            shownMinimizeHint = true;
            ShowBalloon("WAGAME 喊话已缩小到托盘", "后台继续守护同步。右键托盘图标可打开主页或退出。", ToolTipIcon.Info, 2600);
        }

        public void ShowBalloon(string title, string text, ToolTipIcon icon, int timeoutMs)
        {
            if (disposed) return;
            try
            {
                notifyIcon.ShowBalloonTip(timeoutMs, title ?? "WAGAME 喊话", text ?? string.Empty, icon);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { notifyIcon.Visible = false; } catch { }
            try { notifyIcon.Dispose(); } catch { }
            try { menu.Dispose(); } catch { }
            try
            {
                if (ownedIcon != null && ownedIcon != SystemIcons.Application)
                {
                    ownedIcon.Dispose();
                }
            }
            catch
            {
            }
        }

        private sealed class CleanTrayMenuRenderer : ToolStripProfessionalRenderer
        {
            public CleanTrayMenuRenderer() : base(new CleanTrayColorTable()) { }
        }

        private sealed class CleanTrayColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Color.White; } }
            public override Color MenuBorder { get { return Color.FromArgb(224, 224, 228); } }
            public override Color MenuItemSelected { get { return Color.FromArgb(236, 244, 255); } }
            public override Color MenuItemBorder { get { return Color.FromArgb(212, 230, 255); } }
            public override Color SeparatorDark { get { return Color.FromArgb(232, 232, 236); } }
            public override Color SeparatorLight { get { return Color.Transparent; } }
        }
    }
}
