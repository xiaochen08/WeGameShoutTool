using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace WeGameShoutTool.Ui
{
    /// <summary>
    /// 自动检测并补全 Microsoft Edge WebView2 运行时：
    /// 1. 同时支持 API 检测 + 磁盘直扫（EdgeWebView\Application\<ver>\msedgewebview2.exe），
    ///    即使系统注册表损坏或被精简工具误删项也能直接定位运行时文件夹启动新版界面。
    /// 2. 正确识别微软安装器退出码 -2147219416 (0x80040828 = 已为系统安装)，不再误报失败。
    /// 3. 严格在 Application.OnExplicitShutdown 模式下展示安装弹窗，避免 WPF 误终结 Application 生命周期。
    /// </summary>
    internal static class WebView2Bootstrap
    {
        public const string InstallerResource = "WeGameShoutTool.runtime.MicrosoftEdgeWebView2Setup.exe";
        public const string OfficialDownloadUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
        public const string OfficialPageUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";
        public const int ExitCodeAlreadyInstalled = unchecked((int)0x80040828); // -2147219416

        public static bool IsAlreadyInstalledExitCode(int exitCode)
        {
            return exitCode == ExitCodeAlreadyInstalled;
        }

        public static bool EnsureRuntimeOrOfferInstall(out string detectedVersion, out string explicitBrowserFolder)
        {
            detectedVersion = null;
            explicitBrowserFolder = null;
            string diagError;

            // Attempt 1: Standard WebView2 API check
            if (WebView2ShoutWindow.IsRuntimeAvailable(out detectedVersion, out diagError))
            {
                return true;
            }
            StartupGuard.WriteBreadcrumb("WebView2 API check #1 failed: " + (diagError ?? "empty") + " | loader=" + (StartupGuard.LastNativeLoaderStatus ?? "none"));

            // Attempt 2: Reload native WebView2Loader.dll (with TEMP fallback) and re-check
            StartupGuard.EnsureNativeWebView2LoaderPublic();
            if (WebView2ShoutWindow.IsRuntimeAvailable(out detectedVersion, out diagError))
            {
                StartupGuard.WriteBreadcrumb("WebView2 API check #2 succeeded after loader reload: " + detectedVersion);
                return true;
            }
            StartupGuard.WriteBreadcrumb("WebView2 API check #2 failed: " + (diagError ?? "empty") + " | loader=" + (StartupGuard.LastNativeLoaderStatus ?? "none"));

            // Attempt 3: Direct disk/registry scan for msedgewebview2.exe (handles broken/desynced registry)
            string diskVer;
            string diskFolder = FindWebView2FolderOnDisk(out diskVer);
            if (!string.IsNullOrEmpty(diskFolder))
            {
                explicitBrowserFolder = diskFolder;
                detectedVersion = diskVer ?? "disk";
                StartupGuard.WriteBreadcrumb("WebView2 found directly on disk: " + diskFolder + " (ver=" + detectedVersion + ")");
                return true;
            }

                // Attempt 4: Run bundled Microsoft Evergreen Bootstrapper (with user retry support; never falls back to legacy UI)
                while (true)
                {
                    string installError;
                    int installExitCode;
                    bool userCancelled;
                    bool installed = RunAutoInstallDialog(out installError, out installExitCode, out userCancelled);
                    if (userCancelled)
                    {
                        StartupGuard.WriteBreadcrumb("User cancelled WebView2 auto-install dialog");
                        return false;
                    }

                    if (installed || IsAlreadyInstalledExitCode(installExitCode))
                    {
                        if (IsAlreadyInstalledExitCode(installExitCode))
                        {
                            StartupGuard.WriteBreadcrumb("WebView2 setup returned 0x80040828 (already installed for system). Re-scanning...");
                        }

                        for (int i = 0; i < 5; i++)
                        {
                            StartupGuard.EnsureNativeWebView2LoaderPublic();
                            if (WebView2ShoutWindow.IsRuntimeAvailable(out detectedVersion, out diagError))
                            {
                                StartupGuard.WriteBreadcrumb("WebView2 available after bootstrap: " + detectedVersion);
                                return true;
                            }
                            diskFolder = FindWebView2FolderOnDisk(out diskVer);
                            if (!string.IsNullOrEmpty(diskFolder))
                            {
                                explicitBrowserFolder = diskFolder;
                                detectedVersion = diskVer ?? "disk";
                                StartupGuard.WriteBreadcrumb("WebView2 folder located after bootstrap: " + diskFolder);
                                return true;
                            }
                            System.Threading.Thread.Sleep(600);
                        }

                        if (IsAlreadyInstalledExitCode(installExitCode))
                        {
                            installError = "系统注册表提示 WebView2 已安装（0x80040828），但未找到有效的 msedgewebview2.exe 运行文件（可能被系统精简工具删除）。建议在 Windows 应用设置中修复或下载微软官方安装包重新安装。";
                        }
                    }

                    StartupGuard.WriteBreadcrumb("WebView2 auto-install did not produce usable runtime: " + (installError ?? diagError ?? "unknown") + " | loader=" + (StartupGuard.LastNativeLoaderStatus ?? "none"));
                    if (!PromptRetryOrOpenDownload(installError ?? diagError))
                    {
                        return false;
                    }
                }
        }

        private static void AddWebViewSearchRoot(System.Collections.Generic.List<string> list, Environment.SpecialFolder folder, string productDir)
        {
            try
            {
                string basePath = Environment.GetFolderPath(folder);
                if (string.IsNullOrWhiteSpace(basePath)) return;
                basePath = basePath.Trim().Trim('"');
                if (!Path.IsPathRooted(basePath)) return;
                list.Add(Path.Combine(basePath, "Microsoft", productDir, "Application"));
            }
            catch
            {
            }
        }

        public static string FindWebView2FolderOnDisk(out string version)
        {
            version = null;
            System.Collections.Generic.List<string> roots = new System.Collections.Generic.List<string>(6);
            AddWebViewSearchRoot(roots, Environment.SpecialFolder.ProgramFilesX86, "EdgeWebView");
            AddWebViewSearchRoot(roots, Environment.SpecialFolder.ProgramFiles, "EdgeWebView");
            AddWebViewSearchRoot(roots, Environment.SpecialFolder.LocalApplicationData, "EdgeWebView");
            AddWebViewSearchRoot(roots, Environment.SpecialFolder.ProgramFilesX86, "Edge");
            AddWebViewSearchRoot(roots, Environment.SpecialFolder.ProgramFiles, "Edge");

            string bestDir = null;
            Version bestVer = null;

            foreach (string root in roots)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
                    // Check direct registry "location" folder first
                    string directExe = Path.Combine(root, "msedgewebview2.exe");
                    if (File.Exists(directExe))
                    {
                        FileVersionInfo info = FileVersionInfo.GetVersionInfo(directExe);
                        Version pv = VersionAuthority.ParseNormalizedVersion(info.FileVersion);
                        if (bestDir == null || (pv != null && (bestVer == null || pv.CompareTo(bestVer) > 0)))
                        {
                            bestDir = root;
                            bestVer = pv;
                            version = info.FileVersion;
                        }
                    }

                    foreach (string sub in Directory.GetDirectories(root))
                    {
                        string subName = Path.GetFileName(sub) ?? string.Empty;
                        Version sv = VersionAuthority.ParseNormalizedVersion(subName);
                        if (sv == null) continue;
                        string exe = Path.Combine(sub, "msedgewebview2.exe");
                        if (!File.Exists(exe)) continue;
                        if (bestDir == null || bestVer == null || sv.CompareTo(bestVer) > 0)
                        {
                            bestDir = sub;
                            bestVer = sv;
                            version = subName;
                        }
                    }
                }
                catch
                {
                }
            }

            if (bestDir != null) return bestDir;

            // Check registry "location" hint as fallback
            string clientId = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
            string[] regPaths = new string[]
            {
                @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\" + clientId,
                @"SOFTWARE\Microsoft\EdgeUpdate\Clients\" + clientId
            };
            foreach (string rp in regPaths)
            {
                foreach (var hive in new Microsoft.Win32.RegistryKey[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
                {
                    try
                    {
                        using (var k = hive.OpenSubKey(rp, false))
                        {
                            if (k == null) continue;
                            string loc = (k.GetValue("location") as string ?? string.Empty).Trim().Trim('"');
                            string pv = (k.GetValue("pv") as string ?? string.Empty).Trim().Trim('"');
                            if (!string.IsNullOrWhiteSpace(loc) && Path.IsPathRooted(loc) && Directory.Exists(loc))
                            {
                                string candidate = loc;
                                if (!string.IsNullOrWhiteSpace(pv))
                                {
                                    string subCandidate = Path.Combine(loc, pv);
                                    if (Directory.Exists(subCandidate))
                                    {
                                        candidate = subCandidate;
                                    }
                                }
                                if (File.Exists(Path.Combine(candidate, "msedgewebview2.exe")))
                                {
                                    version = pv;
                                    return Path.GetFullPath(candidate);
                                }
                            }
                        }
                    }
                    catch { }
                }
            }

            return null;
        }

        private static bool RunAutoInstallDialog(out string error, out int exitCode, out bool userCancelled)
        {
            error = null;
            exitCode = int.MinValue;
            userCancelled = false;
            bool success = false;
            bool cancelled = false;
            string capturedError = null;
            int capturedExit = int.MinValue;
            Process runningSetup = null;

            Window dlg = new Window
            {
                Title = "WAGAME 喊话自定义工具",
                Width = 440,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = true,
                ResizeMode = ResizeMode.NoResize
            };

            Border card = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromArgb(26, 0, 0, 0)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(20),
                Padding = new Thickness(26, 24, 26, 22),
                Margin = new Thickness(16),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 26,
                    ShadowDepth = 6,
                    Opacity = 0.16,
                    Color = Colors.Black
                }
            };

            StackPanel stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = "正在自动补全界面运行组件",
                FontFamily = new FontFamily("Noto Sans SC, Microsoft YaHei UI"),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(29, 29, 31)),
                Margin = new Thickness(0, 0, 0, 8)
            });

            stack.Children.Add(new TextBlock
            {
                Text = "检测到当前电脑需要修复或安装 Microsoft Edge WebView2 运行时。\n正在自动为您静默处理（官方组件，约 5–15 秒），完成后将直接打开新版界面。",
                FontFamily = new FontFamily("Noto Sans SC, Microsoft YaHei UI"),
                FontSize = 12.5,
                LineHeight = 19,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 100, 108)),
                Margin = new Thickness(0, 0, 0, 16)
            });

            ProgressBar bar = new ProgressBar
            {
                Height = 6,
                IsIndeterminate = true,
                Foreground = new SolidColorBrush(Color.FromRgb(0, 113, 227)),
                Background = new SolidColorBrush(Color.FromRgb(235, 235, 240)),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 8)
            };
            stack.Children.Add(bar);

            TextBlock status = new TextBlock
            {
                Text = "正在准备微软官方安装引导程序…",
                FontFamily = new FontFamily("Noto Sans SC, Microsoft YaHei UI"),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(110, 110, 115)),
                Margin = new Thickness(0, 0, 0, 18)
            };
            stack.Children.Add(status);

            StackPanel btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Button cancelBtn = BuildPillButton("取消并退出", delegate
            {
                cancelled = true;
                capturedError = "用户已取消自动安装";
                try { if (runningSetup != null && !runningSetup.HasExited) runningSetup.Kill(); } catch { }
                dlg.Close();
            });
            btnRow.Children.Add(cancelBtn);
            stack.Children.Add(btnRow);
            card.Child = stack;
            dlg.Content = card;

            dlg.Loaded += delegate
            {
                Task.Run(delegate
                {
                    try
                    {
                        string setupPath = PrepareBootstrapperExecutable(delegate(string msg)
                        {
                            try { dlg.Dispatcher.BeginInvoke(new Action(delegate { status.Text = msg; })); } catch { }
                        });
                        if (cancelled) return;

                        try { dlg.Dispatcher.BeginInvoke(new Action(delegate { status.Text = "正在静默安装 WebView2 运行时，请稍候…"; })); } catch { }

                        ProcessStartInfo psi = new ProcessStartInfo
                        {
                            FileName = setupPath,
                            Arguments = "/silent /install",
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        using (Process p = Process.Start(psi))
                        {
                            runningSetup = p;
                            if (p == null)
                            {
                                capturedError = "无法启动官方安装程序。";
                            }
                            else
                            {
                                bool exited = p.WaitForExit(180000);
                                if (!exited)
                                {
                                    try { p.Kill(); } catch { }
                                    capturedError = "安装超时（超过 3 分钟），请检查网络连接。";
                                }
                                else
                                {
                                    capturedExit = p.ExitCode;
                                    if (p.ExitCode == 0 || p.ExitCode == 3010)
                                    {
                                        success = true;
                                    }
                                    else if (IsAlreadyInstalledExitCode(p.ExitCode))
                                    {
                                        success = false;
                                    }
                                    else
                                    {
                                        capturedError = "安装程序返回错误码：" + p.ExitCode + "（0x" + p.ExitCode.ToString("X8") + "，可能是网络受限或安全软件拦截）。";
                                    }
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        capturedError = ex.Message;
                    }
                    finally
                    {
                        runningSetup = null;
                        if (!cancelled)
                        {
                            try { dlg.Dispatcher.BeginInvoke(new Action(delegate { dlg.Close(); })); } catch { }
                        }
                    }
                });
            };

            try
            {
                dlg.ShowDialog();
            }
            catch (Exception ex)
            {
                capturedError = ex.Message;
            }

            error = capturedError;
            exitCode = capturedExit;
            userCancelled = cancelled;
            return success && !cancelled;
        }

        private static string PrepareBootstrapperExecutable(Action<string> report)
        {
            string dir = Path.Combine(
                StartupGuard.GetSafeLocalAppDataRoot(),
                "WeGameShoutTool",
                "runtime");
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, "MicrosoftEdgeWebView2Setup.exe");

            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(InstallerResource))
                {
                    if (s != null && s.Length > 500000)
                    {
                        if (!File.Exists(target) || new FileInfo(target).Length != s.Length)
                        {
                            if (report != null) report("正在释放内置微软官方组件…");
                            string tmp = target + ".tmp";
                            using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.Read))
                            {
                                s.CopyTo(fs);
                            }
                            if (File.Exists(target)) File.Delete(target);
                            File.Move(tmp, target);
                        }
                        return target;
                    }
                }
            }
            catch (Exception ex)
            {
                StartupGuard.WriteBreadcrumb("Extract embedded WebView2 setup failed: " + ex.Message);
            }

            if (File.Exists(target) && new FileInfo(target).Length > 500000)
            {
                return target;
            }
            if (report != null) report("正在从微软官方下载 WebView2 安装器（约 2MB）…");
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            string dlTmp = target + ".download";
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(OfficialDownloadUrl);
            req.Timeout = 25000;
            req.ReadWriteTimeout = 25000;
            req.AllowAutoRedirect = true;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream input = resp.GetResponseStream())
            using (FileStream output = new FileStream(dlTmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                input.CopyTo(output);
            }
            if (File.Exists(target)) File.Delete(target);
            File.Move(dlTmp, target);
            return target;
        }

        private static bool PromptRetryOrOpenDownload(string reason)
        {
            try
            {
                string msg = "当前电脑缺少 Microsoft Edge WebView2 现代动效界面运行组件，自动补全未能完成。\n\n"
                    + (string.IsNullOrWhiteSpace(reason) ? string.Empty : ("原因：" + reason + "\n\n"))
                    + "• 点击「是」：立即重新尝试自动安装\n"
                    + "• 点击「否」：打开微软官方下载页手动安装（装好后重新打开本软件即可）\n"
                    + "• 点击「取消」：退出软件";
                MessageBoxResult r = MessageBox.Show(
                    msg,
                    "WAGAME 喊话自定义工具",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Warning,
                    MessageBoxResult.Yes);
                if (r == MessageBoxResult.Yes)
                {
                    return true;
                }
                if (r == MessageBoxResult.No)
                {
                    try { Process.Start(new ProcessStartInfo { FileName = OfficialPageUrl, UseShellExecute = true }); } catch { }
                }
            }
            catch { }
            return false;
        }

        private static Button BuildPillButton(string text, Action onClick)
        {
            Button btn = new Button
            {
                Content = text,
                Height = 32,
                Padding = new Thickness(16, 0, 16, 0),
                FontFamily = new FontFamily("Noto Sans SC, Microsoft YaHei UI"),
                FontSize = 12.5,
                Cursor = System.Windows.Input.Cursors.Hand,
                Foreground = new SolidColorBrush(Color.FromRgb(60, 60, 67)),
                Background = new SolidColorBrush(Color.FromRgb(242, 242, 246)),
                BorderThickness = new Thickness(0)
            };
            btn.Template = System.Windows.Markup.XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>"
                + "<Border x:Name='B' CornerRadius='16' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>"
                + "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>"
                + "</Border>"
                + "<ControlTemplate.Triggers>"
                + "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Opacity' Value='0.86'/></Trigger>"
                + "<Trigger Property='IsPressed' Value='True'><Setter TargetName='B' Property='Opacity' Value='0.72'/></Trigger>"
                + "</ControlTemplate.Triggers>"
                + "</ControlTemplate>") as ControlTemplate;
            btn.Click += delegate { onClick(); };
            return btn;
        }
    }
}
