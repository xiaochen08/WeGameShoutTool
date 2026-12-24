using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

namespace WeGameShoutTool.Ui
{
    /// <summary>
    /// 基于 WebView2 硬件加速渲染引擎的现代 macOS Sequoia 风格主窗口宿主。
    /// 全部核心业务逻辑 100% 复用 ShoutController 与 V6.24 可靠性保障层。
    /// </summary>
    internal sealed class WebView2ShoutWindow : Window
    {
        private const string VirtualHostName = "wgst.local";
        private const string EmbeddedHtmlName = "WeGameShoutTool.webui.index.html";
        private const string EmbeddedIconName = "WeGameShoutTool.assets.app.ico";

        // Win32 native window sizing, Aero Snap & system menu constants
        private const int WM_SYSCOMMAND = 0x0112;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int WM_NCRBUTTONUP = 0x00A5;
        private const int GWL_STYLE = -16;
        private const int WS_THICKFRAME = 0x00040000;
        private const int WS_MINIMIZEBOX = 0x00020000;
        private const int WS_MAXIMIZEBOX = 0x00010000;
        private const int WS_SYSMENU = 0x00080000;
        private const int HTCAPTION = 2;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;
        private const int TPM_RETURNCMD = 0x0100;
        private const int TPM_RIGHTBUTTON = 0x0002;
        private const int MF_GRAYED = 0x0001;
        private const int MF_ENABLED = 0x0000;
        private const int SC_RESTORE = 0xF120;
        private const int SC_MAXIMIZE = 0xF030;
        private const int SC_MINIMIZE = 0xF020;
        private const int SC_SIZE = 0xF000;
        private const int SC_MOVE = 0xF010;
        private const int SC_CLOSE = 0xF060;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);

        [DllImport("user32.dll")]
        private static extern bool EnableMenuItem(IntPtr hMenu, int uIDEnableItem, int uEnable);

        [DllImport("user32.dll")]
        private static extern int TrackPopupMenuEx(IntPtr hMenu, int uFlags, int x, int y, IntPtr hWnd, IntPtr lptpm);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        private sealed class WindowBoundsState
        {
            public double Left { get; set; }
            public double Top { get; set; }
            public double Width { get; set; }
            public double Height { get; set; }
            public bool Maximized { get; set; }
            public double ZoomFactor { get; set; }
            public bool HasPosition { get; set; }
        }

        private static string WindowStateFile
        {
            get
            {
                return Path.Combine(
                    StartupGuard.GetSafeLocalAppDataRoot(),
                    "WeGameShoutTool",
                    "window-state.json");
            }
        }

        private double savedZoomFactor = 1.0;

        private readonly ShoutController controller;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
        private readonly WebView2 webView;
        private readonly Dictionary<string, Action<bool>> pendingConfirms = new Dictionary<string, Action<bool>>();

        private AppleThemeMode currentTheme;
        private const double MinZoomFactor = 0.75;
        private const double MaxZoomFactor = 1.5;

        private bool webReady;
        private bool allowClose;
        private bool initialized;
        private bool isCheckingUpdate;
        private bool isDownloadingUpdate;
        private int confirmCounter;
        private ReleaseUpdateInfo latestReleaseInfo;
        private TrayIconManager trayIcon;
        private System.Threading.EventWaitHandle showMainEvent;
        private System.Threading.ManualResetEvent wakeStopEvent;
        private System.Threading.Thread wakeThread;

        private readonly string explicitBrowserFolder;

        public WebView2ShoutWindow() : this(null)
        {
        }

        public WebView2ShoutWindow(string browserExecutableFolder)
        {
            explicitBrowserFolder = SanitizeBrowserExecutableFolder(browserExecutableFolder);
            controller = new ShoutController(Dispatcher);
            currentTheme = controller.LoadPreferredTheme();
            AppleDesignTokens.ApplyTheme(currentTheme);

            Title = "WAGAME 喊话自定义工具 V" + ToolCompatibility.ToolVersion;
            TryApplyWindowIcon();
            double workW = SystemParameters.WorkArea.Width;
            double workH = SystemParameters.WorkArea.Height;
            Width = Math.Min(1080, Math.Max(760, workW - 80));
            Height = Math.Min(860, Math.Max(580, workH - 48));
            MinWidth = 760;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            Background = CreateBrush(currentTheme == AppleThemeMode.Dark ? "#000000" : "#F5F5F7");

            RestoreWindowBounds();

            WindowChrome chrome = new WindowChrome
            {
                CaptionHeight = 0,
                CornerRadius = new CornerRadius(0),
                GlassFrameThickness = new Thickness(0),
                ResizeBorderThickness = new Thickness(6),
                UseAeroCaptionButtons = false
            };
            WindowChrome.SetWindowChrome(this, chrome);
            AppleWindowChromeHelper.HookMaximizeBoundsFix(this);
            SourceInitialized += delegate
            {
                EnsureNativeResizableStyle();
            };

            webView = new WebView2
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                DefaultBackgroundColor = currentTheme == AppleThemeMode.Dark
                    ? System.Drawing.Color.FromArgb(255, 0, 0, 0)
                    : System.Drawing.Color.FromArgb(255, 245, 245, 247)
            };
            Content = webView;

            WireControllerEvents();

            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
            Closed += OnWindowClosed;
            StateChanged += OnWindowStateChanged;

