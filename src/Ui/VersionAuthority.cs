using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace WeGameShoutTool.Ui
{
    public enum LegacyLaunchDecision
    {
        Continue = 0,
        RedirectedToLatest = 1,
        Exit = 2
    }

    public sealed class RegistryVersionInfo
    {
        public Version Version;
        public string VersionText;
        public string ExePath;
    }

    /// <summary>
    /// 版本权威与注册表防倒退管理器（HKCU\Software\WeGameShoutTool）：
    /// 1. 新版本启动时写入 LatestVersion 与 LatestExePath 到当前用户注册表（无需管理员权限）。
    /// 2. 旧版本启动时：
    ///    - 若注册表中记录的新版本文件仍存在：自动启动新版本并退出旧版本。
    ///    - 若注册表中记录的新版本文件已被删除/移动：弹窗提示「当前版本已过时，请尽量更新」。
    /// 3. 绝不允许旧版本覆盖/降级注册表中的更高版本记录。
    /// </summary>
    public static class VersionAuthority
    {
        public const string RegistrySubKey = @"Software\WeGameShoutTool";
        public const string ValueLatestVersion = "LatestVersion";
        public const string ValueLatestExePath = "LatestExePath";
        public const string ValueUpdatedUtc = "UpdatedUtc";
        public const string RedirectedArg = "--redirected-from-legacy";

        /// <summary>若本次启动由旧版本自动升级而来，存储提示文案供主窗口 Toast 展示。</summary>
        public static string PendingUpgradeNotice { get; set; }

        public static Version GetCurrentAppVersion()
        {
            return ParseNormalizedVersion(ToolCompatibility.ToolAssemblyVersion)
                ?? ParseNormalizedVersion(ToolCompatibility.ToolVersion)
                ?? new Version(0, 0, 0, 0);
        }

        public static Version ParseNormalizedVersion(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(1).Trim();
            }
            // Strip any suffix after space or hyphen (e.g., "6.25-beta")
            int cut = s.IndexOfAny(new char[] { ' ', '-', '+' });
            if (cut > 0) s = s.Substring(0, cut);

            Version parsed;
            if (!Version.TryParse(s, out parsed))
            {
                return null;
            }
            return new Version(
                Math.Max(0, parsed.Major),
                Math.Max(0, parsed.Minor),
                Math.Max(0, parsed.Build),
                Math.Max(0, parsed.Revision));
        }

        public static int CompareVersionStrings(string a, string b)
        {
            Version va = ParseNormalizedVersion(a);
            Version vb = ParseNormalizedVersion(b);
            if (va == null && vb == null) return 0;
            if (va == null) return -1;
            if (vb == null) return 1;
            return va.CompareTo(vb);
        }

        public static Version TryReadProcessVersion(Process p)
        {
            if (p == null) return null;
            try
            {
                string path = null;
                try { path = p.MainModule != null ? p.MainModule.FileName : null; } catch { }
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
                    Version v = ParseNormalizedVersion(info.FileVersion) ?? ParseNormalizedVersion(info.ProductVersion);
                    if (v != null) return v;
                }
            }
            catch { }

            try
            {
                // Fallback: parse "V6.24" from window title "WeGame 喊话自定义工具 V6.24"
                string title = p.MainWindowTitle ?? string.Empty;
                int vIdx = title.LastIndexOf('V');
                if (vIdx >= 0 && vIdx + 1 < title.Length)
                {
                    Version fromTitle = ParseNormalizedVersion(title.Substring(vIdx + 1));
                    if (fromTitle != null) return fromTitle;
                }
            }
            catch { }

            return null;
        }

        public static string TryReadProcessExePath(Process p)
        {
            if (p == null) return null;
            try
            {
                if (p.MainModule != null && !string.IsNullOrWhiteSpace(p.MainModule.FileName))
                {
                    return Path.GetFullPath(p.MainModule.FileName);
                }
            }
            catch { }
            return null;
        }

        public static RegistryVersionInfo ReadRegistryAuthority()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistrySubKey, false))
                {
                    if (key == null) return null;
                    string verStr = key.GetValue(ValueLatestVersion) as string;
                    string exePath = key.GetValue(ValueLatestExePath) as string;
                    Version parsed = ParseNormalizedVersion(verStr);
                    if (parsed == null) return null;
                    return new RegistryVersionInfo
                    {
                        Version = parsed,
                        VersionText = verStr,
                        ExePath = exePath
                    };
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 仅在当前版本 >= 注册表版本时登记为最新权威版本，严禁降级覆盖。
        /// </summary>
        public static bool RegisterIfLatestOrEqual(out bool wasUpgradedFromOlderRegistry, out string previousRegistryVersion)
        {
            wasUpgradedFromOlderRegistry = false;
            previousRegistryVersion = null;

            string exePath = DesktopIntegration.GetCurrentExecutablePath();
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) return false;

            string fileName = Path.GetFileName(exePath) ?? string.Empty;
            if (fileName.IndexOf("Tests", StringComparison.OrdinalIgnoreCase) >= 0) return false;

            Version selfVer = GetCurrentAppVersion();
            RegistryVersionInfo existing = ReadRegistryAuthority();
            if (existing != null && existing.Version != null)
            {
                int cmp = selfVer.CompareTo(existing.Version);
                if (cmp < 0)
                {
                    // Never downgrade registry!
                    return false;
                }
                if (cmp > 0)
                {
                    wasUpgradedFromOlderRegistry = true;
                    previousRegistryVersion = FormatShortVersion(existing.Version);
                }
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistrySubKey))
                {
                    if (key == null) return false;
                    key.SetValue(ValueLatestVersion, ToolCompatibility.ToolVersion, RegistryValueKind.String);
                    key.SetValue(ValueLatestExePath, Path.GetFullPath(exePath), RegistryValueKind.String);
                    key.SetValue(ValueUpdatedUtc, DateTime.UtcNow.ToString("o"), RegistryValueKind.String);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string FormatShortVersion(Version v)
        {
            if (v == null) return "未知";
            if (v.Build == 0 && v.Revision == 0) return v.Major + "." + v.Minor;
            if (v.Revision == 0) return v.Major + "." + v.Minor + "." + v.Build;
            return v.ToString();
        }

        public static bool IsSameFilePath(string pathA, string pathB)
        {
            if (string.IsNullOrWhiteSpace(pathA) || string.IsNullOrWhiteSpace(pathB)) return false;
            try
            {
                return string.Equals(Path.GetFullPath(pathA), Path.GetFullPath(pathB), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return string.Equals(pathA.Trim(), pathB.Trim(), StringComparison.OrdinalIgnoreCase);
            }
        }

        public static bool HasRedirectedArg(string[] args)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], RedirectedArg, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 启动前检查注册表权威版本：
        /// - 如果注册表有更高版本且文件存在 → 自动启动新版本并退出旧版本。
        /// - 如果注册表有更高版本但文件已被删除 → 提示「当前版本已过时，请尽量更新」。
        /// </summary>
        public static LegacyLaunchDecision CheckRegistryBeforeStart(string[] args)
        {
            if (HasRedirectedArg(args)) return LegacyLaunchDecision.Continue;

            string selfPath = DesktopIntegration.GetCurrentExecutablePath();
            if (!string.IsNullOrWhiteSpace(selfPath))
            {
                string fn = Path.GetFileName(selfPath) ?? string.Empty;
                if (fn.IndexOf("Tests", StringComparison.OrdinalIgnoreCase) >= 0) return LegacyLaunchDecision.Continue;
            }

            RegistryVersionInfo reg = ReadRegistryAuthority();
            if (reg == null || reg.Version == null) return LegacyLaunchDecision.Continue;

            Version selfVer = GetCurrentAppVersion();
            if (selfVer.CompareTo(reg.Version) >= 0) return LegacyLaunchDecision.Continue;

            // Current executable is OLDER than registry authoritative version!
            if (!string.IsNullOrWhiteSpace(reg.ExePath)
                && File.Exists(reg.ExePath)
                && !IsSameFilePath(reg.ExePath, selfPath))
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = reg.ExePath,
                        Arguments = RedirectedArg,
                        WorkingDirectory = Path.GetDirectoryName(reg.ExePath) ?? string.Empty,
                        UseShellExecute = true
                    };
                    Process.Start(psi);
                    return LegacyLaunchDecision.RedirectedToLatest;
                }
                catch
                {
                    // Fall through to outdated prompt if launching newest exe failed
                }
            }

            // Newest version file was deleted/moved (or failed to launch) -> prompt user cleanly!
            bool continueOld = ShowOutdatedVersionDialog(
                FormatShortVersion(selfVer),
                FormatShortVersion(reg.Version),
                reg.ExePath);
            return continueOld ? LegacyLaunchDecision.Continue : LegacyLaunchDecision.Exit;
        }

        private static bool ShowOutdatedVersionDialog(string selfVer, string latestVer, string latestPath)
        {
            bool allowOld = false;
            try
            {
                Window dlg = new Window
                {
                    Title = "WAGAME 喊话自定义工具",
                    Width = 456,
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
                    Text = "当前版本已过时，请尽量更新",
                    FontFamily = new System.Windows.Media.FontFamily("Noto Sans SC, Microsoft YaHei UI"),
                    FontSize = 17,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(201, 24, 28)),
                    Margin = new Thickness(0, 0, 0, 10)
                });

                string pathLine = string.IsNullOrWhiteSpace(latestPath)
                    ? "原新版本文件路径已不可用。"
                    : ("新版本文件已被移动或删除：" + latestPath);
                stack.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = "系统记录到你曾运行过更新的版本（V" + latestVer + "），" + pathLine
                        + "\n当前打开的是旧版本（V" + selfVer + "），部分功能可能已过时，请尽量更新至最新版本。",
                    FontFamily = new System.Windows.Media.FontFamily("Noto Sans SC, Microsoft YaHei UI"),
                    FontSize = 12.5,
                    LineHeight = 19,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(85, 85, 92)),
                    Margin = new Thickness(0, 0, 0, 20)
                });

                System.Windows.Controls.StackPanel btnRow = new System.Windows.Controls.StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right
                };

                System.Windows.Controls.Button biliBtn = BuildBtn("去 B 站获取新版", false, delegate
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = WorkflowGuide.ProductHomeUrl,
                            UseShellExecute = true
                        });
                    }
                    catch { }
                });
                biliBtn.Margin = new Thickness(0, 0, 8, 0);

                System.Windows.Controls.Button oldBtn = BuildBtn("仍要打开旧版", false, delegate
                {
                    allowOld = true;
                    dlg.Close();
                });
                oldBtn.Margin = new Thickness(0, 0, 8, 0);

                System.Windows.Controls.Button exitBtn = BuildBtn("退出", true, delegate
                {
                    allowOld = false;
                    dlg.Close();
                });
                exitBtn.IsDefault = true;
                exitBtn.IsCancel = true;

                btnRow.Children.Add(biliBtn);
                btnRow.Children.Add(oldBtn);
                btnRow.Children.Add(exitBtn);
                stack.Children.Add(btnRow);
                card.Child = stack;
                dlg.Content = card;
                card.MouseLeftButtonDown += delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
                {
                    if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) dlg.DragMove();
                };
                dlg.ShowDialog();
                return allowOld;
            }
            catch
            {
                MessageBoxResult r = MessageBox.Show(
                    "当前版本已过时（V" + selfVer + " < V" + latestVer + "），新版本文件已被删除。\n请尽量更新！\n\n点击“是”继续打开旧版，点击“否”退出。",
                    "WAGAME 喊话自定义工具",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    MessageBoxResult.No);
                return r == MessageBoxResult.Yes;
            }
        }

        private static System.Windows.Controls.Button BuildBtn(string text, bool primary, Action onClick)
        {
            System.Windows.Controls.Button btn = new System.Windows.Controls.Button
            {
                Content = text,
                MinWidth = 76,
                Height = 32,
                Padding = new Thickness(14, 0, 14, 0),
                FontFamily = new System.Windows.Media.FontFamily("Noto Sans SC, Microsoft YaHei UI"),
                FontSize = 12.5,
                FontWeight = primary ? FontWeights.Medium : FontWeights.Normal,
                Cursor = System.Windows.Input.Cursors.Hand,
                Foreground = primary
                    ? System.Windows.Media.Brushes.White
                    : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(29, 29, 31)),
                Background = primary
                    ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 113, 227))
                    : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(242, 242, 246)),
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
    }
}
