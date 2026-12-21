using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace WeGameShoutTool.Ui
{
    internal enum AppPage
    {
        Phrases = 0,
        Templates = 1,
        Protection = 2,
        Logs = 3
    }

    /// <summary>
    /// 苹果官网（apple.com.cn）设计语言主窗口：
    /// 顶部 50px 纯净水平导航栏 + Windows 11 原生三联窗口按钮（最小化/最大化/关闭）
    /// + #F5F5F7 高级浅灰大画布 + 18px 大圆角纯白 Bento 卡片 + #0071E3 官网蓝全圆角 Pill 按钮。
    /// 字体使用 Noto Sans SC 真实字重 + Grayscale 平滑渲染，杜绝 WPF 伪粗体发糊。
    /// </summary>
    internal sealed class AppleShoutWindow : Window
    {
        private readonly ShoutController controller;
        private readonly AppleToastHost toastHost = new AppleToastHost();
        private readonly AppleSheetOverlay sheetOverlay = new AppleSheetOverlay();
        private readonly AppleCommandPalette commandPalette = new AppleCommandPalette();

        // Shell containers
        private Border windowRoot;
        private Border topNavBar;
        private Border topNavDivider;
        private Border brandIcon;
        private Path brandIconGlyph;
        private TextBlock brandTitle;
        private Border bottomBar;
        private Border bottomDivider;
        private ContentControl pageHost;
        private AppleStatusPill navStatusPill;
        private AppleButton navAdminBtn;
        private AppleButton themeToggleBtn;
        private AppleButton cmdBtn;
        private TextBlock footerAuthorLink;

        // Top navigation items
        private readonly List<TopNavItem> navItems = new List<TopNavItem>();
        private AppPage currentPage = AppPage.Phrases;

        // Bottom persistent bar
        private TextBlock bottomCacheText;
        private AppleStatusPill bottomSafetyPill;
        private AppleButton bottomUndoBtn;
        private AppleButton bottomRedoBtn;
        private AppleButton bottomSaveBtn;
        private AppleButton bottomApplyBtn;

        // Views
        private FrameworkElement phrasesView;
        private FrameworkElement templatesView;
        private FrameworkElement protectionView;
        private FrameworkElement logsView;

        // Phrases view controls
        private Border workflowBanner;
        private AppleStatusDot workflowDot;
        private TextBlock workflowText;
        private AppleButton revertDraftBtn;
        private readonly PhraseRowControl[] phraseRowControls = new PhraseRowControl[ShoutController.PhraseCount];
        private bool suppressRowEvents;
        private int dragSourceIndex = -1;

        // Templates view controls
        private AppleSegmentedControl tplSourceSegment;
        private TextBox tplSearchBox;
        private AppleSelect tplTargetSlotSelect;
        private Grid tplBrowseGrid;
        private StackPanel tplThemeList;
        private WrapPanel tplPackGrid;
        private StackPanel tplPreviewList;
        private TextBlock tplPreviewHeader;
        private Border tplSearchResultCard;
        private StackPanel tplSearchResults;
        private int selectedPreviewSlot;

        // Protection view controls
        private Border heroCard;
        private AppleStatusDot heroDot;
        private TextBlock heroTitle;
        private TextBlock heroSubtitle;
        private TextBlock heroProgressPct;
        private AppleProgressBar heroProgressBar;
        private TextBlock heroProgressLabel;
        private AppleButton heroRepairBtn;
        private AppleButton heroPauseBtn;
        private AppleButton heroApplyBtn;
        private MetricCardControl metricServer;
        private MetricCardControl metricConnection;
        private MetricCardControl metricPlan;
        private MetricCardControl metricVerify;
        private TextBlock envWeGameState;
        private TextBlock envWeGameVer;
        private TextBlock envAssistantVer;
        private TextBlock envCompat;
        private TextBlock envPath;
        private TextBlock envPureMode;
        private TextBlock envAnnounce;

        // Logs view controls
        private AppleSegmentedControl logFilterSegment;
        private TextBox logSearchBox;
        private StackPanel logListPanel;
        private ScrollViewer logScrollViewer;
        private TextBlock logCountText;

        private bool allowCloseBypass;
        private int logErrorBadgeCount;
        private TrayIconManager trayIcon;
        private EventHandler themeChangedHandler;
        private System.Threading.EventWaitHandle showMainEvent;
        private System.Threading.ManualResetEvent wakeStopEvent;
        private System.Threading.Thread wakeThread;

        public AppleShoutWindow()
        {
            controller = new ShoutController(Dispatcher);
            AppleThemeMode savedTheme = controller.LoadPreferredTheme();
            AppleDesignTokens.ApplyTheme(savedTheme, false);

            Title = "WAGAME 喊话自定义工具 V" + ToolCompatibility.ToolVersion;
            TryApplyWindowIcon();
            Width = 1120;
            Height = 768;
            MinWidth = 960;
            MinHeight = 680;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = AppleDesignTokens.PrimaryFontFamily;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);

            Resources.MergedDictionaries.Add(AppleDesignTokens.SharedResources);

            AppleWindowChromeHelper.HookMaximizeBoundsFix(this);
            BuildShell();
            BuildAllViews();
            RegisterCommandPaletteItems();
            HookControllerEvents();

            themeChangedHandler = delegate
            {
                if (allowCloseBypass) return;
                ApplyShellTheme();
                AppleWindowChromeHelper.ApplyNativeChrome(this, AppleDesignTokens.CurrentMode);
                RefreshTemplateView();
                RefreshLogsView();
                RefreshAllStateUI();
            };
            AppleDesignTokens.ThemeChanged += themeChangedHandler;

            SourceInitialized += delegate
            {
                AppleWindowChromeHelper.ApplyNativeChrome(this, AppleDesignTokens.CurrentMode);
            };
            Loaded += delegate
            {
                controller.Initialize();
                SwitchPage(AppPage.Phrases, false);
                AppleMotion.PlayViewEntrance(phrasesView);
            };
            Closing += WindowClosingHandler;
            Closed += delegate
            {
                allowCloseBypass = true;
                if (themeChangedHandler != null)
                {
                    AppleDesignTokens.ThemeChanged -= themeChangedHandler;
                    themeChangedHandler = null;
                }
                try { if (wakeStopEvent != null) wakeStopEvent.Set(); } catch { }
                try { if (wakeThread != null && wakeThread.IsAlive) wakeThread.Join(300); } catch { }
                try { if (showMainEvent != null) { showMainEvent.Dispose(); showMainEvent = null; } } catch { }
                try { if (wakeStopEvent != null) { wakeStopEvent.Dispose(); wakeStopEvent = null; } } catch { }
                if (trayIcon != null) { trayIcon.Dispose(); trayIcon = null; }
                controller.Dispose();
            };
            try
            {
                trayIcon = new TrayIconManager(
                    delegate { Dispatcher.BeginInvoke(new Action(RestoreFromTray)); },
                    delegate { Dispatcher.BeginInvoke(new Action(delegate { controller.OpenAuthorHome(); })); },
                    delegate
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            bool d, s; string err;
                            bool ok = DesktopIntegration.EnsureShortcuts(true, out d, out s, out err);
                            string m = ok ? "已创建/更新桌面与开始菜单快捷方式。\n右键任务栏图标可选择「固定到任务栏」。" : ("快捷方式创建失败：" + (err ?? "未知错误"));
                            if (IsVisible)
                            {
                                sheetOverlay.ShowInfo(ok ? "快捷方式已就绪" : "快捷方式创建失败", m, ok ? SemanticTone.Success : SemanticTone.Warning);
                            }
                            else if (trayIcon != null)
                            {
                                trayIcon.ShowBalloon(ok ? "快捷方式已就绪" : "快捷方式创建失败", m.Replace("\n", " "), ok ? System.Windows.Forms.ToolTipIcon.Info : System.Windows.Forms.ToolTipIcon.Warning, 3000);
                            }
                        }));
                    },
                    delegate
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            string blockTitle, blockMessage;
                            if (!controller.CanCloseNow(out blockTitle, out blockMessage))
                            {
                                RestoreFromTray();
                                sheetOverlay.ShowInfo(blockTitle ?? "暂时无法退出", blockMessage ?? string.Empty, SemanticTone.Warning);
                                return;
                            }
                            allowCloseBypass = true;
                            Close();
                        }));
                    });
            }
            catch { }
            try
            {
                showMainEvent = DesktopIntegration.CreateShowMainEvent();
                wakeStopEvent = new System.Threading.ManualResetEvent(false);
                wakeThread = new System.Threading.Thread(delegate()
                {
                    System.Threading.WaitHandle[] handles = new System.Threading.WaitHandle[] { showMainEvent, wakeStopEvent };
                    while (true)
                    {
                        int idx;
                        try { idx = System.Threading.WaitHandle.WaitAny(handles); }
                        catch { return; }
                        if (idx == 0)
                        {
                            try { Dispatcher.BeginInvoke(new Action(RestoreFromTray)); } catch { }
                        }
                        else
                        {
                            return;
                        }
                    }
                })
                {
                    IsBackground = true,
                    Name = "WeGameShoutFallbackWakeListener"
                };
                wakeThread.Start();
            }
            catch { }
            PreviewKeyDown += HandleGlobalShortcuts;
        }

        private void TryApplyWindowIcon()
        {
            try
            {
                using (System.IO.Stream iconStream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("WeGameShoutTool.assets.app.ico"))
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
            }
        }

        private void BuildShell()
        {
            windowRoot = new Border { BorderThickness = new Thickness(1) };
            Grid overlayRoot = new Grid();

            Grid shell = new Grid();
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(AppleDesignTokens.TopNavHeight) });
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(AppleDesignTokens.BottomBarHeight) });

            // ==========================================
            // TOP APPLE.COM GLOBAL NAV BAR (50px)
            // ==========================================
            topNavBar = new Border();
            topNavBar.MouseLeftButtonDown += WindowDragMove;

            Grid navGrid = new Grid();
            navGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Left: brand
            navGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Center: tabs
            navGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Right: status & tools
            navGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Far Right: native Windows caption buttons

            // Brand wordmark
            StackPanel brandPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(20, 0, 18, 0),
                Background = Brushes.Transparent
            };
            UIElement brandVisual = null;
            try
            {
                using (System.IO.Stream iconStream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("WeGameShoutTool.assets.app.ico"))
                {
                    if (iconStream != null)
                    {
                        brandVisual = new Image
                        {
                            Source = System.Windows.Media.Imaging.BitmapFrame.Create(
                                iconStream,
                                System.Windows.Media.Imaging.BitmapCreateOptions.None,
                                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad),
                            Width = 24,
                            Height = 24,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(0, 0, 8, 0)
                        };
                    }
                }
            }
            catch { }
            brandIconGlyph = (Path)AppleIcons.Create(AppleIcons.Bolt, 12.5, Brushes.White, 1.9);
            brandIcon = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(7),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = new LinearGradientBrush(Color.FromRgb(59, 162, 255), Color.FromRgb(0, 75, 168), 60),
                Child = brandIconGlyph
            };
            brandTitle = new TextBlock
            {
                Text = "WAGAME 喊话",
                FontSize = 13.5,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock brandVer = new TextBlock
            {
                Text = "V" + ToolCompatibility.ToolVersion,
                FontSize = 11,
                Margin = new Thickness(6, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            brandVer.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            brandPanel.Children.Add(brandVisual ?? (UIElement)brandIcon);
            brandPanel.Children.Add(brandTitle);
            brandPanel.Children.Add(brandVer);
            navGrid.Children.Add(brandPanel);

            // Centered apple.com horizontal navigation tabs
            StackPanel centerTabs = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            centerTabs.Children.Add(CreateTopNavItem(AppPage.Phrases, "喊话方案"));
            centerTabs.Children.Add(CreateTopNavItem(AppPage.Templates, "模板库"));
            centerTabs.Children.Add(CreateTopNavItem(AppPage.Protection, "同步与保护"));
            centerTabs.Children.Add(CreateTopNavItem(AppPage.Logs, "运行日志"));
            Grid.SetColumn(centerTabs, 1);
            navGrid.Children.Add(centerTabs);

            // Right utility strip
            StackPanel rightStrip = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 0)
            };

            navStatusPill = new AppleStatusPill(true, 11)
            {
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = "点击查看同步与保护状态"
            };
            navStatusPill.MakeClickable(true);
            navStatusPill.Click += delegate { SwitchPage(AppPage.Protection, true); };
            rightStrip.Children.Add(navStatusPill);

            navAdminBtn = new AppleButton("管理员重开", AppleButtonStyle.Danger, AppleIcons.Lock, 26)
            {
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(10, 0, 10, 0),
                Visibility = PrivilegeManager.ShouldShowRelaunchButton(controller.RunningAsAdministrator) ? Visibility.Visible : Visibility.Collapsed,
                ToolTip = "以管理员权限重新启动工具"
            };
            navAdminBtn.SetFontSize(11);
            navAdminBtn.Click += delegate { controller.RestartAsAdministrator(); };
            rightStrip.Children.Add(navAdminBtn);

            cmdBtn = new AppleButton("", AppleButtonStyle.Plain, AppleIcons.Search, 28)
            {
                Width = 28,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 2, 0),
                ToolTip = "快捷命令与搜索 (Ctrl+K)"
            };
            cmdBtn.Click += delegate { commandPalette.Open(); };
            rightStrip.Children.Add(cmdBtn);

            themeToggleBtn = new AppleButton("", AppleButtonStyle.Plain, AppleIcons.Moon, 28)
            {
                Width = 28,
                Padding = new Thickness(0),
                ToolTip = "切换浅色 / 深色外观"
            };
            themeToggleBtn.Click += delegate { ToggleTheme(); };
            rightStrip.Children.Add(themeToggleBtn);

            Grid.SetColumn(rightStrip, 2);
            navGrid.Children.Add(rightStrip);

            // Standard crisp Windows 11 Minimize / Maximize / Close buttons
            AppleWindowCaptionButtons captionButtons = new AppleWindowCaptionButtons(this);
            Grid.SetColumn(captionButtons, 3);
            navGrid.Children.Add(captionButtons);

            topNavDivider = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom };
            Grid navWrap = new Grid();
            navWrap.Children.Add(navGrid);
            navWrap.Children.Add(topNavDivider);
            topNavBar.Child = navWrap;
            shell.Children.Add(topNavBar);

            // ==========================================
            // MAIN VIEWPORT (#F5F5F7 / #000000 canvas)
            // ==========================================
            pageHost = new ContentControl();
            Grid.SetRow(pageHost, 1);
            shell.Children.Add(pageHost);

            // ==========================================
            // BOTTOM CLEAN ACTION BAR (62px)
            // ==========================================
            bottomBar = new Border();
            bottomDivider = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Top };
            Grid bottomInner = new Grid
            {
                MaxWidth = 1080,
                Margin = new Thickness(28, 0, 28, 0)
            };
            bottomInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottomInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel bottomLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            bottomSafetyPill = new AppleStatusPill(true, 11.5)
            {
                Margin = new Thickness(0, 0, 12, 0),
                ToolTip = "实时安全检查（有问题时点击定位到对应行）"
            };
            bottomSafetyPill.MakeClickable(true);
            bottomSafetyPill.Click += delegate { JumpToSafetyIssueRow(); };
            bottomLeft.Children.Add(bottomSafetyPill);

            bottomCacheText = new TextBlock
            {
                Text = "本地草稿：等待输入",
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            };
            bottomCacheText.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            bottomLeft.Children.Add(bottomCacheText);

            footerAuthorLink = new TextBlock
            {
                Text = WorkflowGuide.ProductSignature,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = "打开 B 站主页"
            };
            footerAuthorLink.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            footerAuthorLink.MouseEnter += delegate { footerAuthorLink.Foreground = AppleDesignTokens.AccentBrush; };
            footerAuthorLink.MouseLeave += delegate { footerAuthorLink.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush"); };
            footerAuthorLink.MouseLeftButtonUp += delegate { controller.OpenAuthorHome(); };
            bottomLeft.Children.Add(footerAuthorLink);
            bottomInner.Children.Add(bottomLeft);

            StackPanel bottomRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            bottomUndoBtn = new AppleButton("", AppleButtonStyle.Plain, AppleIcons.Undo, 32)
            {
                Width = 32,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 2, 0),
                ToolTip = "撤销 (Ctrl+Z)"
            };
            bottomUndoBtn.Click += delegate { controller.Undo(); };
            bottomRight.Children.Add(bottomUndoBtn);

            bottomRedoBtn = new AppleButton("", AppleButtonStyle.Plain, AppleIcons.Redo, 32)
            {
                Width = 32,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 12, 0),
                ToolTip = "重做 (Ctrl+Y)"
            };
            bottomRedoBtn.Click += delegate { controller.Redo(); };
            bottomRight.Children.Add(bottomRedoBtn);

            bottomApplyBtn = new AppleButton("安装强力覆盖", AppleButtonStyle.Secondary, AppleIcons.Bolt, 34)
            {
                MinWidth = 128,
                Margin = new Thickness(0, 0, 10, 0),
                ToolTip = "写入覆盖补丁并重开 WeGame"
            };
            bottomApplyBtn.Click += delegate { controller.InstallStrongOverride(); };
            bottomRight.Children.Add(bottomApplyBtn);

            bottomSaveBtn = new AppleButton("保存并同步", AppleButtonStyle.Primary, AppleIcons.Check, 34)
            {
                MinWidth = 128,
                ToolTip = "保存当前 10 条为受保护方案并开启同步 (Ctrl+S)"
            };
            bottomSaveBtn.Click += delegate { controller.SaveAndConfirmPlan(); };
            bottomRight.Children.Add(bottomSaveBtn);

            Grid.SetColumn(bottomRight, 1);
            bottomInner.Children.Add(bottomRight);

            Grid bottomWrap = new Grid();
            bottomWrap.Children.Add(bottomInner);
            bottomWrap.Children.Add(bottomDivider);
            bottomBar.Child = bottomWrap;
            Grid.SetRow(bottomBar, 2);
            shell.Children.Add(bottomBar);

            overlayRoot.Children.Add(shell);
            overlayRoot.Children.Add(toastHost);
            overlayRoot.Children.Add(sheetOverlay);
            overlayRoot.Children.Add(commandPalette);

            windowRoot.Child = overlayRoot;
            Content = windowRoot;

            ApplyShellTheme();
        }

        private TopNavItem CreateTopNavItem(AppPage page, string title)
        {
            TopNavItem item = new TopNavItem(page, title);
            item.Click += delegate { SwitchPage(page, true); };
            navItems.Add(item);
            return item;
        }

        private void ApplyShellTheme()
        {
            windowRoot.Background = AppleDesignTokens.CanvasBrush;
            windowRoot.BorderBrush = AppleDesignTokens.ControlBorderBrush;
            topNavBar.Background = AppleDesignTokens.ToolbarBrush;
            topNavDivider.Background = AppleDesignTokens.HairlineBrush;
            bottomBar.Background = AppleDesignTokens.BottomBarBrush;
            bottomDivider.Background = AppleDesignTokens.HairlineBrush;

            bool dark = AppleDesignTokens.CurrentMode == AppleThemeMode.Dark;
            brandIcon.Background = dark ? Brushes.White : new SolidColorBrush(Color.FromRgb(29, 29, 31));
            brandIconGlyph.Stroke = dark ? new SolidColorBrush(Color.FromRgb(29, 29, 31)) : Brushes.White;
            brandTitle.Foreground = AppleDesignTokens.TextPrimaryBrush;

            themeToggleBtn.SetIcon(dark ? AppleIcons.Sun : AppleIcons.Moon);
            themeToggleBtn.ToolTip = dark ? "切换为浅色外观" : "切换为深色外观";
            foreach (TopNavItem nav in navItems) nav.RefreshTheme();
        }

        private void ToggleTheme()
        {
            AppleThemeMode next = AppleDesignTokens.CurrentMode == AppleThemeMode.Dark
                ? AppleThemeMode.Light
                : AppleThemeMode.Dark;
            AppleDesignTokens.ApplyTheme(next, true);
            controller.SavePreferredTheme(next);
            toastHost.Show(next == AppleThemeMode.Dark ? "已切换为深色外观" : "已切换为浅色外观", SemanticTone.Accent, 1600);
        }

        private void WindowDragMove(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                return;
            }
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        // ============================================================
        // BUILD FOUR APPLE.COM STYLE VIEWS
        // ============================================================

        private void BuildAllViews()
        {
            phrasesView = BuildPhrasesView();
            templatesView = BuildTemplatesView();
            protectionView = BuildProtectionView();
            logsView = BuildLogsView();
        }

        private FrameworkElement BuildPhrasesView()
        {
            Grid root = new Grid { MaxWidth = 1080, Margin = new Thickness(28, 18, 28, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Hero header
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Subtle guidance strip
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 10-row pure white card

            // 1. Apple.com Hero Header + Action Pills
            Grid heroRow = new Grid { Margin = new Thickness(2, 0, 2, 12) };
            heroRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel heroTitles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock heading = new TextBlock
            {
                Text = "喊话方案",
                FontSize = 23,
                FontWeight = FontWeights.Bold
            };
            heading.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            TextBlock subheading = new TextBlock
            {
                Text = "拖动左侧握把调整顺序，轻点滑块切换队伍与所有人频道，上限 50 字符。",
                FontSize = 12.5,
                Margin = new Thickness(0, 3, 0, 0)
            };
            subheading.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            heroTitles.Children.Add(heading);
            heroTitles.Children.Add(subheading);
            heroRow.Children.Add(heroTitles);

            StackPanel toolPills = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            AppleButton teamAllBtn = new AppleButton("全部队伍", AppleButtonStyle.Secondary, null, 28) { Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(12, 0, 12, 0) };
            teamAllBtn.SetFontSize(12);
            teamAllBtn.Click += delegate { controller.ApplyAudienceToAll(false); };
            toolPills.Children.Add(teamAllBtn);

            AppleButton allBtn = new AppleButton("全部所有人", AppleButtonStyle.Secondary, null, 28) { Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(12, 0, 12, 0) };
            allBtn.SetFontSize(12);
            allBtn.Click += delegate { controller.ApplyAudienceToAll(true); };
            toolPills.Children.Add(allBtn);

            AppleButton randomPackBtn = new AppleButton("随机整套", AppleButtonStyle.Secondary, AppleIcons.Dice, 28) { Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(12, 0, 12, 0) };
            randomPackBtn.SetFontSize(12);
            randomPackBtn.Click += delegate { controller.FillRandomPack(); };
            toolPills.Children.Add(randomPackBtn);

            AppleButton mixedBtn = new AppleButton("混合随机", AppleButtonStyle.Tinted, AppleIcons.Shuffle, 28) { Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(12, 0, 12, 0) };
            mixedBtn.SetFontSize(12);
            mixedBtn.Click += delegate { controller.FillMixedRandom(); };
            toolPills.Children.Add(mixedBtn);

            AppleButton importShareBtn = new AppleButton("导入", AppleButtonStyle.Plain, AppleIcons.Import, 28) { Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(0, 0, 2, 0), ToolTip = "导入分享方案" };
            importShareBtn.SetFontSize(12);
            importShareBtn.Click += delegate { OpenImportShareDialog(); };
            toolPills.Children.Add(importShareBtn);

            AppleButton exportShareBtn = new AppleButton("导出", AppleButtonStyle.Plain, AppleIcons.Export, 28) { Padding = new Thickness(9, 0, 9, 0), ToolTip = "导出当前 10 条方案" };
            exportShareBtn.SetFontSize(12);
            exportShareBtn.Click += delegate { OpenExportShareDialog(); };
            toolPills.Children.Add(exportShareBtn);

            Grid.SetColumn(toolPills, 1);
            heroRow.Children.Add(toolPills);
            root.Children.Add(heroRow);

            // 2. Subtle guidance banner (no harsh border)
            workflowBanner = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid bannerGrid = new Grid();
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            workflowDot = new AppleStatusDot(7) { Margin = new Thickness(0, 0, 9, 0) };
            bannerGrid.Children.Add(workflowDot);
            workflowText = new TextBlock
            {
                Text = "正在检测 WeGame 状态…",
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(workflowText, 1);
            bannerGrid.Children.Add(workflowText);

            revertDraftBtn = new AppleButton("还原已确认方案", AppleButtonStyle.Plain, AppleIcons.Undo, 24)
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(10, 0, 10, 0)
            };
            revertDraftBtn.SetFontSize(11.5);
            revertDraftBtn.Click += delegate { controller.RevertDraftToConfirmed(); };
            Grid.SetColumn(revertDraftBtn, 2);
            bannerGrid.Children.Add(revertDraftBtn);
            workflowBanner.Child = bannerGrid;
            Grid.SetRow(workflowBanner, 1);
            root.Children.Add(workflowBanner);

            // 3. Signature 18px white Bento card with 10 clean rows
            AppleCard listCard = new AppleCard(true, AppleDesignTokens.RadiusCard)
            {
                Padding = new Thickness(6, 4, 6, 4),
                VerticalAlignment = VerticalAlignment.Top
            };
            StackPanel rowsStack = new StackPanel();
            for (int i = 0; i < ShoutController.PhraseCount; i++)
            {
                int idx = i;
                PhraseRowControl row = new PhraseRowControl(idx, idx == ShoutController.PhraseCount - 1);
                row.TextChanged += delegate
                {
                    if (suppressRowEvents) return;
                    controller.SetPhraseTextFromUser(idx, row.Text);
                };
                row.TextCommitted += delegate
                {
                    if (suppressRowEvents) return;
                    controller.CommitPhraseUndoCheckpoint();
                };
                row.AudienceChanged += delegate(bool isAll)
                {
                    if (suppressRowEvents) return;
                    controller.ToggleRowAudience(idx, isAll);
                };
                row.RandomRequested += delegate
                {
                    controller.RandomizeRow(idx);
                    AppleMotion.PlayPulse(row);
                };
                row.CopyRequested += delegate
                {
                    if (!string.IsNullOrEmpty(row.Text))
                    {
                        Clipboard.SetText(row.Text);
                        toastHost.Show("已复制第 " + (idx + 1) + " 条喊话", SemanticTone.Success, 1500);
                    }
                };
                row.ClearRequested += delegate { controller.ClearRow(idx); };
                row.DragStarted += delegate(int src) { dragSourceIndex = src; };
                row.DroppedOn += delegate(int target)
                {
                    if (dragSourceIndex >= 0 && dragSourceIndex != target)
                    {
                        controller.ReorderPhrases(dragSourceIndex, target);
                    }
                    dragSourceIndex = -1;
                };
                phraseRowControls[idx] = row;
                rowsStack.Children.Add(row);
            }
            listCard.Child = rowsStack;

            ScrollViewer sv = AppleScrollStyle.Wrap(listCard, ScrollBarVisibility.Auto);
            Grid.SetRow(sv, 2);
            root.Children.Add(sv);
            return root;
        }

        private FrameworkElement BuildTemplatesView()
        {
            Grid root = new Grid { MaxWidth = 1080, Margin = new Thickness(28, 18, 28, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Hero
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Controls
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Hero header
            StackPanel hero = new StackPanel { Margin = new Thickness(2, 0, 2, 12) };
            TextBlock h = new TextBlock { Text = "模板库", FontSize = 23, FontWeight = FontWeights.Bold };
            h.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            TextBlock sub = new TextBlock { Text = "探索内置与自定义阵容，支持关键词实时搜索与单条精准填入。", FontSize = 12.5, Margin = new Thickness(0, 3, 0, 0) };
            sub.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            hero.Children.Add(h);
            hero.Children.Add(sub);
            root.Children.Add(hero);

            // Top bar
            Grid topBar = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            tplSourceSegment = new AppleSegmentedControl(new string[] { "内置模板", "我的模板" }, 32, 12.5)
            {
                Width = 184,
                Margin = new Thickness(0, 0, 12, 0)
            };
            tplSourceSegment.SelectedIndexChanged += delegate
            {
                string want = tplSourceSegment.SelectedIndex == 1 ? "custom" : "builtin";
                if (want == "custom" && !controller.HasCustomTemplateFile)
                {
                    tplSourceSegment.SetSelectedIndexSilently(0);
                    toastHost.Show("尚未导入「我的模板」，请点击右侧导入", SemanticTone.Warning, 2400);
                    return;
                }
                controller.SwitchTemplateSource(want);
            };
            topBar.Children.Add(tplSourceSegment);

            Border searchWell = new Border
            {
                Height = 32,
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0, 0, 12, 0)
            };
            searchWell.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            searchWell.SetResourceReference(Border.BorderBrushProperty, "ControlBorderBrush");
            Grid searchInner = new Grid();
            searchInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchInner.Children.Add(AppleIcons.Create(AppleIcons.Search, 13.5, AppleDesignTokens.TextTertiaryBrush, 1.6));
            tplSearchBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontSize = 12.5,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            tplSearchBox.SetResourceReference(TextBox.ForegroundProperty, "TextPrimaryBrush");
            tplSearchBox.SetResourceReference(TextBox.CaretBrushProperty, "AccentBrush");
            tplSearchBox.TextChanged += delegate { RefreshTemplateSearchOrBrowse(); };
            Grid.SetColumn(tplSearchBox, 1);
            searchInner.Children.Add(tplSearchBox);
            searchWell.Child = searchInner;
            Grid.SetColumn(searchWell, 1);
            topBar.Children.Add(searchWell);

            StackPanel rightActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            TextBlock slotTip = new TextBlock { Text = "目标槽位", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            slotTip.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            rightActions.Children.Add(slotTip);

            tplTargetSlotSelect = new AppleSelect(32) { Width = 96, Margin = new Thickness(0, 0, 8, 0) };
            string[] slotNames = new string[ShoutController.PhraseCount];
            for (int i = 0; i < slotNames.Length; i++) slotNames[i] = "第 " + (i + 1) + " 条";
            tplTargetSlotSelect.SetItems(slotNames, 0);
            tplTargetSlotSelect.SelectedIndexChanged += delegate { selectedPreviewSlot = Math.Max(0, tplTargetSlotSelect.SelectedIndex); };
            rightActions.Children.Add(tplTargetSlotSelect);

            AppleButton importBtn = new AppleButton("导入模板库", AppleButtonStyle.Secondary, AppleIcons.Import, 32);
            importBtn.SetFontSize(12);
            importBtn.Click += delegate { OpenImportTemplateDialog(); };
            rightActions.Children.Add(importBtn);
            Grid.SetColumn(rightActions, 2);
            topBar.Children.Add(rightActions);
            Grid.SetRow(topBar, 1);
            root.Children.Add(topBar);

            Grid bodyHost = new Grid();
            Grid.SetRow(bodyHost, 2);

            tplBrowseGrid = new Grid();
            tplBrowseGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            tplBrowseGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tplBrowseGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(296) });

            AppleCard themeCard = new AppleCard(true, AppleDesignTokens.RadiusCard) { Margin = new Thickness(0, 0, 14, 0), Padding = new Thickness(8) };
            tplThemeList = new StackPanel();
            themeCard.Child = AppleScrollStyle.Wrap(tplThemeList, ScrollBarVisibility.Auto);
            tplBrowseGrid.Children.Add(themeCard);

            AppleCard packCard = new AppleCard(true, AppleDesignTokens.RadiusCard) { Margin = new Thickness(0, 0, 14, 0), Padding = new Thickness(16) };
            Grid packContainer = new Grid();
            packContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            packContainer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            StackPanel packTop = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            AppleButton rndPack = new AppleButton("随机整套", AppleButtonStyle.Secondary, AppleIcons.Dice, 30) { Margin = new Thickness(0, 0, 8, 0) };
            rndPack.Click += delegate { controller.FillRandomPack(); SwitchPage(AppPage.Phrases, true); };
            AppleButton mixPack = new AppleButton("混合随机 10 条", AppleButtonStyle.Tinted, AppleIcons.Shuffle, 30);
            mixPack.Click += delegate { controller.FillMixedRandom(); SwitchPage(AppPage.Phrases, true); };
            packTop.Children.Add(rndPack);
            packTop.Children.Add(mixPack);
            packContainer.Children.Add(packTop);

            tplPackGrid = new WrapPanel { Orientation = Orientation.Horizontal };
            ScrollViewer packScroll = AppleScrollStyle.Wrap(tplPackGrid, ScrollBarVisibility.Auto);
            Grid.SetRow(packScroll, 1);
            packContainer.Children.Add(packScroll);
            packCard.Child = packContainer;
            Grid.SetColumn(packCard, 1);
            tplBrowseGrid.Children.Add(packCard);

            AppleCard previewCard = new AppleCard(true, AppleDesignTokens.RadiusCard) { Padding = new Thickness(18) };
            Grid previewGrid = new Grid();
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            previewGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            tplPreviewHeader = new TextBlock { FontSize = 15, FontWeight = FontWeights.Medium, Margin = new Thickness(0, 0, 0, 12) };
            tplPreviewHeader.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            previewGrid.Children.Add(tplPreviewHeader);

            tplPreviewList = new StackPanel();
            ScrollViewer previewScroll = AppleScrollStyle.Wrap(tplPreviewList, ScrollBarVisibility.Auto);
            Grid.SetRow(previewScroll, 1);
            previewGrid.Children.Add(previewScroll);

            AppleButton fillPackBtn = new AppleButton("填入这套到喊话方案", AppleButtonStyle.Primary, AppleIcons.Check, 36)
            {
                Margin = new Thickness(0, 14, 0, 0)
            };
            fillPackBtn.Click += delegate
            {
                controller.FillSelectedPack(controller.SelectedThemeIndex, controller.SelectedPackIndex);
                SwitchPage(AppPage.Phrases, true);
            };
            Grid.SetRow(fillPackBtn, 2);
            previewGrid.Children.Add(fillPackBtn);
            previewCard.Child = previewGrid;
            Grid.SetColumn(previewCard, 2);
            tplBrowseGrid.Children.Add(previewCard);
            bodyHost.Children.Add(tplBrowseGrid);

            tplSearchResultCard = new AppleCard(true, AppleDesignTokens.RadiusCard) { Padding = new Thickness(14), Visibility = Visibility.Collapsed };
            tplSearchResults = new StackPanel();
            tplSearchResultCard.Child = AppleScrollStyle.Wrap(tplSearchResults, ScrollBarVisibility.Auto);
            bodyHost.Children.Add(tplSearchResultCard);

            root.Children.Add(bodyHost);
            return root;
        }

        private FrameworkElement BuildProtectionView()
        {
            StackPanel stack = new StackPanel { MaxWidth = 1080, Margin = new Thickness(28, 18, 28, 16) };

            // Hero
            StackPanel heroHeader = new StackPanel { Margin = new Thickness(2, 0, 2, 12) };
            TextBlock h = new TextBlock { Text = "同步与保护", FontSize = 23, FontWeight = FontWeights.Bold };
            h.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            TextBlock sub = new TextBlock { Text = "实时监测 WeGame 辅助设置页连接、受保护方案核对与补丁完整性。", FontSize = 12.5, Margin = new Thickness(0, 3, 0, 0) };
            sub.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            heroHeader.Children.Add(h);
            heroHeader.Children.Add(sub);
            stack.Children.Add(heroHeader);

            // Bento Hero Status Card
            heroCard = new Border
            {
                CornerRadius = new CornerRadius(AppleDesignTokens.RadiusCard),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(22, 18, 22, 16),
                Margin = new Thickness(0, 0, 0, 12),
                Effect = AppleDesignTokens.CreateCardShadow()
            };
            StackPanel heroStack = new StackPanel();
            Grid heroTop = new Grid();
            heroTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel heroLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            heroDot = new AppleStatusDot(10) { Margin = new Thickness(0, 0, 12, 0) };
            heroLeft.Children.Add(heroDot);
            StackPanel heroTexts = new StackPanel();
            heroTitle = new TextBlock { FontSize = 18, FontWeight = FontWeights.Medium };
            heroTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            heroSubtitle = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 2, 0, 0) };
            heroSubtitle.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            heroTexts.Children.Add(heroTitle);
            heroTexts.Children.Add(heroSubtitle);
            heroLeft.Children.Add(heroTexts);
            heroTop.Children.Add(heroLeft);

            heroProgressPct = new TextBlock { Text = "0%", FontSize = 28, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            heroProgressPct.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            Grid.SetColumn(heroProgressPct, 1);
            heroTop.Children.Add(heroProgressPct);
            heroStack.Children.Add(heroTop);

            heroProgressBar = new AppleProgressBar(6) { Margin = new Thickness(0, 12, 0, 5) };
            heroStack.Children.Add(heroProgressBar);
            heroProgressLabel = new TextBlock { Text = "等待操作", FontSize = 11.5, Margin = new Thickness(0, 0, 0, 12) };
            heroProgressLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            heroStack.Children.Add(heroProgressLabel);

            StackPanel heroActions = new StackPanel { Orientation = Orientation.Horizontal };
            heroApplyBtn = new AppleButton("安装 / 重装强力覆盖", AppleButtonStyle.Primary, AppleIcons.Bolt, 32) { Margin = new Thickness(0, 0, 8, 0) };
            heroApplyBtn.Click += delegate { controller.InstallStrongOverride(); };
            heroActions.Children.Add(heroApplyBtn);
            heroRepairBtn = new AppleButton("一键检测与修复", AppleButtonStyle.Secondary, AppleIcons.Refresh, 32) { Margin = new Thickness(0, 0, 8, 0) };
            heroRepairBtn.Click += delegate { controller.RunRepairInspection(); };
            heroActions.Children.Add(heroRepairBtn);
            heroPauseBtn = new AppleButton("暂停自动恢复", AppleButtonStyle.Secondary, AppleIcons.Pause, 32);
            heroPauseBtn.Click += delegate { controller.TogglePauseProtection(); };
            heroActions.Children.Add(heroPauseBtn);
            heroStack.Children.Add(heroActions);
            heroCard.Child = heroStack;
            stack.Children.Add(heroCard);

            // 4-up Bento metrics row (compact horizontal layout so entire page fits without scrolling!)
            Grid metricsGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            metricServer = new MetricCardControl("强力覆盖");
            metricConnection = new MetricCardControl("页面连接");
            metricPlan = new MetricCardControl("受保护方案");
            metricVerify = new MetricCardControl("最近核对");

            Grid.SetColumn(metricServer, 0);
            Grid.SetColumn(metricConnection, 2);
            Grid.SetColumn(metricPlan, 4);
            Grid.SetColumn(metricVerify, 6);
            metricsGrid.Children.Add(metricServer);
            metricsGrid.Children.Add(metricConnection);
            metricsGrid.Children.Add(metricPlan);
            metricsGrid.Children.Add(metricVerify);
            stack.Children.Add(metricsGrid);

            // Environment Bento Card
            AppleCard envCard = new AppleCard(true, AppleDesignTokens.RadiusCard);
            StackPanel envRows = new StackPanel();
            envRows.Children.Add(CreateSettingRow("WeGame 运行状态", out envWeGameState, false));
            envRows.Children.Add(CreateSettingRow("客户端版本", out envWeGameVer, false));
            envRows.Children.Add(CreateSettingRow("助手版本", out envAssistantVer, false));
            envRows.Children.Add(CreateSettingRow("兼容性校验", out envCompat, false));
            envRows.Children.Add(CreateSettingRow("纯净模式状态", out envPureMode, false));
            envRows.Children.Add(CreateSettingRow("一键喊话总开关", out envAnnounce, false));
            envRows.Children.Add(CreateSettingRowWithAction("安装路径", out envPath, "复制路径", delegate
            {
                string p = controller.WeGameStatus == null ? string.Empty : controller.WeGameStatus.ExecutablePath;
                if (!string.IsNullOrEmpty(p))
                {
                    Clipboard.SetText(p);
                    toastHost.Show("已复制 WeGame 安装路径", SemanticTone.Success, 1600);
                }
            }, true));
            envCard.Child = envRows;
            stack.Children.Add(envCard);

            return AppleScrollStyle.Wrap(stack, ScrollBarVisibility.Auto);
        }

        private FrameworkElement BuildLogsView()
        {
            Grid root = new Grid { MaxWidth = 1080, Margin = new Thickness(28, 18, 28, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            StackPanel hero = new StackPanel { Margin = new Thickness(2, 0, 2, 12) };
            TextBlock h = new TextBlock { Text = "运行日志", FontSize = 23, FontWeight = FontWeights.Bold };
            h.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            TextBlock sub = new TextBlock { Text = "按级别筛选诊断时间轴，一键复制或导出完整诊断报告。", FontSize = 12.5, Margin = new Thickness(0, 3, 0, 0) };
            sub.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            hero.Children.Add(h);
            hero.Children.Add(sub);
            root.Children.Add(hero);

            Grid topBar = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            logFilterSegment = new AppleSegmentedControl(new string[] { "全部", "拉取回执", "读取调用", "警告拦截", "未生效" }, 30, 11.5)
            {
                Width = 310,
                Margin = new Thickness(0, 0, 12, 0)
            };
            logFilterSegment.SelectedIndexChanged += delegate { RefreshLogsView(); };
            topBar.Children.Add(logFilterSegment);

            Border searchWell = new Border
            {
                Height = 30,
                CornerRadius = new CornerRadius(15),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 0, 11, 0),
                Margin = new Thickness(0, 0, 12, 0)
            };
            searchWell.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            searchWell.SetResourceReference(Border.BorderBrushProperty, "ControlBorderBrush");
            Grid sInner = new Grid();
            sInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sInner.Children.Add(AppleIcons.Create(AppleIcons.Search, 13, AppleDesignTokens.TextTertiaryBrush, 1.6));
            logSearchBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontSize = 12,
                Margin = new Thickness(7, 0, 0, 0),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            logSearchBox.SetResourceReference(TextBox.ForegroundProperty, "TextPrimaryBrush");
            logSearchBox.SetResourceReference(TextBox.CaretBrushProperty, "AccentBrush");
            logSearchBox.TextChanged += delegate { RefreshLogsView(); };
            Grid.SetColumn(logSearchBox, 1);
            sInner.Children.Add(logSearchBox);
            searchWell.Child = sInner;
            Grid.SetColumn(searchWell, 1);
            topBar.Children.Add(searchWell);

            StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            AppleButton copyBtn = new AppleButton("复制", AppleButtonStyle.Plain, AppleIcons.Copy, 30) { Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 2, 0) };
            copyBtn.SetFontSize(12);
            copyBtn.Click += delegate
            {
                string all = controller.BuildAllLogsText();
                if (!string.IsNullOrEmpty(all))
                {
                    Clipboard.SetText(all);
                    toastHost.Show("已复制全部日志", SemanticTone.Success, 1600);
                }
            };
            actions.Children.Add(copyBtn);

            AppleButton clearBtn = new AppleButton("清屏", AppleButtonStyle.Plain, AppleIcons.Trash, 30) { Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 6, 0) };
            clearBtn.SetFontSize(12);
            clearBtn.Click += delegate { controller.ClearLogView(); RefreshLogsView(); };
            actions.Children.Add(clearBtn);

            AppleButton diagBtn = new AppleButton("导出诊断", AppleButtonStyle.Secondary, AppleIcons.Export, 30) { Margin = new Thickness(0, 0, 6, 0) };
            diagBtn.SetFontSize(12);
            diagBtn.Click += delegate { controller.ExportDiagnosisReport(); };
            actions.Children.Add(diagBtn);

            AppleButton folderBtn = new AppleButton("打开目录", AppleButtonStyle.Secondary, AppleIcons.Folder, 30);
            folderBtn.SetFontSize(12);
            folderBtn.Click += delegate { controller.OpenLogFolder(); };
            actions.Children.Add(folderBtn);

            Grid.SetColumn(actions, 2);
            topBar.Children.Add(actions);
            Grid.SetRow(topBar, 1);
            root.Children.Add(topBar);

            AppleCard consoleCard = new AppleCard(true, AppleDesignTokens.RadiusCard) { Padding = new Thickness(0) };
            Grid consoleGrid = new Grid();
            consoleGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            consoleGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            logListPanel = new StackPanel { Margin = new Thickness(18, 12, 18, 12) };
            logScrollViewer = AppleScrollStyle.Wrap(logListPanel, ScrollBarVisibility.Auto);
            consoleGrid.Children.Add(logScrollViewer);

            Border consoleFooter = new Border
            {
                Padding = new Thickness(18, 9, 18, 9),
                BorderThickness = new Thickness(0, 1, 0, 0)
            };
            consoleFooter.SetResourceReference(Border.BorderBrushProperty, "HairlineBrush");
            logCountText = new TextBlock { FontSize = 11.5 };
            logCountText.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            consoleFooter.Child = logCountText;
            Grid.SetRow(consoleFooter, 1);
            consoleGrid.Children.Add(consoleFooter);

            consoleCard.Child = consoleGrid;
            Grid.SetRow(consoleCard, 2);
            root.Children.Add(consoleCard);
            return root;
        }

        private static UIElement CreateSettingRow(string labelText, out TextBlock valueBlock, bool isLast)
        {
            Border row = new Border
            {
                Padding = new Thickness(20, 11, 20, 11),
                BorderThickness = isLast ? new Thickness(0) : new Thickness(0, 0, 0, 1)
            };
            row.SetResourceReference(Border.BorderBrushProperty, "HairlineBrush");
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock key = new TextBlock { Text = labelText, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            key.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            valueBlock = new TextBlock
            {
                Text = "检测中",
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            valueBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            Grid.SetColumn(valueBlock, 1);
            g.Children.Add(key);
            g.Children.Add(valueBlock);
            row.Child = g;
            return row;
        }

        private static UIElement CreateSettingRowWithAction(string labelText, out TextBlock valueBlock, string btnText, Action onAction, bool isLast)
        {
            Border row = new Border
            {
                Padding = new Thickness(20, 9, 16, 9),
                BorderThickness = isLast ? new Thickness(0) : new Thickness(0, 0, 0, 1)
            };
            row.SetResourceReference(Border.BorderBrushProperty, "HairlineBrush");
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock key = new TextBlock { Text = labelText, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            key.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            valueBlock = new TextBlock
            {
                Text = "检测中",
                FontSize = 12,
                FontFamily = AppleDesignTokens.MonoFontFamily,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(8, 0, 12, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            valueBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            AppleButton actBtn = new AppleButton(btnText, AppleButtonStyle.Secondary, null, 26) { Padding = new Thickness(11, 0, 11, 0) };
            actBtn.SetFontSize(11.5);
            actBtn.Click += delegate { if (onAction != null) onAction(); };
            Grid.SetColumn(valueBlock, 1);
            Grid.SetColumn(actBtn, 2);
            g.Children.Add(key);
            g.Children.Add(valueBlock);
            g.Children.Add(actBtn);
            row.Child = g;
            return row;
        }

        // ============================================================
        // NAVIGATION & STATE BINDING
        // ============================================================

        private void SwitchPage(AppPage page, bool animate)
        {
            currentPage = page;
            foreach (TopNavItem item in navItems) item.SetSelected(item.Page == page);

            FrameworkElement target;
            switch (page)
            {
                case AppPage.Templates: target = templatesView; RefreshTemplateView(); break;
                case AppPage.Protection: target = protectionView; break;
                case AppPage.Logs: target = logsView; logErrorBadgeCount = 0; UpdateNavBadges(); RefreshLogsView(); break;
                default: target = phrasesView; break;
            }
            pageHost.Content = target;
            if (animate) AppleMotion.PlayViewEntrance(target);
        }

        private void HookControllerEvents()
        {
            controller.PhrasesChanged += delegate { SyncPhrasesToRows(); RefreshAllStateUI(); };
            controller.StateUpdated += delegate { RefreshAllStateUI(); };
            controller.TemplateLibraryChanged += delegate { RefreshTemplateView(); };
            controller.LogAppended += delegate(LogEntry entry)
            {
                if (entry.Tone == SemanticTone.Danger && currentPage != AppPage.Logs)
                {
                    logErrorBadgeCount++;
                    UpdateNavBadges();
                }
                if (currentPage == AppPage.Logs && DoesLogMatchFilter(entry))
                {
                    logListPanel.Children.Add(BuildLogRow(entry));
                    logCountText.Text = "共 " + logListPanel.Children.Count + " 条匹配记录 · 磁盘文件：" + controller.LogFilePath;
                    logScrollViewer.ScrollToBottom();
                }
            };
            controller.ProgressUpdated += delegate(int val, string text, SemanticTone tone)
            {
                heroProgressBar.Value = val;
                heroProgressPct.Text = val + "%";
                heroProgressLabel.Text = text;
                heroProgressLabel.Foreground = tone == SemanticTone.Danger ? AppleDesignTokens.DangerBrush
                    : (tone == SemanticTone.Success ? AppleDesignTokens.SuccessBrush : AppleDesignTokens.TextTertiaryBrush);
            };
            controller.ToastRequested += delegate(string msg, SemanticTone tone, double ms) { toastHost.Show(msg, tone, ms); };
            controller.InfoSheetRequested += delegate(string title, string msg, SemanticTone tone) { sheetOverlay.ShowInfo(title, msg, tone); };
            controller.ConfirmSheetRequested += delegate(string title, string msg, SemanticTone tone, string okText, string cancelText, Action<bool> cb)
            {
                sheetOverlay.ShowConfirm(title, msg, tone, okText, cancelText, cb);
            };
            controller.RequestClose += delegate { allowCloseBypass = true; Close(); };
        }

        private void SyncPhrasesToRows()
        {
            suppressRowEvents = true;
            for (int i = 0; i < ShoutController.PhraseCount; i++)
            {
                string raw = controller.CurrentPhrases[i] ?? string.Empty;
                phraseRowControls[i].SetValue(raw, Patcher.IsAllAudienceForTesting(raw));
                phraseRowControls[i].SetIssue(controller.GetRowIssue(i));
            }
            suppressRowEvents = false;
        }

        private void RefreshAllStateUI()
        {
            navAdminBtn.Visibility = PrivilegeManager.ShouldShowRelaunchButton(controller.RunningAsAdministrator)
                ? Visibility.Visible : Visibility.Collapsed;

            navStatusPill.SetState(controller.Telemetry.ServerText, controller.Telemetry.ServerTone,
                controller.Telemetry.ServerTone == SemanticTone.Success || controller.PatchBusy);

            WorkflowPresentation wf = controller.Workflow;
            if (wf != null)
            {
                workflowBanner.Background = AppleDesignTokens.GetToneSoftBackground(wf.Tone);
                workflowBanner.BorderBrush = AppleDesignTokens.GetToneBorder(wf.Tone);
                workflowDot.SetTone(wf.Tone, wf.Tone == SemanticTone.Accent || wf.ReadyToApply);
                workflowText.Text = wf.Message;
                workflowText.Foreground = AppleDesignTokens.GetToneForeground(wf.Tone);

                bottomApplyBtn.IsButtonEnabled = !controller.PatchBusy && controller.RunningAsAdministrator;
                bottomApplyBtn.StyleVariant = wf.ReadyToApply ? AppleButtonStyle.Success : AppleButtonStyle.Secondary;
                bottomApplyBtn.ToolTip = wf.ApplyTooltip;
                heroApplyBtn.IsButtonEnabled = !controller.PatchBusy && controller.RunningAsAdministrator;
                heroRepairBtn.IsButtonEnabled = !controller.PatchBusy;
                heroPauseBtn.IsButtonEnabled = !controller.PatchBusy && controller.ServerRunning;
            }

            int diff = controller.PendingChangeCount;
            bottomSaveBtn.IsButtonEnabled = !controller.PatchBusy;
            bottomSaveBtn.SetBadge(diff > 0 ? diff.ToString() : null, AppleDesignTokens.WarningDotBrush);
            revertDraftBtn.Visibility = (controller.HasConfirmedContent && diff > 0) ? Visibility.Visible : Visibility.Collapsed;

            bottomUndoBtn.IsButtonEnabled = controller.CanUndo;
            bottomRedoBtn.IsButtonEnabled = controller.CanRedo;

            StatusBadgePresentation safety = controller.SafetyBadge;
            bottomSafetyPill.SetState(safety.Text, safety.Tone);
            bottomCacheText.Text = controller.CacheStatusText;
            bottomCacheText.Foreground = controller.CacheStatusTone == SemanticTone.Danger ? AppleDesignTokens.DangerBrush
                : (controller.CacheStatusTone == SemanticTone.Warning ? AppleDesignTokens.WarningBrush : AppleDesignTokens.TextTertiaryBrush);

            for (int i = 0; i < ShoutController.PhraseCount; i++)
            {
                phraseRowControls[i].SetIssue(controller.GetRowIssue(i));
            }

            heroCard.Background = AppleDesignTokens.SurfaceBrush;
            heroCard.BorderBrush = AppleDesignTokens.BorderBrush;
            heroCard.Effect = AppleDesignTokens.CreateCardShadow();
            heroDot.SetTone(controller.Telemetry.ServerTone, controller.Telemetry.ServerTone == SemanticTone.Success || controller.PatchBusy);
            heroTitle.Text = controller.Telemetry.ServerText;
            heroSubtitle.Text = wf == null ? string.Empty : wf.Message;
            heroPauseBtn.Text = controller.ProtectionPaused ? "恢复自动恢复" : "暂停自动恢复";
            heroPauseBtn.SetIcon(controller.ProtectionPaused ? AppleIcons.Play : AppleIcons.Pause);
            heroPauseBtn.StyleVariant = controller.ProtectionPaused ? AppleButtonStyle.Warning : AppleButtonStyle.Secondary;

            metricServer.Update(controller.Telemetry.ServerText, controller.Telemetry.ServerTone);
            metricConnection.Update(controller.Telemetry.ConnectionText, controller.Telemetry.ConnectionTone);
            metricPlan.Update(controller.Telemetry.PlanText, controller.Telemetry.PlanTone, controller.Telemetry.PlanTooltip);
            metricVerify.Update(controller.Telemetry.VerifyText, controller.Telemetry.VerifyTone);

            WeGameStatus ws = controller.WeGameStatus ?? new WeGameStatus();
            envWeGameState.Text = ws.IsRunning ? "运行中" : "未运行";
            envWeGameState.Foreground = ws.IsRunning ? AppleDesignTokens.SuccessBrush : AppleDesignTokens.WarningBrush;
            envWeGameVer.Text = string.IsNullOrWhiteSpace(ws.Version) ? "未知" : ws.Version;
            envAssistantVer.Text = string.IsNullOrWhiteSpace(ws.AssistantVersion) ? "未知" : ws.AssistantVersion;
            envCompat.Text = controller.CompatibilityBadge.Text;
            envCompat.Foreground = AppleDesignTokens.GetToneForeground(controller.CompatibilityBadge.Tone);
            envPath.Text = string.IsNullOrWhiteSpace(ws.ExecutablePath) ? "未检测到安装路径" : ws.ExecutablePath;
            envPureMode.Text = controller.Telemetry.PureMode == 1 ? "已开启（请在 WeGame 关闭）" : (controller.Telemetry.PureMode == 0 ? "已关闭（正常）" : "等待页面上报");
            envPureMode.Foreground = controller.Telemetry.PureMode == 1 ? AppleDesignTokens.DangerBrush
                : (controller.Telemetry.PureMode == 0 ? AppleDesignTokens.SuccessBrush : AppleDesignTokens.TextTertiaryBrush);
            envAnnounce.Text = controller.Telemetry.AnnounceEnabled == 1 ? "已开启（正常）" : (controller.Telemetry.AnnounceEnabled == 0 ? "已关闭（请在 WeGame 开启）" : "等待页面上报");
            envAnnounce.Foreground = controller.Telemetry.AnnounceEnabled == 0 ? AppleDesignTokens.DangerBrush
                : (controller.Telemetry.AnnounceEnabled == 1 ? AppleDesignTokens.SuccessBrush : AppleDesignTokens.TextTertiaryBrush);

            UpdateNavBadges();
        }

        private void UpdateNavBadges()
        {
            foreach (TopNavItem nav in navItems)
            {
                if (nav.Page == AppPage.Phrases)
                {
                    nav.SetDot(controller.PendingChangeCount > 0 ? SemanticTone.Warning : SemanticTone.Neutral, controller.PendingChangeCount > 0);
                }
                else if (nav.Page == AppPage.Protection)
                {
                    nav.SetDot(controller.Telemetry.ServerTone, true);
                }
                else if (nav.Page == AppPage.Logs)
                {
                    nav.SetDot(SemanticTone.Danger, logErrorBadgeCount > 0);
                }
            }
        }

        private void JumpToSafetyIssueRow()
        {
            if (controller.CurrentSafetyFinding != null)
            {
                int idx = controller.CurrentSafetyFinding.LineNumber - 1;
                if (idx >= 0 && idx < phraseRowControls.Length)
                {
                    SwitchPage(AppPage.Phrases, true);
                    phraseRowControls[idx].FocusInput();
                    AppleMotion.PlayPulse(phraseRowControls[idx]);
                }
            }
        }

        // ============================================================
        // TEMPLATE BROWSER
        // ============================================================

        private void RefreshTemplateView()
        {
            if (tplThemeList == null) return;
            tplSourceSegment.Visibility = controller.HasCustomTemplateFile ? Visibility.Visible : Visibility.Collapsed;
            tplSourceSegment.SetSelectedIndexSilently(controller.HasCustomTemplateFile && string.Equals(controller.SelectedTemplateSource, "custom", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
            RefreshTemplateSearchOrBrowse();
        }

        private void RefreshTemplateSearchOrBrowse()
        {
            string query = (tplSearchBox.Text ?? string.Empty).Trim();
            if (query.Length > 0)
            {
                tplBrowseGrid.Visibility = Visibility.Collapsed;
                tplSearchResultCard.Visibility = Visibility.Visible;
                RenderTemplateSearch(query);
                return;
            }
            tplBrowseGrid.Visibility = Visibility.Visible;
            tplSearchResultCard.Visibility = Visibility.Collapsed;
            tplThemeList.Children.Clear();
            tplPackGrid.Children.Clear();
            tplPreviewList.Children.Clear();

            TemplateLibrary lib = controller.Library;
            if (lib == null) { tplPreviewHeader.Text = "模板库不可用"; return; }

            string[] themes = lib.GetThemeNames();
            for (int t = 0; t < themes.Length; t++)
            {
                int tIdx = t;
                bool active = tIdx == controller.SelectedThemeIndex;
                Border row = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 1, 0, 1),
                    Cursor = Cursors.Hand,
                    Background = active ? AppleDesignTokens.AccentSoftBrush : Brushes.Transparent
                };
                row.Child = new TextBlock
                {
                    Text = themes[t],
                    FontSize = 13,
                    FontWeight = active ? FontWeights.Medium : FontWeights.Normal,
                    Foreground = active ? AppleDesignTokens.AccentBrush : AppleDesignTokens.TextPrimaryBrush
                };
                row.MouseEnter += delegate { if (tIdx != controller.SelectedThemeIndex) row.Background = AppleDesignTokens.NavHoverFillBrush; };
                row.MouseLeave += delegate { if (tIdx != controller.SelectedThemeIndex) row.Background = Brushes.Transparent; };
                row.MouseLeftButtonUp += delegate { controller.SelectThemeAndPack(tIdx, 0); };
                tplThemeList.Children.Add(row);
            }

            string[] packs = lib.GetPackNames(controller.SelectedThemeIndex);
            for (int p = 0; p < packs.Length; p++)
            {
                int pIdx = p;
                bool active = pIdx == controller.SelectedPackIndex;
                string[] lines = lib.GetPack(controller.SelectedThemeIndex, pIdx);
                string sample = lines.Length > 0 ? lines[0] : string.Empty;
                Border card = new Border
                {
                    Width = 158,
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(13, 12, 13, 12),
                    Margin = new Thickness(0, 0, 10, 10),
                    BorderThickness = new Thickness(active ? 1.5 : 1),
                    Cursor = Cursors.Hand,
                    Background = active ? AppleDesignTokens.AccentSoftBrush : AppleDesignTokens.SurfaceSecondaryBrush,
                    BorderBrush = active ? AppleDesignTokens.AccentBrush : AppleDesignTokens.BorderBrush
                };
                StackPanel s = new StackPanel();
                s.Children.Add(new TextBlock
                {
                    Text = packs[p],
                    FontSize = 13,
                    FontWeight = FontWeights.Medium,
                    Foreground = active ? AppleDesignTokens.AccentBrush : AppleDesignTokens.TextPrimaryBrush
                });
                s.Children.Add(new TextBlock
                {
                    Text = sample,
                    FontSize = 11.5,
                    Margin = new Thickness(0, 4, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = AppleDesignTokens.TextTertiaryBrush
                });
                card.Child = s;
                card.MouseLeftButtonUp += delegate { controller.SelectThemeAndPack(controller.SelectedThemeIndex, pIdx); };
                tplPackGrid.Children.Add(card);
            }

            tplPreviewHeader.Text = themes[controller.SelectedThemeIndex] + " · " + packs[controller.SelectedPackIndex];
            string[] previewLines = lib.GetPack(controller.SelectedThemeIndex, controller.SelectedPackIndex);
            for (int i = 0; i < previewLines.Length; i++)
            {
                string line = previewLines[i];
                Border item = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 1, 0, 3),
                    Background = AppleDesignTokens.SurfaceSecondaryBrush,
                    Cursor = Cursors.Hand,
                    ToolTip = "点击填入第 " + (selectedPreviewSlot + 1) + " 条槽位"
                };
                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(new TextBlock
                {
                    Text = (i + 1).ToString("D2"),
                    FontFamily = AppleDesignTokens.MonoFontFamily,
                    FontSize = 11,
                    Foreground = AppleDesignTokens.TextMutedBrush,
                    VerticalAlignment = VerticalAlignment.Center
                });
                TextBlock body = new TextBlock { Text = line, FontSize = 12.5, Foreground = AppleDesignTokens.TextPrimaryBrush, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(body, 1);
                g.Children.Add(body);
                TextBlock hint = new TextBlock { Text = "填入", FontSize = 11, Foreground = AppleDesignTokens.AccentBrush, Opacity = 0, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(hint, 2);
                g.Children.Add(hint);
                item.Child = g;
                item.MouseEnter += delegate { item.Background = AppleDesignTokens.AccentSoftBrush; AppleMotion.AnimateOpacity(hint, 1, 120); };
                item.MouseLeave += delegate { item.Background = AppleDesignTokens.SurfaceSecondaryBrush; AppleMotion.AnimateOpacity(hint, 0, 120); };
                item.MouseLeftButtonUp += delegate { controller.ApplySingleBodyToRow(selectedPreviewSlot, line); };
                tplPreviewList.Children.Add(item);
            }
        }

        private void RenderTemplateSearch(string query)
        {
            tplSearchResults.Children.Clear();
            TemplateLibrary lib = controller.Library;
            if (lib == null) return;
            string lower = query.ToLowerInvariant();
            int count = 0;
            foreach (string phrase in lib.AllPhrases)
            {
                if (!phrase.ToLowerInvariant().Contains(lower)) continue;
                count++;
                if (count > 80) break;
                string captured = phrase;
                Border row = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(14, 9, 14, 9),
                    Margin = new Thickness(0, 1, 0, 2),
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand
                };
                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(new TextBlock { Text = captured, FontSize = 13, Foreground = AppleDesignTokens.TextPrimaryBrush });
                TextBlock act = new TextBlock { Text = "填入第 " + (selectedPreviewSlot + 1) + " 条 ›", FontSize = 12, Foreground = AppleDesignTokens.AccentBrush };
                Grid.SetColumn(act, 1);
                g.Children.Add(act);
                row.Child = g;
                row.MouseEnter += delegate { row.Background = AppleDesignTokens.AccentSoftBrush; };
                row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
                row.MouseLeftButtonUp += delegate { controller.ApplySingleBodyToRow(selectedPreviewSlot, captured); };
                tplSearchResults.Children.Add(row);
            }
            if (count == 0)
            {
                tplSearchResults.Children.Add(new TextBlock
                {
                    Text = "未找到包含「" + query + "」的模板短语",
                    FontSize = 13,
                    Foreground = AppleDesignTokens.TextTertiaryBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 36, 0, 36)
                });
            }
        }

        // ============================================================
        // LOGS
        // ============================================================

        private bool DoesLogMatchFilter(LogEntry entry)
        {
            if (logFilterSegment != null)
            {
                int f = logFilterSegment.SelectedIndex;
                string lv = entry.Level ?? string.Empty;
                if (f == 1 && lv != "拉取" && lv != "回执" && lv != "同步" && lv != "同步诊断" && lv != "生效") return false;
                if (f == 2 && lv != "读取" && lv != "调用" && lv != "检测" && lv != "更新" && lv != "恢复" && lv != "进度") return false;
                if (f == 3 && entry.Tone != SemanticTone.Warning && lv != "拦截") return false;
                if (f == 4 && entry.Tone != SemanticTone.Danger && lv != "未生效") return false;
            }
            string q = logSearchBox == null ? string.Empty : (logSearchBox.Text ?? string.Empty).Trim().ToLowerInvariant();
            if (q.Length > 0 && !entry.Message.ToLowerInvariant().Contains(q) && !entry.Level.ToLowerInvariant().Contains(q)) return false;
            return true;
        }

        private void RefreshLogsView()
        {
            if (logListPanel == null) return;
            logListPanel.Children.Clear();
            foreach (LogEntry entry in controller.Logs)
            {
                if (DoesLogMatchFilter(entry)) logListPanel.Children.Add(BuildLogRow(entry));
            }
            logCountText.Text = "共 " + logListPanel.Children.Count + " 条匹配记录 · 磁盘文件：" + controller.LogFilePath;
            logScrollViewer.ScrollToBottom();
        }

        private static UIElement BuildLogRow(LogEntry entry)
        {
            Grid row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            row.Children.Add(new TextBlock
            {
                Text = entry.Timestamp.ToString("HH:mm:ss"),
                FontFamily = AppleDesignTokens.MonoFontFamily,
                FontSize = 11.5,
                Foreground = AppleDesignTokens.TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Top
            });

            Border levelBadge = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 1, 6, 1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Background = AppleDesignTokens.GetToneSoftBackground(entry.Tone),
                Child = new TextBlock
                {
                    Text = entry.Level,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = AppleDesignTokens.GetToneForeground(entry.Tone)
                }
            };
            Grid.SetColumn(levelBadge, 1);
            row.Children.Add(levelBadge);

            TextBlock msg = new TextBlock
            {
                Text = entry.Message,
                FontFamily = AppleDesignTokens.PrimaryFontFamily,
                FontSize = 12,
                Foreground = entry.Tone == SemanticTone.Danger ? AppleDesignTokens.DangerBrush : AppleDesignTokens.TextPrimaryBrush,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(msg, 2);
            row.Children.Add(msg);
            return row;
        }

        // ============================================================
        // DIALOGS / COMMAND PALETTE / SHORTCUTS
        // ============================================================

        private void OpenImportTemplateDialog()
        {
            OpenFileDialog dlg = new OpenFileDialog { Title = "导入并替换我的模板库", Filter = "模板文件 (*.txt;*.json)|*.txt;*.json", CheckFileExists = true };
            if (dlg.ShowDialog(this) == true) controller.ImportTemplateFile(dlg.FileName);
        }

        private void OpenImportShareDialog()
        {
            OpenFileDialog dlg = new OpenFileDialog { Title = "导入 10 条喊话分享方案", Filter = "喊话分享文件 (*.wgphrases.json)|*.wgphrases.json|JSON文件 (*.json)|*.json", CheckFileExists = true };
            if (dlg.ShowDialog(this) == true) controller.ImportShareFile(dlg.FileName);
        }

        private void OpenExportShareDialog()
        {
            SaveFileDialog dlg = new SaveFileDialog { Title = "导出当前 10 条喊话", Filter = "喊话分享文件 (*.wgphrases.json)|*.wgphrases.json", DefaultExt = "wgphrases.json", AddExtension = true, FileName = "我的喊话方案.wgphrases.json" };
            if (dlg.ShowDialog(this) == true) controller.ExportShareFile(dlg.FileName);
        }

        private void RegisterCommandPaletteItems()
        {
            commandPalette.RegisterCommands(new CommandItem[]
            {
                new CommandItem { Title = "保存并同步当前方案", Subtitle = "将 10 条喊话设为受保护方案", Shortcut = "Ctrl+S", IconData = AppleIcons.Check, Execute = delegate { controller.SaveAndConfirmPlan(); } },
                new CommandItem { Title = "安装强力覆盖并重开 WeGame", Subtitle = "写入补丁并自动重启客户端", IconData = AppleIcons.Bolt, Execute = delegate { controller.InstallStrongOverride(); } },
                new CommandItem { Title = "一键检测与修复", Subtitle = "核查版本、页面连接与补丁", IconData = AppleIcons.Refresh, Execute = delegate { controller.RunRepairInspection(); } },
                new CommandItem { Title = "混合随机 10 条", Subtitle = "从全库抽取不重复喊话", Shortcut = "Ctrl+Shift+R", IconData = AppleIcons.Shuffle, Execute = delegate { controller.FillMixedRandom(); SwitchPage(AppPage.Phrases, true); } },
                new CommandItem { Title = "随机整套阵容", Subtitle = "随机填入一套完整阵容", IconData = AppleIcons.Dice, Execute = delegate { controller.FillRandomPack(); SwitchPage(AppPage.Phrases, true); } },
                new CommandItem { Title = "全部切换为「所有人」", IconData = AppleIcons.Chat, Execute = delegate { controller.ApplyAudienceToAll(true); } },
                new CommandItem { Title = "全部切换为「队伍」", IconData = AppleIcons.Chat, Execute = delegate { controller.ApplyAudienceToAll(false); } },
                new CommandItem { Title = "撤销上一步编辑", Shortcut = "Ctrl+Z", IconData = AppleIcons.Undo, Execute = delegate { controller.Undo(); } },
                new CommandItem { Title = "切换浅色 / 深色外观", IconData = AppleIcons.Moon, Execute = delegate { ToggleTheme(); } },
                new CommandItem { Title = "前往：喊话方案", Shortcut = "Ctrl+1", IconData = AppleIcons.Chat, Execute = delegate { SwitchPage(AppPage.Phrases, true); } },
                new CommandItem { Title = "前往：模板库", Shortcut = "Ctrl+2", IconData = AppleIcons.Library, Execute = delegate { SwitchPage(AppPage.Templates, true); } },
                new CommandItem { Title = "前往：同步与保护", Shortcut = "Ctrl+3", IconData = AppleIcons.Shield, Execute = delegate { SwitchPage(AppPage.Protection, true); } },
                new CommandItem { Title = "前往：运行日志", Shortcut = "Ctrl+4", IconData = AppleIcons.Terminal, Execute = delegate { SwitchPage(AppPage.Logs, true); } },
                new CommandItem { Title = "导出诊断报告", IconData = AppleIcons.Export, Execute = delegate { controller.ExportDiagnosisReport(); } },
                new CommandItem { Title = "打开日志文件夹", IconData = AppleIcons.Folder, Execute = delegate { controller.OpenLogFolder(); } }
            });
        }

        private void HandleGlobalShortcuts(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (commandPalette.IsOpen) { commandPalette.Close(); e.Handled = true; return; }
                if (sheetOverlay.IsOpen) { sheetOverlay.Close(false); e.Handled = true; return; }
            }
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (e.Key == Key.K) { if (commandPalette.IsOpen) commandPalette.Close(); else commandPalette.Open(); e.Handled = true; }
                else if (e.Key == Key.S) { controller.SaveAndConfirmPlan(); e.Handled = true; }
                else if (e.Key == Key.D1) { SwitchPage(AppPage.Phrases, true); e.Handled = true; }
                else if (e.Key == Key.D2) { SwitchPage(AppPage.Templates, true); e.Handled = true; }
                else if (e.Key == Key.D3) { SwitchPage(AppPage.Protection, true); e.Handled = true; }
                else if (e.Key == Key.D4) { SwitchPage(AppPage.Logs, true); e.Handled = true; }
                else if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift) { controller.FillMixedRandom(); e.Handled = true; }
                else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift && !(Keyboard.FocusedElement is TextBox)) { controller.Redo(); e.Handled = true; }
                else if (e.Key == Key.Z && !(Keyboard.FocusedElement is TextBox)) { controller.Undo(); e.Handled = true; }
                else if (e.Key == Key.Y && !(Keyboard.FocusedElement is TextBox)) { controller.Redo(); e.Handled = true; }
            }
        }

        private void RestoreFromTray()
        {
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
        }

        private void WindowClosingHandler(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (allowCloseBypass || DesktopIntegration.IsSessionEnding || Environment.HasShutdownStarted) return;
            e.Cancel = true;
            ShowInTaskbar = false;
            Hide();
            if (trayIcon != null) trayIcon.ShowMinimizedHintOnce();
        }
    }

    // ============================================================
    // APPLE.COM TOP NAV ITEM & SUB-CONTROLS
    // ============================================================

    internal sealed class TopNavItem : Grid
    {
        public AppPage Page { get; private set; }
        public event RoutedEventHandler Click;

        private readonly TextBlock label;
        private readonly Border underline;
        private readonly Ellipse dot;
        private bool selected;
        private bool hovered;

        public TopNavItem(AppPage page, string title)
        {
            Page = page;
            Margin = new Thickness(14, 0, 14, 0);
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            VerticalAlignment = VerticalAlignment.Stretch;

            StackPanel content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            label = new TextBlock { Text = title, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            dot = new Ellipse
            {
                Width = 5.5,
                Height = 5.5,
                Margin = new Thickness(5, -6, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            content.Children.Add(label);
            content.Children.Add(dot);
            Children.Add(content);

            underline = new Border
            {
                Height = 2,
                CornerRadius = new CornerRadius(1),
                VerticalAlignment = VerticalAlignment.Bottom,
                Opacity = 0
            };
            Children.Add(underline);

            MouseEnter += delegate { hovered = true; RefreshTheme(); };
            MouseLeave += delegate { hovered = false; RefreshTheme(); };
            MouseLeftButtonUp += delegate { if (Click != null) Click(this, new RoutedEventArgs()); };
            RefreshTheme();
        }

        public void SetSelected(bool isSelected)
        {
            selected = isSelected;
            RefreshTheme();
        }

        public void SetDot(SemanticTone tone, bool visible)
        {
            dot.Fill = AppleDesignTokens.GetToneDot(tone);
            dot.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        public void RefreshTheme()
        {
            label.Foreground = (selected || hovered) ? AppleDesignTokens.TextPrimaryBrush : AppleDesignTokens.TextTertiaryBrush;
            label.FontWeight = selected ? FontWeights.Medium : FontWeights.Normal;
            underline.Background = AppleDesignTokens.TextPrimaryBrush;
            AppleMotion.AnimateOpacity(underline, selected ? 1 : 0, 160);
        }
    }

    internal sealed class MetricCardControl : Border
    {
        private readonly AppleStatusDot dot;
        private readonly TextBlock valueLabel;
        private SemanticTone currentTone = SemanticTone.Neutral;

        public MetricCardControl(string caption)
        {
            CornerRadius = new CornerRadius(AppleDesignTokens.RadiusCard);
            BorderThickness = new Thickness(1);
            Padding = new Thickness(16, 14, 16, 14);

            StackPanel stack = new StackPanel();
            StackPanel header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            dot = new AppleStatusDot(6.5) { Margin = new Thickness(0, 0, 6, 0) };
            TextBlock cap = new TextBlock { Text = caption, FontSize = 11.5 };
            cap.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
            header.Children.Add(dot);
            header.Children.Add(cap);
            stack.Children.Add(header);

            valueLabel = new TextBlock
            {
                Text = "准备中",
                FontSize = 13.5,
                FontWeight = FontWeights.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            stack.Children.Add(valueLabel);
            Child = stack;

            AppleDesignTokens.ThemeChanged += delegate { ApplyTheme(); };
            ApplyTheme();
        }

        public void Update(string text, SemanticTone tone, string tooltip = null)
        {
            valueLabel.Text = text ?? string.Empty;
            currentTone = tone;
            if (tooltip != null) ToolTip = tooltip;
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            Background = AppleDesignTokens.SurfaceBrush;
            BorderBrush = AppleDesignTokens.BorderBrush;
            Effect = AppleDesignTokens.CreateCardShadow();
            dot.SetTone(currentTone, currentTone == SemanticTone.Success);
            valueLabel.Foreground = currentTone == SemanticTone.Neutral
                ? AppleDesignTokens.TextPrimaryBrush
                : AppleDesignTokens.GetToneForeground(currentTone);
        }
    }

    internal sealed class PhraseRowControl : Border
    {
        public int RowIndex { get; private set; }
        public string Text { get { return inputBox.Text ?? string.Empty; } }

        public event Action TextChanged;
        public event Action TextCommitted;
        public event Action<bool> AudienceChanged;
        public event Action RandomRequested;
        public event Action CopyRequested;
        public event Action ClearRequested;
        public event Action<int> DragStarted;
        public event Action<int> DroppedOn;

        private readonly Border dropLine;
        private readonly TextBlock numberLabel;
        private readonly AppleSegmentedControl audienceSegment;
        private readonly Border inputWell;
        private readonly TextBox inputBox;
        private readonly TextBlock counterLabel;
        private readonly StackPanel hoverActions;
        private readonly Border issueDot;
        private bool focused;
        private RowIssue currentIssue;

        public PhraseRowControl(int index, bool isLast)
        {
            RowIndex = index;
            Height = 46;
            AllowDrop = true;
            BorderThickness = isLast ? new Thickness(0) : new Thickness(0, 0, 0, 1);
            Background = Brushes.Transparent;
            SetResourceReference(Border.BorderBrushProperty, "HairlineBrush");

            Grid root = new Grid();
            dropLine = new Border
            {
                Height = 2,
                VerticalAlignment = VerticalAlignment.Top,
                Background = AppleDesignTokens.AccentBrush,
                Margin = new Thickness(14, 0, 14, 0),
                Opacity = 0
            };
            root.Children.Add(dropLine);

            Grid row = new Grid { Margin = new Thickness(10, 0, 10, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid handle = CreateDragHandle();
            handle.Cursor = Cursors.SizeAll;
            handle.ToolTip = "拖动调整顺序";
            handle.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (DragStarted != null) DragStarted(RowIndex);
                DragDrop.DoDragDrop(this, RowIndex, DragDropEffects.Move);
                e.Handled = true;
            };
            row.Children.Add(handle);

            Grid numHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            numberLabel = new TextBlock
            {
                Text = (index + 1).ToString("D2"),
                FontFamily = AppleDesignTokens.MonoFontFamily,
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            numberLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            issueDot = new Border
            {
                Width = 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -1, 4, 0),
                Visibility = Visibility.Collapsed
            };
            numHost.Children.Add(numberLabel);
            numHost.Children.Add(issueDot);
            Grid.SetColumn(numHost, 1);
            row.Children.Add(numHost);

            audienceSegment = new AppleSegmentedControl(new string[] { "队伍", "所有人" }, 26, 11.5)
            {
                Width = 104,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            audienceSegment.SelectedIndexChanged += delegate
            {
                if (AudienceChanged != null) AudienceChanged(audienceSegment.SelectedIndex == 1);
            };
            Grid.SetColumn(audienceSegment, 2);
            row.Children.Add(audienceSegment);

            inputWell = new Border
            {
                Height = 32,
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 0, 10, 0),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid inputGrid = new Grid();
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            inputBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontFamily = AppleDesignTokens.PrimaryFontFamily,
                FontSize = 13,
                MaxLength = Patcher.MaxPhraseLength,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            inputBox.SetResourceReference(TextBox.ForegroundProperty, "TextPrimaryBrush");
            inputBox.SetResourceReference(TextBox.CaretBrushProperty, "AccentBrush");
            inputBox.TextChanged += delegate
            {
                UpdateCounter();
                if (TextChanged != null) TextChanged();
            };
            inputBox.GotFocus += delegate { focused = true; UpdateWellAppearance(); };
            inputBox.LostFocus += delegate
            {
                focused = false;
                UpdateWellAppearance();
                if (TextCommitted != null) TextCommitted();
            };
            inputGrid.Children.Add(inputBox);

            counterLabel = new TextBlock
            {
                Text = "0/50",
                FontFamily = AppleDesignTokens.MonoFontFamily,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(counterLabel, 1);
            inputGrid.Children.Add(counterLabel);
            inputWell.Child = inputGrid;
            Grid.SetColumn(inputWell, 3);
            row.Children.Add(inputWell);

            hoverActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.52 };
            AppleButton rndBtn = new AppleButton("", AppleButtonStyle.Plain, AppleIcons.Dice, 26) { Width = 26, Padding = new Thickness(0), ToolTip = "随机替换此条" };
            rndBtn.Click += delegate { if (RandomRequested != null) RandomRequested(); };
            AppleButton copyBtn = new AppleButton("", AppleButtonStyle.Plain, AppleIcons.Copy, 26) { Width = 26, Padding = new Thickness(0), ToolTip = "复制此条" };
            copyBtn.Click += delegate { if (CopyRequested != null) CopyRequested(); };
            AppleButton clrBtn = new AppleButton("", AppleButtonStyle.Plain, AppleIcons.Close, 26) { Width = 26, Padding = new Thickness(0), ToolTip = "清空此条" };
            clrBtn.Click += delegate { if (ClearRequested != null) ClearRequested(); };
            hoverActions.Children.Add(rndBtn);
            hoverActions.Children.Add(copyBtn);
            hoverActions.Children.Add(clrBtn);
            Grid.SetColumn(hoverActions, 4);
            row.Children.Add(hoverActions);

            root.Children.Add(row);
            Child = root;

            MouseEnter += delegate { AppleMotion.AnimateOpacity(hoverActions, 1.0, 120); };
            MouseLeave += delegate { if (!focused) AppleMotion.AnimateOpacity(hoverActions, 0.52, 160); };
            DragEnter += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(typeof(int)))
                {
                    e.Effects = DragDropEffects.Move;
                    dropLine.Opacity = 1;
                    Background = AppleDesignTokens.AccentSoftBrush;
                }
            };
            DragLeave += delegate { dropLine.Opacity = 0; Background = Brushes.Transparent; };
            Drop += delegate(object s, DragEventArgs e)
            {
                dropLine.Opacity = 0;
                Background = Brushes.Transparent;
                if (e.Data.GetDataPresent(typeof(int)) && DroppedOn != null) DroppedOn(RowIndex);
            };

            AppleDesignTokens.ThemeChanged += delegate { UpdateWellAppearance(); UpdateCounter(); };
            UpdateWellAppearance();
            UpdateCounter();
        }

        private Grid CreateDragHandle()
        {
            Grid g = new Grid { Width = 14, Height = 16, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    Ellipse d = new Ellipse
                    {
                        Width = 2.8,
                        Height = 2.8,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(c * 5.5 + 2, r * 4.8 + 2, 0, 0)
                    };
                    d.SetResourceReference(Ellipse.FillProperty, "TextMutedBrush");
                    g.Children.Add(d);
                }
            }
            return g;
        }

        public void SetValue(string text, bool isAllAudience)
        {
            inputBox.Text = text ?? string.Empty;
            audienceSegment.SetSelectedIndexSilently(isAllAudience ? 1 : 0);
            UpdateCounter();
        }

        public void SetIssue(RowIssue issue)
        {
            currentIssue = issue;
            if (issue == null)
            {
                issueDot.Visibility = Visibility.Collapsed;
                ToolTip = null;
                numberLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            }
            else
            {
                issueDot.Visibility = Visibility.Visible;
                issueDot.Background = AppleDesignTokens.GetToneDot(issue.Tone);
                numberLabel.Foreground = AppleDesignTokens.GetToneForeground(issue.Tone);
                ToolTip = issue.Message;
            }
            UpdateWellAppearance();
        }

        public void FocusInput()
        {
            inputBox.Focus();
            inputBox.SelectAll();
        }

        private void UpdateCounter()
        {
            int len = (inputBox.Text ?? string.Empty).Trim().Length;
            counterLabel.Text = len + "/" + Patcher.WeGameMaxPhraseLength;
            if (len > Patcher.MaxPhraseLength) counterLabel.Foreground = AppleDesignTokens.DangerBrush;
            else if (len > Patcher.WeGameMaxPhraseLength) counterLabel.Foreground = AppleDesignTokens.WarningBrush;
            else if (len == 0) counterLabel.Foreground = AppleDesignTokens.TextMutedBrush;
            else counterLabel.Foreground = AppleDesignTokens.TextTertiaryBrush;
        }

        private void UpdateWellAppearance()
        {
            inputWell.Background = focused ? AppleDesignTokens.SurfaceBrush : AppleDesignTokens.InputWellBrush;
            if (currentIssue != null && currentIssue.Tone == SemanticTone.Danger)
            {
                inputWell.BorderBrush = AppleDesignTokens.DangerDotBrush;
                inputWell.BorderThickness = new Thickness(1.4);
            }
            else if (currentIssue != null && currentIssue.Tone == SemanticTone.Warning)
            {
                inputWell.BorderBrush = AppleDesignTokens.WarningDotBrush;
                inputWell.BorderThickness = new Thickness(1.2);
            }
            else if (focused)
            {
                inputWell.BorderBrush = AppleDesignTokens.AccentBrush;
                inputWell.BorderThickness = new Thickness(1.4);
            }
            else
            {
                inputWell.BorderBrush = Brushes.Transparent;
                inputWell.BorderThickness = new Thickness(1);
            }
        }
    }
}