            InitializeTrayAndWakeSignal();
        }

        private void InitializeTrayAndWakeSignal()
        {
            try
            {
                trayIcon = new TrayIconManager(
                    delegate { Dispatcher.BeginInvoke(new Action(RestoreFromTray)); },
                    delegate { Dispatcher.BeginInvoke(new Action(delegate { controller.OpenAuthorHome(); })); },
                    delegate { Dispatcher.BeginInvoke(new Action(delegate { HandleEnsureShortcuts(true); })); },
                    delegate { Dispatcher.BeginInvoke(new Action(RequestExitFromTray)); });
            }
            catch (Exception ex)
            {
                try { controller.AppendLog("警告", "[界面] 初始化系统托盘失败：" + ex.Message); } catch { }
            }

            try
            {
                showMainEvent = DesktopIntegration.CreateShowMainEvent();
                wakeStopEvent = new System.Threading.ManualResetEvent(false);
                wakeThread = new System.Threading.Thread(WakeListenLoop)
                {
                    IsBackground = true,
                    Name = "WeGameShoutTrayWakeListener"
                };
                wakeThread.Start();
            }
            catch
            {
            }
        }

        private void WakeListenLoop()
        {
            System.Threading.WaitHandle[] handles = new System.Threading.WaitHandle[] { showMainEvent, wakeStopEvent };
            while (true)
            {
                int idx;
                try
                {
                    idx = System.Threading.WaitHandle.WaitAny(handles);
                }
                catch
                {
                    return;
                }
                if (idx == 0)
                {
                    try { Dispatcher.BeginInvoke(new Action(RestoreFromTray)); } catch { }
                }
                else
                {
                    return;
                }
            }
        }

        private void DisposeTrayAndWake()
        {
            try { if (wakeStopEvent != null) wakeStopEvent.Set(); } catch { }
            try { if (wakeThread != null && wakeThread.IsAlive) wakeThread.Join(300); } catch { }
            try { if (showMainEvent != null) { showMainEvent.Dispose(); showMainEvent = null; } } catch { }
            try { if (wakeStopEvent != null) { wakeStopEvent.Dispose(); wakeStopEvent = null; } } catch { }
            try { if (trayIcon != null) { trayIcon.Dispose(); trayIcon = null; } } catch { }
        }

        private void HideToTray()
        {
            SaveWindowBounds();
            ShowInTaskbar = false;
            Hide();
            if (trayIcon != null)
            {
                trayIcon.ShowMinimizedHintOnce();
            }
        }

        private void RestoreFromTray()
        {
            if (allowClose) return;
            ShowInTaskbar = true;
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            try
            {
                bool wasTop = Topmost;
                Topmost = true;
                Topmost = wasTop;
            }
            catch { }
            Focus();
            PostMessage(new { type = "navigateView", view = "editor" });
        }

        private void RequestExitFromTray()
        {
            string blockTitle, blockMessage;
            if (!controller.CanCloseNow(out blockTitle, out blockMessage))
            {
                RestoreFromTray();
                PostMessage(new
                {
                    type = "infoSheet",
                    title = blockTitle ?? "暂时无法退出",
                    message = blockMessage ?? string.Empty,
                    tone = "warning"
                });
                return;
            }
            allowClose = true;
            Close();
        }

        private async void HandleCheckUpdateAsync(bool userInitiated)
        {
            if (allowClose || isCheckingUpdate) return;
            isCheckingUpdate = true;
            try
            {
                if (userInitiated)
                {
                    PostMessage(new { type = "toast", message = "正在检查 GitHub 最新版本…", tone = "neutral", duration = 2000 });
                }
                ReleaseUpdateInfo info = await ReleaseUpdater.CheckAsync();
                if (allowClose) return;
                latestReleaseInfo = info;
                if (!string.IsNullOrEmpty(info.Error))
                {
                    if (userInitiated)
                    {
                        PostMessage(new { type = "toast", message = info.Error, tone = "warning", duration = 3200 });
                    }
                    return;
                }
                if (info.HasUpdate)
                {
                    try { controller.AppendLog("更新", "检测到 GitHub 新版本 V" + info.LatestVersion + "（当前 V" + info.CurrentVersion + "）。"); } catch { }
                    PostMessage(new
                    {
                        type = "updateAvailable",
                        currentVersion = info.CurrentVersion,
                        latestVersion = info.LatestVersion,
                        title = info.Title ?? ("WAGAME 喊话自定义工具 V" + info.LatestVersion),
                        notes = info.Notes ?? string.Empty,
                        htmlUrl = info.HtmlUrl ?? ReleaseUpdater.ReleasesPageUrl,
                        hasAsset = !string.IsNullOrWhiteSpace(info.DownloadUrl),
                        assetName = info.AssetName ?? string.Empty
                    });
                }
                else if (userInitiated)
                {
                    PostMessage(new { type = "toast", message = "当前已是最新版本 V" + info.CurrentVersion, tone = "success", duration = 2600 });
                }
            }
            finally
            {
                isCheckingUpdate = false;
            }
        }

        private async void HandleDownloadUpdateAsync()
        {
            if (allowClose || isDownloadingUpdate) return;
            ReleaseUpdateInfo info = latestReleaseInfo;
            if (info == null || !info.HasUpdate || string.IsNullOrWhiteSpace(info.DownloadUrl))
            {
                OpenReleasePage();
                return;
            }
            isDownloadingUpdate = true;
            try
            {
                await ReleaseUpdater.DownloadAndLaunchAsync(info, delegate(int pct, string text)
                {
                    if (allowClose) return;
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!allowClose) PostMessage(new { type = "updateProgress", percent = pct, text = text, done = pct >= 100 });
                        }));
                    }
                    catch { }
                });
                if (!allowClose)
                {
                    PostMessage(new { type = "toast", message = "新版本已启动，即将自动接管当前窗口…", tone = "success", duration = 3000 });
                }
            }
            catch (Exception ex)
            {
                if (!allowClose)
                {
                    try { controller.AppendLog("失败", "下载更新失败：" + ex.Message); } catch { }
                    PostMessage(new { type = "updateProgress", percent = 0, text = "下载失败：" + ex.Message, error = true });
                }
            }
            finally
            {
                isDownloadingUpdate = false;
            }
        }

        private void OpenReleasePage()
        {
            string url = (latestReleaseInfo != null && !string.IsNullOrWhiteSpace(latestReleaseInfo.HtmlUrl))
                ? latestReleaseInfo.HtmlUrl
                : ReleaseUpdater.ReleasesPageUrl;
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch { }
        }

        private void HandleEnsureShortcuts(bool showFeedback)
        {
            bool d, s;
            string err;
            bool ok = DesktopIntegration.EnsureShortcuts(true, out d, out s, out err);
            string msg = ok
                ? "已创建/更新桌面与开始菜单快捷方式。\n提示：如需固定到任务栏，右键任务栏图标选择「固定到任务栏」即可。"
                : ("快捷方式创建遇到问题：" + (err ?? "未知错误"));
            if (showFeedback)
            {
                if (IsVisible)
                {
                    PostMessage(new
                    {
                        type = "infoSheet",
                        title = ok ? "快捷方式已就绪" : "快捷方式创建失败",
                        message = msg,
                        tone = ok ? "success" : "warning"
                    });
                }
                else if (trayIcon != null)
                {
                    trayIcon.ShowBalloon(ok ? "快捷方式已就绪" : "快捷方式创建失败", msg.Replace("\n", " "), ok ? System.Windows.Forms.ToolTipIcon.Info : System.Windows.Forms.ToolTipIcon.Warning, 3000);
                }
            }
        }

        private static bool loaderFolderConfigured;

        private static void TryConfigureLoaderFolder()
        {
            if (loaderFolderConfigured) return;
            try
            {
                string folder = StartupGuard.LastNativeLoaderFolder;
                if (string.IsNullOrWhiteSpace(folder))
                {
                    StartupGuard.EnsureNativeWebView2LoaderPublic();
                    folder = StartupGuard.LastNativeLoaderFolder;
                }
                if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
                {
                    CoreWebView2Environment.SetLoaderDllFolderPath(folder);
                    loaderFolderConfigured = true;
                }
            }
            catch
            {
                // Ignore InvalidOperationException when loader DLL was already initialized by WebView2 Core
                loaderFolderConfigured = true;
            }
        }

        private static string SanitizeBrowserExecutableFolder(string rawFolder)
        {
            if (string.IsNullOrWhiteSpace(rawFolder)) return null;
            try
            {
                string cleaned = rawFolder.Trim().Trim('"');
                if (string.IsNullOrWhiteSpace(cleaned) || !Path.IsPathRooted(cleaned)) return null;
                string full = Path.GetFullPath(cleaned);
                if (File.Exists(full) && string.Equals(Path.GetFileName(full), "msedgewebview2.exe", StringComparison.OrdinalIgnoreCase))
                {
                    full = Path.GetDirectoryName(full);
                }
                if (!string.IsNullOrWhiteSpace(full)
                    && Directory.Exists(full)
                    && File.Exists(Path.Combine(full, "msedgewebview2.exe")))
                {
                    return full;
                }
            }
            catch
            {
            }
            return null;
        }

        public static bool IsRuntimeAvailable(out string version)
        {
            string ignored;
            return IsRuntimeAvailable(out version, out ignored);
        }

        public static bool IsRuntimeAvailable(out string version, out string error)
        {
            version = null;
            error = null;
            try
            {
                TryConfigureLoaderFolder();
                string ver = CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (!string.IsNullOrWhiteSpace(ver))
                {
                    version = ver;
                    return true;
                }
                error = "未检测到已安装的 Microsoft Edge WebView2 运行时。";
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
            }
            return false;
        }

        private void WireControllerEvents()
        {
            controller.PhrasesChanged += delegate { PushPhrases(); PushState(); };
            controller.StateUpdated += PushState;
            controller.TemplateLibraryChanged += PushTemplates;
            controller.PresetsChanged += PushPresets;
            controller.LogAppended += delegate(LogEntry entry) { PushLog(entry); };
            controller.ProgressUpdated += delegate(int val, string text, SemanticTone tone)
            {
                PostMessage(new
                {
                    type = "progress",
                    value = val,
                    text = text ?? string.Empty,
                    tone = ToneToString(tone)
                });
            };
            controller.ToastRequested += delegate(string msg, SemanticTone tone, double ms)
            {
                PostMessage(new
                {
                    type = "toast",
                    message = msg ?? string.Empty,
                    tone = ToneToString(tone),
                    duration = ms > 0 ? ms : 2600
                });
            };
            controller.InfoSheetRequested += delegate(string title, string msg, SemanticTone tone)
            {
                PostMessage(new
                {
                    type = "infoSheet",
                    title = title ?? "提示",
                    message = msg ?? string.Empty,
                    tone = ToneToString(tone)
                });
            };
            controller.ConfirmSheetRequested += delegate(string title, string msg, SemanticTone tone, string okText, string cancelText, Action<bool> cb)
            {
                string id = "c_" + (++confirmCounter);
                if (cb != null) pendingConfirms[id] = cb;
                PostMessage(new
                {
                    type = "confirmSheet",
                    id = id,
                    title = title ?? "确认",
                    message = msg ?? string.Empty,
                    tone = ToneToString(tone),
                    okText = string.IsNullOrWhiteSpace(okText) ? "确定" : okText,
                    cancelText = string.IsNullOrWhiteSpace(cancelText) ? "取消" : cancelText
                });
            };
            controller.FocusRowRequested += delegate(int rowIndex)
            {
                PostMessage(new { type = "focusRow", index = rowIndex });
            };
            controller.RequestClose += delegate
            {
                allowClose = true;
                Close();
            };
        }

        private void TryApplyWindowIcon()
        {
            try
            {
                using (Stream iconStream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedIconName))
                {
                    if (iconStream == null) return;
                    Icon = System.Windows.Media.Imaging.BitmapFrame.Create(
                        iconStream,
                        System.Windows.Media.Imaging.BitmapCreateOptions.None,
                        System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                }
            }
            catch
            {
                // Ignore icon load failures; fallback to executable icon.
            }
        }

        private async void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (initialized) return;
            initialized = true;

            AppleWindowChromeHelper.ApplyNativeChrome(this, currentTheme);
            controller.Initialize();

            try
            {
                TryConfigureLoaderFolder();
                string primaryProfileDir = Path.Combine(
                    StartupGuard.GetSafeLocalAppDataRoot(),
                    "WeGameShoutTool",
                    "WebView2Profile");

                try
                {
                    await InitializeWebView2CoreAsync(primaryProfileDir, explicitBrowserFolder);
                }
                catch
                {
                    // Retry once with an isolated fallback profile directory and fresh disk runtime scan
                    // in case the previous WebView2Profile directory was locked or corrupted.
                    string fallbackProfileDir = Path.Combine(
                        Path.GetTempPath(),
                        "WAGAME-WebView2Profile-" + ToolCompatibility.ToolVersion);
                    string diskVer;
                    string scannedFolder = explicitBrowserFolder ?? WebView2Bootstrap.FindWebView2FolderOnDisk(out diskVer);
                    await InitializeWebView2CoreAsync(fallbackProfileDir, scannedFolder);
                }

                CoreWebView2 core = webView.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = true;
                core.Settings.IsSwipeNavigationEnabled = false;
                core.Settings.AreDefaultScriptDialogsEnabled = false;
                core.Settings.IsBuiltInErrorPageEnabled = false;

                if (savedZoomFactor >= MinZoomFactor && savedZoomFactor <= MaxZoomFactor)
                {
                    webView.ZoomFactor = savedZoomFactor;
                }
                webView.ZoomFactorChanged += delegate
                {
                    double pct = Math.Round(webView.ZoomFactor * 100.0);
                    savedZoomFactor = webView.ZoomFactor;
                    PostMessage(new { type = "zoomChanged", percent = pct });
                };

                core.WebMessageReceived += OnWebMessageReceived;
                core.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs args)
                {
                    args.Handled = true;
                };

                string html = LoadEmbeddedHtml();
                string webDir = MaterializeWebAssets(html);
                if (!string.IsNullOrEmpty(webDir))
                {
                    core.SetVirtualHostNameToFolderMapping(
                        VirtualHostName,
                        webDir,
                        CoreWebView2HostResourceAccessKind.Allow);
                    core.Navigate("https://" + VirtualHostName + "/index.html");
                }
                else
                {
                    core.NavigateToString(html);
                }
            }
            catch (Exception ex)
            {
                StartupGuard.WriteBreadcrumb("WebView2ShoutWindow initialization failed: " + ex);
                MessageBoxResult r = MessageBox.Show(
                    "现代动效界面引擎初始化失败：" + ex.Message
                    + "\r\n\r\n请确认系统已正常安装 Microsoft Edge WebView2 运行时，或检查是否被安全软件拦截。"
                    + "\r\n点击「是」可打开微软官方 WebView2 修复/下载页面，点击「否」关闭软件。",
                    "WAGAME 喊话自定义工具",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Error);
                if (r == MessageBoxResult.Yes)
                {
                    try { Process.Start(new ProcessStartInfo { FileName = WebView2Bootstrap.OfficialPageUrl, UseShellExecute = true }); } catch { }
                }
                allowClose = true;
                DisposeTrayAndWake();
                try { controller.Dispose(); } catch { }
                Close();
            }
        }

        private async Task InitializeWebView2CoreAsync(string userDataDir, string browserFolder)
        {
            Directory.CreateDirectory(userDataDir);
            CoreWebView2Environment env;
            string cleanFolder = SanitizeBrowserExecutableFolder(browserFolder);
            if (!string.IsNullOrEmpty(cleanFolder))
            {
                try
                {
                    env = await CoreWebView2Environment.CreateAsync(cleanFolder, userDataDir);
                }
                catch
                {
                    env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
                }
            }
            else
            {
                env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
            }
            await webView.EnsureCoreWebView2Async(env);
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            PostMessage(new
            {
                type = "windowState",
                maximized = WindowState == WindowState.Maximized
            });
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (allowClose || DesktopIntegration.IsSessionEnding || Environment.HasShutdownStarted)
            {
                SaveWindowBounds();
                return;
            }
            // Clicking close (×), Alt+F4, or taskbar "Close window" minimizes to system tray.
            // True exit is only allowed from the tray icon's right-click menu ("退出").
            e.Cancel = true;
            HideToTray();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            allowClose = true;
            pendingConfirms.Clear();
            DisposeTrayAndWake();
            try { controller.Dispose(); } catch { }
            try { webView.Dispose(); } catch { }
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            Dictionary<string, object> msg;
            try
            {
                msg = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
            }
            catch
            {
                return;
            }
            if (msg == null || !msg.ContainsKey("type")) return;

            string type = GetString(msg, "type");
            try
            {
            switch (type)
            {
                case "ready":
                    webReady = true;
                    PushInitialSnapshot();
                    Task.Delay(3200).ContinueWith(delegate { Dispatcher.BeginInvoke(new Action(delegate { HandleCheckUpdateAsync(false); })); });
                    break;

                case "windowDrag":
                    BeginNativeCaptionDrag();
                    break;

                case "windowResize":
                    BeginNativeResize(GetString(msg, "dir"));
                    break;

                case "windowSystemMenu":
                    ShowNativeSystemMenu();
                    break;

                case "windowZoom":
                    ApplyZoomAction(GetString(msg, "action"));
                    break;

                case "windowMin":
                    WindowState = WindowState.Minimized;
                    break;

                case "windowToggleMax":
                    WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                    break;

                case "windowClose":
                    HideToTray();
                    break;

                case "setTheme":
                    ApplyThemeFromUi(GetString(msg, "mode"));
                    break;

                case "setPhrase":
                    controller.SetPhraseTextFromUser(GetInt(msg, "index"), GetString(msg, "text"));
                    break;

                case "commitUndo":
                    controller.CommitPhraseUndoCheckpoint();
                    break;

                case "undo":
                    controller.Undo();
                    break;

                case "redo":
                    controller.Redo();
                    break;

                case "revertDraft":
                    controller.RevertDraftToConfirmed();
                    break;

                case "toggleAudience":
                    controller.ToggleRowAudience(GetInt(msg, "index"), GetBool(msg, "all"));
                    break;

                case "audienceAll":
                    controller.ApplyAudienceToAll(GetBool(msg, "all"));
                    break;

                case "reorder":
                    controller.ReorderPhrases(GetInt(msg, "source"), GetInt(msg, "target"));
                    break;

                case "randomizeRow":
                    controller.RandomizeRow(GetInt(msg, "index"));
                    break;

                case "clearRow":
                    controller.ClearRow(GetInt(msg, "index"));
                    break;

                case "applyBodyToRow":
                    controller.ApplySingleBodyToRow(GetInt(msg, "index"), GetString(msg, "body"));
                    break;

                case "switchTemplateSource":
                    controller.SwitchTemplateSource(GetString(msg, "source"));
                    break;

                case "fillPack":
                    controller.FillSelectedPack(GetInt(msg, "themeIndex"), GetInt(msg, "packIndex"));
                    break;

                case "randomPack":
                    controller.FillRandomPack();
                    break;

                case "mixedRandom":
                    controller.FillMixedRandom();
                    break;

                case "saveUserTemplate":
                    controller.SaveCurrentAsUserTemplate(GetString(msg, "name"));
                    break;

                case "applyUserTemplate":
                    controller.ApplyUserTemplate(GetString(msg, "id"));
                    break;

                case "deleteUserTemplate":
                    controller.DeleteUserTemplate(GetString(msg, "id"));
                    break;

                case "clearSelectedTemplate":
                    controller.ClearSelectedTemplateMarker();
                    break;

                case "setSelectedTemplateLabel":
                    controller.SetSelectedTemplateLabel(GetString(msg, "label"));
                    break;

                case "applyIdiomToRow":
                    controller.ApplyIdiomToRow(GetInt(msg, "rowIndex"), GetInt(msg, "idiomId"));
                    break;

                case "fillRandomIdioms":
                    controller.FillRandomTenIdioms(GetInt(msg, "categoryIndex"));
                    break;

                case "applyIdiomIds":
                    controller.ApplyIdiomIds(GetIntArray(msg, "ids"), GetString(msg, "label"));
                    break;

                case "switchPreset":
                    int presetIdx;
                    if (TryGetInt(msg, "index", out presetIdx)) controller.SwitchPreset(presetIdx);
                    break;

                case "renamePreset":
                    int renameIdx;
                    if (TryGetInt(msg, "index", out renameIdx)) controller.RenamePreset(renameIdx, GetString(msg, "name"));
                    break;

                case "importTemplate":
                    HandleImportTemplate();
                    break;

                case "importShare":
                    HandleImportShare();
                    break;

                case "exportShare":
                    HandleExportShare();
                    break;

                case "savePlan":
                    controller.SaveAndConfirmPlan();
                    break;

                case "installOverride":
                    controller.InstallStrongOverride();
                    break;

                case "repairInspect":
                    controller.RunRepairInspection();
                    break;

                case "togglePause":
                    controller.TogglePauseProtection();
                    break;

                case "restartAdmin":
                    controller.RestartAsAdministrator();
                    break;

                case "openAuthor":
                    controller.OpenAuthorHome();
                    break;

                case "ackWhatsNew":
                    MarkWhatsNewSeen();
                    break;

                case "ensureShortcuts":
                    HandleEnsureShortcuts(true);
                    break;

                case "checkUpdate":
                    HandleCheckUpdateAsync(true);
                    break;

                case "downloadUpdate":
                    HandleDownloadUpdateAsync();
                    break;

                case "openReleasePage":
                    OpenReleasePage();
                    break;

                case "openLogFolder":
                    controller.OpenLogFolder();
                    break;

                case "exportDiagnosis":
                    controller.ExportDiagnosisReport();
                    break;

                case "clearLogs":
                    controller.ClearLogView();
                    break;

                case "copyLogs":
                    try
                    {
                        Clipboard.SetText(controller.BuildAllLogsText());
                        PostMessage(new { type = "toast", message = "已复制全部运行日志", tone = "success", duration = 2000 });
                    }
                    catch (Exception ex)
                    {
                        PostMessage(new { type = "toast", message = "复制失败：" + ex.Message, tone = "danger", duration = 2500 });
                    }
                    break;

                case "confirmReply":
                    string cid = GetString(msg, "id");
                    bool ok = GetBool(msg, "ok");
                    Action<bool> cb;
                    if (!string.IsNullOrEmpty(cid) && pendingConfirms.TryGetValue(cid, out cb))
                    {
                        pendingConfirms.Remove(cid);
                        cb(ok);
                    }
                    break;
            }
            }
            catch (Exception ex)
            {
                controller.AppendLog("失败", "[调用] 界面消息处理异常(" + type + ")：" + ex.Message);
            }
        }

        private void EnsureNativeResizableStyle()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                int style = GetWindowLong(hwnd, GWL_STYLE);
                int desired = style | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU;
                if (desired != style)
                {
                    SetWindowLong(hwnd, GWL_STYLE, desired);
                }
            }
            catch { }
        }

        private void BeginNativeCaptionDrag()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                ReleaseCapture();
                SendMessage(hwnd, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
            }
            catch { }
        }

        private void BeginNativeResize(string dir)
        {
            if (WindowState == WindowState.Maximized) return;
            int hitTest = 0;
            switch ((dir ?? string.Empty).ToLowerInvariant())
            {
                case "n":  hitTest = HTTOP; break;
                case "s":  hitTest = HTBOTTOM; break;
                case "w":  hitTest = HTLEFT; break;
                case "e":  hitTest = HTRIGHT; break;
                case "nw": hitTest = HTTOPLEFT; break;
                case "ne": hitTest = HTTOPRIGHT; break;
                case "sw": hitTest = HTBOTTOMLEFT; break;
                case "se": hitTest = HTBOTTOMRIGHT; break;
                default: return;
            }
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                ReleaseCapture();
                SendMessage(hwnd, WM_NCLBUTTONDOWN, new IntPtr(hitTest), IntPtr.Zero);
            }
            catch { }
        }

        private void ShowNativeSystemMenu()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                IntPtr menu = GetSystemMenu(hwnd, false);
                if (menu == IntPtr.Zero) return;

                bool isMax = WindowState == WindowState.Maximized;
                EnableMenuItem(menu, SC_RESTORE, isMax ? MF_ENABLED : MF_GRAYED);
                EnableMenuItem(menu, SC_MOVE, isMax ? MF_GRAYED : MF_ENABLED);
                EnableMenuItem(menu, SC_SIZE, isMax ? MF_GRAYED : MF_ENABLED);
                EnableMenuItem(menu, SC_MAXIMIZE, isMax ? MF_GRAYED : MF_ENABLED);

                POINT pt;
                if (!GetCursorPos(out pt)) return;
                int cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.X, pt.Y, hwnd, IntPtr.Zero);
                if (cmd != 0)
                {
                    SendMessage(hwnd, WM_SYSCOMMAND, new IntPtr(cmd), IntPtr.Zero);
                }
            }
            catch { }
        }

        private void ApplyZoomAction(string action)
        {
            if (webView == null) return;
            double next = webView.ZoomFactor;
            if (string.Equals(action, "in", StringComparison.OrdinalIgnoreCase))
            {
                next = Math.Min(1.5, Math.Round((next + 0.1) * 10.0) / 10.0);
            }
            else if (string.Equals(action, "out", StringComparison.OrdinalIgnoreCase))
            {
                next = Math.Max(0.75, Math.Round((next - 0.1) * 10.0) / 10.0);
            }
            else if (string.Equals(action, "reset", StringComparison.OrdinalIgnoreCase))
            {
                next = 1.0;
            }
            else
            {
                return;
            }
            webView.ZoomFactor = next;
            savedZoomFactor = next;
            PostMessage(new { type = "toast", message = "界面缩放 " + Math.Round(next * 100.0) + "%", tone = "neutral", duration = 1200 });
        }

        private void RestoreWindowBounds()
        {
            try
            {
                if (!File.Exists(WindowStateFile)) return;
                WindowBoundsState saved = json.Deserialize<WindowBoundsState>(File.ReadAllText(WindowStateFile, Encoding.UTF8));
                if (saved == null) return;

                if (saved.ZoomFactor >= 0.75 && saved.ZoomFactor <= 1.5)
                {
                    savedZoomFactor = saved.ZoomFactor;
                }

                double vLeft = SystemParameters.VirtualScreenLeft;
                double vTop = SystemParameters.VirtualScreenTop;
                double vWidth = SystemParameters.VirtualScreenWidth;
                double vHeight = SystemParameters.VirtualScreenHeight;

                if (saved.Width >= MinWidth && saved.Height >= MinHeight)
                {
                    Width = Math.Min(saved.Width, vWidth);
                    Height = Math.Min(saved.Height, vHeight);
                }
                if (saved.HasPosition
                    && saved.Left >= vLeft - 40
                    && saved.Top >= vTop - 10
                    && saved.Left + 120 <= vLeft + vWidth
                    && saved.Top + 60 <= vTop + vHeight)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = saved.Left;
                    Top = saved.Top;
                }
                if (saved.Maximized)
                {
                    WindowState = WindowState.Maximized;
                }
            }
            catch { }
        }

        private void SaveWindowBounds()
        {
            try
            {
                Rect bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
                WindowBoundsState state = new WindowBoundsState
                {
                    Left = bounds.IsEmpty ? Left : bounds.Left,
                    Top = bounds.IsEmpty ? Top : bounds.Top,
                    Width = bounds.IsEmpty ? Width : Math.Max(MinWidth, bounds.Width),
                    Height = bounds.IsEmpty ? Height : Math.Max(MinHeight, bounds.Height),
                    Maximized = WindowState == WindowState.Maximized,
                    ZoomFactor = savedZoomFactor >= 0.75 && savedZoomFactor <= 1.5 ? savedZoomFactor : 1.0,
                    HasPosition = true
                };
                string dir = Path.GetDirectoryName(WindowStateFile);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(WindowStateFile, json.Serialize(state), new UTF8Encoding(false));
            }
            catch { }
        }

        private void ApplyThemeFromUi(string mode)
        {
            AppleThemeMode target = string.Equals(mode, "dark", StringComparison.OrdinalIgnoreCase)
                ? AppleThemeMode.Dark
                : AppleThemeMode.Light;
            currentTheme = target;
            controller.SavePreferredTheme(target);
            AppleDesignTokens.ApplyTheme(target);
            Background = CreateBrush(target == AppleThemeMode.Dark ? "#000000" : "#F5F5F7");
            webView.DefaultBackgroundColor = target == AppleThemeMode.Dark
                ? System.Drawing.Color.FromArgb(255, 0, 0, 0)
                : System.Drawing.Color.FromArgb(255, 245, 245, 247);
            AppleWindowChromeHelper.ApplyNativeChrome(this, target);
            PostMessage(new { type = "theme", mode = target == AppleThemeMode.Dark ? "dark" : "light" });
        }

        private void HandleImportTemplate()
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "导入并替换我的模板库",
                Filter = "模板文件 (*.txt;*.json)|*.txt;*.json|TXT模板 (*.txt)|*.txt|JSON模板 (*.json)|*.json",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dlg.ShowDialog(this) == true)
            {
                controller.ImportTemplateFile(dlg.FileName);
            }
        }

        private void HandleImportShare()
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "导入 10 条喊话分享方案",
                Filter = "喊话分享文件 (*.wgphrases.json)|*.wgphrases.json|JSON文件 (*.json)|*.json",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dlg.ShowDialog(this) == true)
            {
                controller.ImportShareFile(dlg.FileName);
            }
        }

        private void HandleExportShare()
        {
            if (controller.HasProtectedTemplateInCurrentPhrases())
            {
                controller.AppendLog("拦截", "已阻止导出：当前喊话包含软件内置模板或成语合集内容（仅供软件内使用）。");
                PostMessage(new
                {
                    type = "infoSheet",
                    title = "不支持导出",
                    message = "当前 10 条喊话包含软件内置模板或成语合集内容。\n\n软件内的模板仅供软件内使用，不支持导出。请改为自己手写的内容后再导出分享。"
                });
                return;
            }
            SaveFileDialog dlg = new SaveFileDialog
            {
                Title = "导出当前 10 条喊话方案",
                Filter = "喊话分享文件 (*.wgphrases.json)|*.wgphrases.json",
                DefaultExt = "wgphrases.json",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = "我的喊话方案.wgphrases.json"
            };
            if (dlg.ShowDialog(this) == true)
            {
                controller.ExportShareFile(dlg.FileName);
            }
        }

        private void PushInitialSnapshot()
        {
            List<object> logs = new List<object>(controller.Logs.Count);
            foreach (LogEntry e in controller.Logs)
            {
                logs.Add(SerializeLog(e));
            }

            PostMessage(new
            {
                type = "init",
                version = ToolCompatibility.ToolVersion,
                theme = currentTheme == AppleThemeMode.Dark ? "dark" : "light",
                maximized = WindowState == WindowState.Maximized,
                state = BuildStateObject(),
                phrases = BuildPhrasesArray(),
                templates = BuildTemplatesObject(),
                presets = controller.BuildPresetsPayload(),
                idioms = controller.BuildIdiomsPayload(),
                upgradeNotice = ConsumePendingUpgradeNotice(),
                showWhatsNew = ShouldShowWhatsNewOnBoot(),
                logs = logs
            });
        }

        private string GetWhatsNewMarkerFilePath()
        {
            return Path.Combine(controller.ToolDirectoryPath, "已读版本公告.txt");
        }

        private bool ShouldShowWhatsNewOnBoot()
        {
            try
            {
                string marker = GetWhatsNewMarkerFilePath();
                if (File.Exists(marker))
                {
                    string seen = (File.ReadAllText(marker, Encoding.UTF8) ?? string.Empty).Trim();
                    if (string.Equals(seen, ToolCompatibility.ToolVersion, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
            }
            catch
            {
            }
            return true;
        }

        private void MarkWhatsNewSeen()
        {
            try
            {
                Directory.CreateDirectory(controller.ToolDirectoryPath);
                File.WriteAllText(GetWhatsNewMarkerFilePath(), ToolCompatibility.ToolVersion, new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        private string ConsumePendingUpgradeNotice()
        {
            string notice = VersionAuthority.PendingUpgradeNotice;
            VersionAuthority.PendingUpgradeNotice = null;
            if (!string.IsNullOrWhiteSpace(notice))
            {
                try { controller.AppendLog("更新", notice); } catch { }
            }
            return notice;
        }

        private void PushPhrases()
        {
            if (!webReady) return;
            PostMessage(new
            {
                type = "phrases",
                phrases = BuildPhrasesArray()
            });
        }

        private void PushState()
        {
            if (!webReady) return;
            PostMessage(new
            {
                type = "state",
                state = BuildStateObject()
            });
        }

        private void PushTemplates()
        {
            if (!webReady) return;
            PostMessage(new
            {
                type = "templates",
                templates = BuildTemplatesObject()
            });
        }

        private void PushPresets()
        {
            if (!webReady) return;
            PostMessage(new
            {
                type = "presets",
                presets = controller.BuildPresetsPayload()
            });
        }

        private void PushLog(LogEntry entry)
        {
            if (!webReady || entry == null) return;
            PostMessage(new
            {
                type = "log",
                entry = SerializeLog(entry)
            });
        }

        private object BuildPhrasesArray()
        {
            List<object> rows = new List<object>(ShoutController.PhraseCount);
            for (int i = 0; i < ShoutController.PhraseCount; i++)
            {
                string raw = controller.CurrentPhrases[i] ?? string.Empty;
                RowIssue issue = controller.GetRowIssue(i);
                rows.Add(new
                {
                    index = i,
                    text = raw,
                    all = Patcher.IsAllAudienceForTesting(raw),
                    length = raw.Trim().Length,
                    issue = issue == null ? null : new
                    {
                        message = issue.Message,
                        tone = ToneToString(issue.Tone)
                    }
                });
            }
            return rows;
        }

        private object BuildStateObject()
        {
            WeGameStatus wg = controller.WeGameStatus ?? new WeGameStatus();
            WorkflowPresentation wf = controller.Workflow ?? new WorkflowPresentation { Message = "正在检查状态…", Tone = SemanticTone.Neutral };
            StatusBadgePresentation safety = controller.SafetyBadge ?? new StatusBadgePresentation("安全检查：准备中", SemanticTone.Neutral);
            StatusBadgePresentation compat = controller.CompatibilityBadge ?? new StatusBadgePresentation("校验：检测中", SemanticTone.Neutral);
            TelemetrySnapshot tm = controller.Telemetry;

            return new
            {
                runningAsAdmin = controller.RunningAsAdministrator,
                patchBusy = controller.PatchBusy,
                patchApplied = controller.PatchAppliedThisSession,
                isPatchReady = controller.IsPatchReady,
                serverStartError = controller.ServerStartError ?? string.Empty,
                cacheProbe = new
                {
                    state = controller.CacheProbe.State.ToString(),
                    summary = controller.CacheProbe.Summary ?? string.Empty,
                    detail = controller.CacheProbe.Detail ?? string.Empty,
                    patchVersion = controller.CacheProbe.PatchVersion ?? string.Empty,
                    isChecking = controller.CacheProbe.IsChecking,
                    hotUpdateDetected = controller.CacheProbe.HotUpdateDetected,
                    forceCompatible = controller.CacheProbe.ForceCompatible
                },
                hasConfirmed = controller.HasConfirmedContent,
                draftDirty = controller.DraftDirty,
                pendingChanges = controller.PendingChangeCount,
                canUndo = controller.CanUndo,
                canRedo = controller.CanRedo,
                protectionPaused = controller.ProtectionPaused,
                serverRunning = controller.ServerRunning,
                phraseRequestCount = controller.LastPhraseRequestCount,
                compatCode = controller.CompatibilityCode,
                maxPhraseLength = Patcher.MaxPhraseLength,
                weGameMaxLength = Patcher.WeGameMaxPhraseLength,
                cacheStatusText = controller.CacheStatusText ?? string.Empty,
                cacheStatusTone = ToneToString(controller.CacheStatusTone),
                progressValue = controller.ProgressValue,
                progressText = controller.ProgressText ?? string.Empty,
                progressTone = ToneToString(controller.ProgressTone),
                phraseFilePath = controller.PhraseFilePath ?? string.Empty,
                logFilePath = controller.LogFilePath ?? string.Empty,
                selectedTemplateLabel = controller.SelectedTemplateLabel ?? string.Empty,
                authorUrl = WorkflowGuide.ProductHomeUrl,
                authorSignature = WorkflowGuide.ProductSignature,
                weGame = new
                {
                    isRunning = wg.IsRunning,
                    version = string.IsNullOrWhiteSpace(wg.Version) ? "未知" : wg.Version,
                    assistantVersion = string.IsNullOrWhiteSpace(wg.AssistantVersion) ? "未知" : wg.AssistantVersion,
                    executablePath = wg.ExecutablePath ?? string.Empty
                },
                workflow = new
                {
                    message = wf.Message ?? string.Empty,
                    tone = ToneToString(wf.Tone),
                    readyToApply = wf.ReadyToApply,
                    applyTooltip = wf.ApplyTooltip ?? string.Empty
                },
                safety = new
                {
                    text = safety.Text ?? string.Empty,
                    tone = ToneToString(safety.Tone)
                },
                compat = new
                {
                    text = compat.Text ?? string.Empty,
                    tone = ToneToString(compat.Tone)
                },
                telemetry = new
                {
                    serverText = tm.ServerText ?? string.Empty,
                    serverTone = ToneToString(tm.ServerTone),
                    connectionText = tm.ConnectionText ?? string.Empty,
                    connectionTone = ToneToString(tm.ConnectionTone),
                    pageConnected = tm.PageConnected,
                    planText = tm.PlanText ?? string.Empty,
                    planTone = ToneToString(tm.PlanTone),
                    planTooltip = tm.PlanTooltip ?? string.Empty,
                    verifyText = tm.VerifyText ?? string.Empty,
                    verifyTone = ToneToString(tm.VerifyTone),
                    pureMode = tm.PureMode,
                    announceEnabled = tm.AnnounceEnabled
                }
            };
        }

        private object BuildTemplatesObject()
        {
            TemplateLibrary lib = controller.Library;
            List<object> themes = new List<object>();
            if (lib != null)
            {
                string[] themeNames = lib.GetThemeNames();
                for (int t = 0; t < themeNames.Length; t++)
                {
                    string[] packNames = lib.GetPackNames(t);
                    List<object> packs = new List<object>(packNames.Length);
                    for (int p = 0; p < packNames.Length; p++)
                    {
                        packs.Add(new
                        {
                            index = p,
                            name = packNames[p],
                            lines = lib.GetPack(t, p)
                        });
                    }
                    themes.Add(new
                    {
                        index = t,
                        name = themeNames[t],
                        packs = packs
                    });
                }
            }
            return new
            {
                available = lib != null,
                source = controller.SelectedTemplateSource ?? "builtin",
                hasCustom = controller.HasCustomTemplateFile,
                selectedTheme = controller.SelectedThemeIndex,
                selectedPack = controller.SelectedPackIndex,
                selectedLabel = controller.SelectedTemplateLabel ?? string.Empty,
                userTemplates = controller.GetUserTemplatesSnapshot(),
                themeCount = lib == null ? 0 : lib.ThemeCount,
                packCount = lib == null ? 0 : lib.PackCount,
                phraseCount = lib == null ? 0 : lib.PhraseCount,
                themes = themes
            };
        }

        private static object SerializeLog(LogEntry e)
        {
            return new
            {
                time = e.Timestamp.ToString("HH:mm:ss"),
                level = e.Level ?? "信息",
                message = e.Message ?? string.Empty,
                tone = ToneToString(e.Tone)
            };
        }

        private void PostMessage(object payload)
        {
            if (!webReady || webView == null || webView.CoreWebView2 == null) return;
            try
            {
                string raw = json.Serialize(payload);
                if (Dispatcher.CheckAccess())
                {
                    webView.CoreWebView2.PostWebMessageAsJson(raw);
                }
                else
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            if (webView != null && webView.CoreWebView2 != null)
                            {
                                webView.CoreWebView2.PostWebMessageAsJson(raw);
                            }
                        }
                        catch { }
                    }));
                }
            }
            catch { }
        }

        private static string LoadEmbeddedHtml()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(EmbeddedHtmlName))
            {
                if (stream != null)
                {
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        return reader.ReadToEnd();
                    }
                }
            }

            string diskFallback = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "webui", "index.html");
            if (File.Exists(diskFallback))
            {
                return File.ReadAllText(diskFallback, Encoding.UTF8);
            }
            return "<!doctype html><meta charset='utf-8'><body style='font-family:sans-serif;padding:40px'>未找到内置界面资源。</body>";
        }

        private static string MaterializeWebAssets(string html)
        {
            try
            {
                string webDir = Path.Combine(
                    StartupGuard.GetSafeLocalAppDataRoot(),
                    "WeGameShoutTool",
                    "WebUI");
                Directory.CreateDirectory(webDir);
                string target = Path.Combine(webDir, "index.html");

                byte[] incoming = Encoding.UTF8.GetBytes(html);
                bool needsWrite = !File.Exists(target);
                if (!needsWrite)
                {
                    byte[] existing = File.ReadAllBytes(target);
                    needsWrite = !HashesEqual(existing, incoming);
                }
                if (needsWrite)
                {
                    File.WriteAllBytes(target, incoming);
                }
                return webDir;
            }
            catch
            {
                return null;
            }
        }

        private static bool HashesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            using (SHA256 sha = SHA256.Create())
            {
                byte[] ha = sha.ComputeHash(a);
                byte[] hb = sha.ComputeHash(b);
                for (int i = 0; i < ha.Length; i++)
                {
                    if (ha[i] != hb[i]) return false;
                }
                return true;
            }
        }

        private static string ToneToString(SemanticTone tone)
        {
            switch (tone)
            {
                case SemanticTone.Accent: return "accent";
                case SemanticTone.Success: return "success";
                case SemanticTone.Warning: return "warning";
                case SemanticTone.Danger: return "danger";
                default: return "neutral";
            }
        }

        private static string GetString(Dictionary<string, object> map, string key)
        {
            object val;
            if (map.TryGetValue(key, out val) && val != null) return Convert.ToString(val);
            return string.Empty;
        }

        private static bool TryGetInt(Dictionary<string, object> map, string key, out int value)
        {
            value = 0;
            object val;
            if (map != null && map.TryGetValue(key, out val) && val != null)
            {
                return int.TryParse(Convert.ToString(val), out value);
            }
            return false;
        }

        private static int GetInt(Dictionary<string, object> map, string key)
        {
            object val;
            if (map.TryGetValue(key, out val) && val != null)
            {
                int parsed;
                if (int.TryParse(Convert.ToString(val), out parsed)) return parsed;
            }
            return 0;
        }

        private static int[] GetIntArray(Dictionary<string, object> map, string key)
        {
            object val;
            if (!map.TryGetValue(key, out val) || val == null) return new int[0];
            System.Collections.ArrayList arr = val as System.Collections.ArrayList;
            if (arr != null)
            {
                int[] res = new int[arr.Count];
                for (int i = 0; i < arr.Count; i++)
                {
                    int parsed;
                    res[i] = int.TryParse(Convert.ToString(arr[i]), out parsed) ? parsed : -1;
                }
                return res;
            }
            object[] objArr = val as object[];
            if (objArr != null)
            {
                int[] res = new int[objArr.Length];
                for (int i = 0; i < objArr.Length; i++)
                {
                    int parsed;
                    res[i] = int.TryParse(Convert.ToString(objArr[i]), out parsed) ? parsed : -1;
                }
                return res;
            }
            return new int[0];
        }

        private static bool GetBool(Dictionary<string, object> map, string key)
        {
            object val;
            if (map.TryGetValue(key, out val) && val != null)
            {
                if (val is bool) return (bool)val;
                bool parsed;
                if (bool.TryParse(Convert.ToString(val), out parsed)) return parsed;
            }
            return false;
        }

        private static Brush CreateBrush(string hex)
        {
            Color color = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
