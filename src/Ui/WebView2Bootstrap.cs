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
    /// 自动检测并静默补全 Microsoft Edge WebView2 运行时（Evergreen Bootstrapper）：
    /// - 优先从内嵌资源释放微软官方签名的 MicrosoftEdgeWebView2Setup.exe（~2MB）
    /// - 如需也可自动从微软官方地址下载
    /// - 使用 /silent /install 自动安装，完成后立即复检并直接进入新版 WebView2 界面
    /// </summary>
    internal static class WebView2Bootstrap
    {
        public const string InstallerResource = "WeGameShoutTool.runtime.MicrosoftEdgeWebView2Setup.exe";
        public const string OfficialDownloadUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
        public const string OfficialPageUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

        public static bool EnsureRuntimeOrOfferInstall(out string detectedVersion)
        {
            detectedVersion = null;
            string diagError;

            // Attempt 1: direct check
            if (WebView2ShoutWindow.IsRuntimeAvailable(out detectedVersion, out diagError))
            {
                return true;
            }
            StartupGuard.WriteBreadcrumb("WebView2 initial check failed: " + (diagError ?? "empty version"));

            // Attempt 2: force re-extract native WebView2Loader.dll and re-check
            StartupGuard.EnsureNativeWebView2LoaderPublic();
            if (WebView2ShoutWindow.IsRuntimeAvailable(out detectedVersion, out diagError))
            {
                StartupGuard.WriteBreadcrumb("WebView2 available after loader reload: " + detectedVersion);
                return true;
            }
            StartupGuard.WriteBreadcrumb("WebView2 second check failed: " + (diagError ?? "empty version"));

            // Attempt 3: Check Windows registry directly as extra confirmation
            string regVer = TryReadWebView2VersionFromRegistry();
            if (!string.IsNullOrWhiteSpace(regVer))
            {
                StartupGuard.WriteBreadcrumb("WebView2 registry reports version " + regVer + " but loader failed: " + (diagError ?? "unknown"));
            }

            // Show clean Apple-style bootstrap dialog to automatically install WebView2 runtime
            string installError;
            bool installed = RunAutoInstallDialog(out installError);
            if (installed)
            {
                for (int i = 0; i < 4; i++)
                {
                    StartupGuard.EnsureNativeWebView2LoaderPublic();
                    if (WebView2ShoutWindow.IsRuntimeAvailable(out detectedVersion, out diagError))
                    {
                        StartupGuard.WriteBreadcrumb("WebView2 auto-install succeeded! runtime=" + detectedVersion);
                        return true;
                    }
                    System.Threading.Thread.Sleep(700);
                }
            }

            StartupGuard.WriteBreadcrumb("WebView2 auto-install did not complete: " + (installError ?? diagError ?? "unknown"));
            ShowFallbackNotice(installError ?? diagError);
            return false;
        }

        private static string TryReadWebView2VersionFromRegistry()
        {
            string clientId = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
            string[] paths = new string[]
            {
                @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\" + clientId,
                @"SOFTWARE\Microsoft\EdgeUpdate\Clients\" + clientId
            };
            foreach (string p in paths)
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(p, false))
                    {
                        string pv = k != null ? (k.GetValue("pv") as string) : null;
                        if (!string.IsNullOrWhiteSpace(pv) && pv != "0.0.0.0") return pv;
                    }
                }
                catch { }
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(p, false))
                    {
                        string pv = k != null ? (k.GetValue("pv") as string) : null;
                        if (!string.IsNullOrWhiteSpace(pv) && pv != "0.0.0.0") return pv;
                    }
                }
                catch { }
            }
            return null;
        }

        private static bool RunAutoInstallDialog(out string error)
        {
            error = null;
            bool success = false;
            bool cancelled = false;
            string capturedError = null;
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
                Text = "检测到当前电脑缺少新版界面所需的 Microsoft Edge WebView2 运行时。\n正在自动为您静默安装（官方组件，约 5–15 秒），完成后将直接打开新版界面。",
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
            Button skipBtn = BuildPillButton("跳过（先用兼容界面）", delegate
            {
                cancelled = true;
                capturedError = "用户已跳过自动安装";
                try { if (runningSetup != null && !runningSetup.HasExited) runningSetup.Kill(); } catch { }
                dlg.Close();
            });
            btnRow.Children.Add(skipBtn);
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
                                else if (p.ExitCode == 0 || p.ExitCode == 3010)
                                {
                                    success = true;
                                }
                                else
                                {
                                    capturedError = "安装程序返回错误码：" + p.ExitCode + "（可能是网络受限或安全软件拦截）。";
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
            return success && !cancelled;
        }

        private static string PrepareBootstrapperExecutable(Action<string> report)
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WeGameShoutTool",
                "runtime");
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, "MicrosoftEdgeWebView2Setup.exe");

            // 1. Try embedded official Microsoft bootstrapper first (works even when fwlink is blocked!)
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

            // 2. Fallback: download directly from Microsoft official endpoint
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

        private static void ShowFallbackNotice(string reason)
        {
            try
            {
                string msg = "未能自动完成 Microsoft Edge WebView2 运行时安装，将临时以兼容界面启动。\n\n"
                    + (string.IsNullOrWhiteSpace(reason) ? string.Empty : ("原因：" + reason + "\n\n"))
                    + "点击“是”可打开微软官方下载页手动安装，安装后重新打开软件即可显示完整新版界面。\n点击“否”直接进入兼容界面。";
                MessageBoxResult r = MessageBox.Show(
                    msg,
                    "WAGAME 喊话自定义工具",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information,
                    MessageBoxResult.No);
                if (r == MessageBoxResult.Yes)
                {
                    try { Process.Start(new ProcessStartInfo { FileName = OfficialPageUrl, UseShellExecute = true }); } catch { }
                }
            }
            catch { }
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
