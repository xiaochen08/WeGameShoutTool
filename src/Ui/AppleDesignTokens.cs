using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace WeGameShoutTool.Ui
{
    internal enum AppleThemeMode
    {
        Light,
        Dark
    }

    /// <summary>
    /// 苹果官网（apple.com.cn）设计语言令牌系统。
    /// 采用纯白 / #F5F5F7 高级浅灰交替大画布、#0071E3 官网经典蓝与全圆角 Pill 几何语言。
    /// 字体优选拥有完整真实字重（Light/Regular/Medium/Bold）的 Noto Sans SC，杜绝 WPF 伪粗体发糊问题。
    /// </summary>
    internal static class AppleDesignTokens
    {
        // Spacing & Geometry
        public const double SpaceXS = 4;
        public const double SpaceSM = 8;
        public const double SpaceMD = 12;
        public const double SpaceLG = 16;
        public const double SpaceXL = 20;
        public const double Space2XL = 28;

        public const double RadiusCard = 18;        // Apple.com signature Bento card radius
        public const double RadiusCardSmall = 14;
        public const double RadiusControl = 10;
        public const double RadiusSmall = 8;
        public const double RadiusPill = 999;

        public const double TopNavHeight = 50;
        public const double BottomBarHeight = 62;

        // Motion curves (Apple crisp ease-out)
        public static readonly CubicEase EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        public static readonly QuinticEase EaseOutQuint = new QuinticEase { EasingMode = EasingMode.EaseOut };

        public static readonly Duration DurationFast = DurationFromMs(150);
        public static readonly Duration DurationNormal = DurationFromMs(220);

        public static Duration DurationFromMs(double ms)
        {
            return new Duration(TimeSpan.FromMilliseconds(ms));
        }

        // Clean, crisp font stack — Noto Sans SC has true Medium(500) & Bold(700) weights!
        // Falls back cleanly to Microsoft YaHei UI on systems without Noto Sans SC.
        public static readonly FontFamily PrimaryFontFamily = new FontFamily("Noto Sans SC, Microsoft YaHei UI");
        public static readonly FontFamily DisplayFontFamily = new FontFamily("Noto Sans SC, Microsoft YaHei UI");
        public static readonly FontFamily MonoFontFamily = new FontFamily("Cascadia Mono, Consolas, Noto Sans SC");

        // Dynamic theme state
        public static AppleThemeMode CurrentMode { get; private set; }
        public static event EventHandler ThemeChanged;

        // Color Tokens
        public static Color CanvasColor { get; private set; }
        public static Color SidebarColor { get; private set; }
        public static Color ToolbarColor { get; private set; }
        public static Color SurfaceColor { get; private set; }
        public static Color SurfaceElevatedColor { get; private set; }
        public static Color SurfaceSecondaryColor { get; private set; }
        public static Color SurfaceHoverColor { get; private set; }
        public static Color SurfacePressedColor { get; private set; }
        public static Color InputWellColor { get; private set; }
        public static Color InputWellHoverColor { get; private set; }
        public static Color LogSurfaceColor { get; private set; }
        public static Color BottomBarColor { get; private set; }

        public static Color BorderColor { get; private set; }
        public static Color HairlineColor { get; private set; }
        public static Color ControlBorderColor { get; private set; }
        public static Color OverlayScrimColor { get; private set; }

        public static Color TextPrimaryColor { get; private set; }
        public static Color TextSecondaryColor { get; private set; }
        public static Color TextTertiaryColor { get; private set; }
        public static Color TextMutedColor { get; private set; }

        public static Color AccentColor { get; private set; }
        public static Color AccentHoverColor { get; private set; }
        public static Color AccentPressedColor { get; private set; }
        public static Color AccentSoftColor { get; private set; }
        public static Color AccentBorderColor { get; private set; }

        public static Color SuccessColor { get; private set; }
        public static Color SuccessDotColor { get; private set; }
        public static Color SuccessSoftColor { get; private set; }
        public static Color SuccessBorderColor { get; private set; }

        public static Color WarningColor { get; private set; }
        public static Color WarningDotColor { get; private set; }
        public static Color WarningSoftColor { get; private set; }
        public static Color WarningBorderColor { get; private set; }

        public static Color DangerColor { get; private set; }
        public static Color DangerDotColor { get; private set; }
        public static Color DangerSoftColor { get; private set; }
        public static Color DangerBorderColor { get; private set; }

        public static Color NeutralDotColor { get; private set; }
        public static Color ScrollThumbColor { get; private set; }
        public static Color ScrollThumbHoverColor { get; private set; }
        public static Color NavSelectedFillColor { get; private set; }
        public static Color NavHoverFillColor { get; private set; }
        public static Color SegmentedPillColor { get; private set; }
        public static Color SegmentedTrackColor { get; private set; }

        // Frozen SolidColorBrushes
        public static SolidColorBrush CanvasBrush { get; private set; }
        public static SolidColorBrush SidebarBrush { get; private set; }
        public static SolidColorBrush ToolbarBrush { get; private set; }
        public static SolidColorBrush SurfaceBrush { get; private set; }
        public static SolidColorBrush SurfaceElevatedBrush { get; private set; }
        public static SolidColorBrush SurfaceSecondaryBrush { get; private set; }
        public static SolidColorBrush SurfaceHoverBrush { get; private set; }
        public static SolidColorBrush SurfacePressedBrush { get; private set; }
        public static SolidColorBrush InputWellBrush { get; private set; }
        public static SolidColorBrush InputWellHoverBrush { get; private set; }
        public static SolidColorBrush LogSurfaceBrush { get; private set; }
        public static SolidColorBrush BottomBarBrush { get; private set; }

        public static SolidColorBrush BorderBrush { get; private set; }
        public static SolidColorBrush HairlineBrush { get; private set; }
        public static SolidColorBrush ControlBorderBrush { get; private set; }
        public static SolidColorBrush OverlayScrimBrush { get; private set; }

        public static SolidColorBrush TextPrimaryBrush { get; private set; }
        public static SolidColorBrush TextSecondaryBrush { get; private set; }
        public static SolidColorBrush TextTertiaryBrush { get; private set; }
        public static SolidColorBrush TextMutedBrush { get; private set; }

        public static SolidColorBrush AccentBrush { get; private set; }
        public static SolidColorBrush AccentHoverBrush { get; private set; }
        public static SolidColorBrush AccentPressedBrush { get; private set; }
        public static SolidColorBrush AccentSoftBrush { get; private set; }
        public static SolidColorBrush AccentBorderBrush { get; private set; }

        public static SolidColorBrush SuccessBrush { get; private set; }
        public static SolidColorBrush SuccessDotBrush { get; private set; }
        public static SolidColorBrush SuccessSoftBrush { get; private set; }
        public static SolidColorBrush SuccessBorderBrush { get; private set; }

        public static SolidColorBrush WarningBrush { get; private set; }
        public static SolidColorBrush WarningDotBrush { get; private set; }
        public static SolidColorBrush WarningSoftBrush { get; private set; }
        public static SolidColorBrush WarningBorderBrush { get; private set; }

        public static SolidColorBrush DangerBrush { get; private set; }
        public static SolidColorBrush DangerDotBrush { get; private set; }
        public static SolidColorBrush DangerSoftBrush { get; private set; }
        public static SolidColorBrush DangerBorderBrush { get; private set; }

        public static SolidColorBrush NeutralDotBrush { get; private set; }
        public static SolidColorBrush ScrollThumbBrush { get; private set; }
        public static SolidColorBrush ScrollThumbHoverBrush { get; private set; }
        public static SolidColorBrush NavSelectedFillBrush { get; private set; }
        public static SolidColorBrush NavHoverFillBrush { get; private set; }
        public static SolidColorBrush SegmentedPillBrush { get; private set; }
        public static SolidColorBrush SegmentedTrackBrush { get; private set; }

        public static ResourceDictionary SharedResources { get; private set; }

        static AppleDesignTokens()
        {
            SharedResources = new ResourceDictionary();
            ApplyTheme(AppleThemeMode.Light, false);
        }

        public static void ApplyTheme(AppleThemeMode mode, bool raiseEvent = true)
        {
            CurrentMode = mode;

            if (mode == AppleThemeMode.Dark)
            {
                // Codex Graphite Neutral Dark Palette (#161616 canvas + #1C1C1C cards + measured text contrast)
                CanvasColor = C(22, 22, 22);              // #161616
                SidebarColor = C(22, 22, 22);             // #161616
                ToolbarColor = C(240, 22, 22, 22);        // #161616
                SurfaceColor = C(28, 28, 28);             // #1C1C1C
                SurfaceElevatedColor = C(34, 34, 34);     // #222222
                SurfaceSecondaryColor = C(34, 34, 34);    // #222222
                SurfaceHoverColor = C(42, 42, 42);        // #2A2A2A
                SurfacePressedColor = C(51, 51, 51);      // #333333
                InputWellColor = C(34, 34, 34);           // #222222
                InputWellHoverColor = C(42, 42, 42);      // #2A2A2A
                LogSurfaceColor = C(22, 22, 22);          // #161616
                BottomBarColor = C(245, 22, 22, 22);      // #161616

                BorderColor = C(20, 255, 255, 255);       // crisp whisper border
                HairlineColor = C(18, 255, 255, 255);
                ControlBorderColor = C(28, 255, 255, 255);
                OverlayScrimColor = C(148, 0, 0, 0);

                TextPrimaryColor = C(220, 220, 220);      // #DCDCDC (12.5:1 on #161616)
                TextSecondaryColor = C(184, 184, 184);    // #B8B8B8 (8.6:1)
                TextTertiaryColor = C(142, 142, 142);     // #8E8E8E (5.2:1)
                TextMutedColor = C(104, 104, 104);        // #686868

                AccentColor = C(37, 111, 209);            // #256FD1 (4.9:1 with white text)
                AccentHoverColor = C(47, 124, 224);       // #2F7CE0
                AccentPressedColor = C(30, 95, 184);      // #1E5FB8
                AccentSoftColor = C(36, 90, 163, 255);
                AccentBorderColor = C(70, 90, 163, 255);

                SuccessColor = C(98, 212, 132);
                SuccessDotColor = C(52, 199, 89);
                SuccessSoftColor = C(36, 52, 199, 89);
                SuccessBorderColor = C(66, 52, 199, 89);

                WarningColor = C(240, 186, 82);
                WarningDotColor = C(224, 158, 40);
                WarningSoftColor = C(36, 224, 158, 40);
                WarningBorderColor = C(66, 224, 158, 40);

                DangerColor = C(245, 128, 121);
                DangerDotColor = C(229, 90, 82);
                DangerSoftColor = C(36, 229, 90, 82);
                DangerBorderColor = C(66, 229, 90, 82);

                NeutralDotColor = C(115, 115, 115);
                ScrollThumbColor = C(46, 255, 255, 255);
                ScrollThumbHoverColor = C(72, 255, 255, 255);
                NavSelectedFillColor = C(24, 255, 255, 255);
                NavHoverFillColor = C(14, 255, 255, 255);
                SegmentedTrackColor = C(34, 34, 34);
                SegmentedPillColor = C(46, 46, 46);
            }
            else
            {
                // Apple.com Official Light Palette (#F5F5F7 canvas + #FFFFFF cards + #0071E3 blue)
                CanvasColor = C(245, 245, 247);           // #F5F5F7 iconic apple.com grey
                SidebarColor = C(250, 250, 252);
                ToolbarColor = C(255, 255, 255);          // #FFFFFF crisp clean top nav
                SurfaceColor = C(255, 255, 255);          // #FFFFFF pure white Bento cards
                SurfaceElevatedColor = C(255, 255, 255);
                SurfaceSecondaryColor = C(245, 245, 247); // #F5F5F7
                SurfaceHoverColor = C(235, 235, 240);     // #EBEBF0
                SurfacePressedColor = C(226, 226, 232);
                InputWellColor = C(245, 245, 247);        // soft inset well
                InputWellHoverColor = C(240, 240, 244);
                LogSurfaceColor = C(250, 250, 252);
                BottomBarColor = C(255, 255, 255);        // crisp white footer

                BorderColor = C(16, 0, 0, 0);             // whisper-quiet rgba(0,0,0,0.06)
                HairlineColor = C(14, 0, 0, 0);           // #F1F1F3 feel
                ControlBorderColor = C(28, 0, 0, 0);      // #D2D2D7 soft outline
                OverlayScrimColor = C(80, 0, 0, 0);

                TextPrimaryColor = C(29, 29, 31);         // #1D1D1F apple.com ink
                TextSecondaryColor = C(66, 66, 69);       // #424245
                TextTertiaryColor = C(110, 110, 115);     // #6E6E73 apple.com secondary
                TextMutedColor = C(134, 134, 139);        // #86868B

                AccentColor = C(0, 113, 227);             // #0071E3 apple.com classic blue!
                AccentHoverColor = C(0, 119, 237);        // #0077ED
                AccentPressedColor = C(0, 102, 204);      // #0066CC
                AccentSoftColor = C(234, 243, 255);
                AccentBorderColor = C(194, 221, 255);

                SuccessColor = C(29, 131, 55);
                SuccessDotColor = C(52, 199, 89);
                SuccessSoftColor = C(234, 247, 238);
                SuccessBorderColor = C(192, 232, 204);

                WarningColor = C(166, 78, 0);
                WarningDotColor = C(255, 149, 0);
                WarningSoftColor = C(255, 244, 229);
                WarningBorderColor = C(245, 214, 168);

                DangerColor = C(208, 22, 32);
                DangerDotColor = C(255, 59, 48);
                DangerSoftColor = C(254, 236, 236);
                DangerBorderColor = C(246, 200, 200);

                NeutralDotColor = C(134, 134, 139);
                ScrollThumbColor = C(48, 0, 0, 0);
                ScrollThumbHoverColor = C(90, 0, 0, 0);
                NavSelectedFillColor = C(245, 245, 247);
                NavHoverFillColor = C(12, 0, 0, 0);
                SegmentedTrackColor = C(235, 235, 240);
                SegmentedPillColor = C(255, 255, 255);
            }

            // Rebuild frozen brushes
            CanvasBrush = B(CanvasColor);
            SidebarBrush = B(SidebarColor);
            ToolbarBrush = B(ToolbarColor);
            SurfaceBrush = B(SurfaceColor);
            SurfaceElevatedBrush = B(SurfaceElevatedColor);
            SurfaceSecondaryBrush = B(SurfaceSecondaryColor);
            SurfaceHoverBrush = B(SurfaceHoverColor);
            SurfacePressedBrush = B(SurfacePressedColor);
            InputWellBrush = B(InputWellColor);
            InputWellHoverBrush = B(InputWellHoverColor);
            LogSurfaceBrush = B(LogSurfaceColor);
            BottomBarBrush = B(BottomBarColor);

            BorderBrush = B(BorderColor);
            HairlineBrush = B(HairlineColor);
            ControlBorderBrush = B(ControlBorderColor);
            OverlayScrimBrush = B(OverlayScrimColor);

            TextPrimaryBrush = B(TextPrimaryColor);
            TextSecondaryBrush = B(TextSecondaryColor);
            TextTertiaryBrush = B(TextTertiaryColor);
            TextMutedBrush = B(TextMutedColor);

            AccentBrush = B(AccentColor);
            AccentHoverBrush = B(AccentHoverColor);
            AccentPressedBrush = B(AccentPressedColor);
            AccentSoftBrush = B(AccentSoftColor);
            AccentBorderBrush = B(AccentBorderColor);

            SuccessBrush = B(SuccessColor);
            SuccessDotBrush = B(SuccessDotColor);
            SuccessSoftBrush = B(SuccessSoftColor);
            SuccessBorderBrush = B(SuccessBorderColor);

            WarningBrush = B(WarningColor);
            WarningDotBrush = B(WarningDotColor);
            WarningSoftBrush = B(WarningSoftColor);
            WarningBorderBrush = B(WarningBorderColor);

            DangerBrush = B(DangerColor);
            DangerDotBrush = B(DangerDotColor);
            DangerSoftBrush = B(DangerSoftColor);
            DangerBorderBrush = B(DangerBorderColor);

            NeutralDotBrush = B(NeutralDotColor);
            ScrollThumbBrush = B(ScrollThumbColor);
            ScrollThumbHoverBrush = B(ScrollThumbHoverColor);
            NavSelectedFillBrush = B(NavSelectedFillColor);
            NavHoverFillBrush = B(NavHoverFillColor);
            SegmentedPillBrush = B(SegmentedPillColor);
            SegmentedTrackBrush = B(SegmentedTrackColor);

            SetRes("CanvasBrush", CanvasBrush);
            SetRes("SidebarBrush", SidebarBrush);
            SetRes("ToolbarBrush", ToolbarBrush);
            SetRes("SurfaceBrush", SurfaceBrush);
            SetRes("SurfaceElevatedBrush", SurfaceElevatedBrush);
            SetRes("SurfaceSecondaryBrush", SurfaceSecondaryBrush);
            SetRes("SurfaceHoverBrush", SurfaceHoverBrush);
            SetRes("SurfacePressedBrush", SurfacePressedBrush);
            SetRes("InputWellBrush", InputWellBrush);
            SetRes("InputWellHoverBrush", InputWellHoverBrush);
            SetRes("LogSurfaceBrush", LogSurfaceBrush);
            SetRes("BottomBarBrush", BottomBarBrush);
            SetRes("BorderBrush", BorderBrush);
            SetRes("HairlineBrush", HairlineBrush);
            SetRes("ControlBorderBrush", ControlBorderBrush);
            SetRes("TextPrimaryBrush", TextPrimaryBrush);
            SetRes("TextSecondaryBrush", TextSecondaryBrush);
            SetRes("TextTertiaryBrush", TextTertiaryBrush);
            SetRes("TextMutedBrush", TextMutedBrush);
            SetRes("AccentBrush", AccentBrush);
            SetRes("AccentSoftBrush", AccentSoftBrush);
            SetRes("AccentBorderBrush", AccentBorderBrush);
            SetRes("SuccessBrush", SuccessBrush);
            SetRes("SuccessDotBrush", SuccessDotBrush);
            SetRes("SuccessSoftBrush", SuccessSoftBrush);
            SetRes("WarningBrush", WarningBrush);
            SetRes("WarningDotBrush", WarningDotBrush);
            SetRes("WarningSoftBrush", WarningSoftBrush);
            SetRes("DangerBrush", DangerBrush);
            SetRes("DangerDotBrush", DangerDotBrush);
            SetRes("DangerSoftBrush", DangerSoftBrush);
            SetRes("NeutralDotBrush", NeutralDotBrush);
            SetRes("ScrollThumbBrush", ScrollThumbBrush);
            SetRes("ScrollThumbHoverBrush", ScrollThumbHoverBrush);
            SetRes("NavSelectedFillBrush", NavSelectedFillBrush);
            SetRes("NavHoverFillBrush", NavHoverFillBrush);
            SetRes("SegmentedTrackBrush", SegmentedTrackBrush);
            SetRes("SegmentedPillBrush", SegmentedPillBrush);

            if (raiseEvent && ThemeChanged != null)
            {
                ThemeChanged(null, EventArgs.Empty);
            }
        }

        private static void SetRes(string key, object value)
        {
            SharedResources[key] = value;
        }

        public static SolidColorBrush GetToneForeground(SemanticTone tone)
        {
            switch (tone)
            {
                case SemanticTone.Accent: return AccentBrush;
                case SemanticTone.Success: return SuccessBrush;
                case SemanticTone.Warning: return WarningBrush;
                case SemanticTone.Danger: return DangerBrush;
                default: return TextSecondaryBrush;
            }
        }

        public static SolidColorBrush GetToneSoftBackground(SemanticTone tone)
        {
            switch (tone)
            {
                case SemanticTone.Accent: return AccentSoftBrush;
                case SemanticTone.Success: return SuccessSoftBrush;
                case SemanticTone.Warning: return WarningSoftBrush;
                case SemanticTone.Danger: return DangerSoftBrush;
                default: return SurfaceSecondaryBrush;
            }
        }

        public static SolidColorBrush GetToneBorder(SemanticTone tone)
        {
            switch (tone)
            {
                case SemanticTone.Accent: return AccentBorderBrush;
                case SemanticTone.Success: return SuccessBorderBrush;
                case SemanticTone.Warning: return WarningBorderBrush;
                case SemanticTone.Danger: return DangerBorderBrush;
                default: return BorderBrush;
            }
        }

        public static SolidColorBrush GetToneDot(SemanticTone tone)
        {
            switch (tone)
            {
                case SemanticTone.Accent: return AccentBrush;
                case SemanticTone.Success: return SuccessDotBrush;
                case SemanticTone.Warning: return WarningDotBrush;
                case SemanticTone.Danger: return DangerDotBrush;
                default: return NeutralDotBrush;
            }
        }

        public static DropShadowEffect CreateCardShadow()
        {
            if (CurrentMode == AppleThemeMode.Dark)
            {
                return null; // Apple.com dark mode uses pure tonal contrast, zero muddy shadows
            }
            return new DropShadowEffect
            {
                Color = Colors.Black,
                Direction = 270,
                ShadowDepth = 2,
                BlurRadius = 16,
                Opacity = 0.04,
                RenderingBias = RenderingBias.Performance
            };
        }

        public static DropShadowEffect CreateFloatingShadow()
        {
            return new DropShadowEffect
            {
                Color = Colors.Black,
                Direction = 270,
                ShadowDepth = 10,
                BlurRadius = 32,
                Opacity = CurrentMode == AppleThemeMode.Dark ? 0.60 : 0.14,
                RenderingBias = RenderingBias.Performance
            };
        }

        public static DropShadowEffect CreatePillShadow()
        {
            return new DropShadowEffect
            {
                Color = Colors.Black,
                Direction = 270,
                ShadowDepth = 1,
                BlurRadius = 5,
                Opacity = CurrentMode == AppleThemeMode.Dark ? 0.35 : 0.09,
                RenderingBias = RenderingBias.Performance
            };
        }

        private static Color C(byte r, byte g, byte b)
        {
            return Color.FromRgb(r, g, b);
        }

        private static Color C(byte a, byte r, byte g, byte b)
        {
            return Color.FromArgb(a, r, g, b);
        }

        private static SolidColorBrush B(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
