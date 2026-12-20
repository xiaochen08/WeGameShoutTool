using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WeGameShoutTool
{
    internal enum SemanticTone
    {
        Neutral,
        Accent,
        Success,
        Warning,
        Danger
    }

    internal static class DpiBootstrap
    {
        public static void Enable()
        {
            try
            {
                SetProcessDPIAware();
            }
            catch
            {
            }
        }

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();
    }

    internal static class AppleTheme
    {
        // Apple macOS Sequoia / Sonoma Light Mode Palette
        public static readonly Color Canvas = Color.FromArgb(245, 245, 247);            // #F5F5F7
        public static readonly Color Surface = Color.FromArgb(255, 255, 255);           // #FFFFFF
        public static readonly Color SurfaceSecondary = Color.FromArgb(242, 242, 247);  // #F2F2F7
        public static readonly Color SurfaceHover = Color.FromArgb(234, 234, 240);      // #EAEAF0
        public static readonly Color SurfacePressed = Color.FromArgb(224, 224, 232);    // #E0E0E8
        public static readonly Color InputWell = Color.FromArgb(246, 246, 249);         // #F6F6F9
        public static readonly Color InputWellHover = Color.FromArgb(240, 240, 245);    // #F0F0F5
        public static readonly Color LogSurface = Color.FromArgb(250, 250, 252);        // #FAFAFC

        // Borders & Hairlines
        public static readonly Color CardBorder = Color.FromArgb(229, 229, 234);        // #E5E5EA
        public static readonly Color CardShadow = Color.FromArgb(14, 0, 0, 0);
        public static readonly Color Hairline = Color.FromArgb(236, 236, 241);          // #ECECF1
        public static readonly Color ControlBorder = Color.FromArgb(216, 216, 224);     // #D8D8E0

        // Typography Hierarchy (4 Tiers)
        public static readonly Color TextPrimary = Color.FromArgb(29, 29, 31);          // #1D1D1F
        public static readonly Color TextSecondary = Color.FromArgb(110, 110, 115);     // #6E6E73
        public static readonly Color TextTertiary = Color.FromArgb(134, 134, 139);      // #86868B
        public static readonly Color TextMuted = Color.FromArgb(174, 174, 178);         // #AEAEB2

        // Accent: Apple System Blue
        public static readonly Color Accent = Color.FromArgb(0, 122, 255);              // #007AFF
        public static readonly Color AccentHover = Color.FromArgb(0, 102, 214);         // #0066D6
        public static readonly Color AccentPressed = Color.FromArgb(0, 85, 179);        // #0055B3
        public static readonly Color AccentSoft = Color.FromArgb(234, 243, 255);        // #EAF3FF
        public static readonly Color AccentFocusRing = Color.FromArgb(88, 0, 122, 255);

        // Semantic Status Colors
        public static readonly Color Success = Color.FromArgb(36, 138, 61);             // #248A3D
        public static readonly Color SuccessDot = Color.FromArgb(52, 199, 89);          // #34C759
        public static readonly Color SuccessSoft = Color.FromArgb(234, 247, 238);       // #EAF7EE

        public static readonly Color Warning = Color.FromArgb(178, 80, 0);              // #B25000
        public static readonly Color WarningDot = Color.FromArgb(255, 159, 10);         // #FF9F0A
        public static readonly Color WarningSoft = Color.FromArgb(255, 245, 228);       // #FFF5E4

        public static readonly Color Danger = Color.FromArgb(215, 0, 21);               // #D70015
        public static readonly Color DangerDot = Color.FromArgb(255, 59, 48);           // #FF3B30
        public static readonly Color DangerSoft = Color.FromArgb(254, 236, 236);        // #FEECEC

        public static readonly Color NeutralDot = Color.FromArgb(142, 142, 147);        // #8E8E93

        // Geometry (96 DPI logical baseline; scaled via S() at runtime)
        public const int CardRadius = 14;
        public const int ControlRadius = 8;
        public const int SmallRadius = 6;

        private static float dpiScale = -1f;

        public static float DpiScale
        {
            get
            {
                if (dpiScale <= 0f)
                {
                    try
                    {
                        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                        {
                            dpiScale = Math.Max(1f, g.DpiX / 96f);
                        }
                    }
                    catch
                    {
                        dpiScale = 1f;
                    }
                }
                return dpiScale;
            }
        }

        public static int S(int logicalPx)
        {
            return (int)Math.Round(logicalPx * DpiScale);
        }

        public static float Sf(float logicalPx)
        {
            return logicalPx * DpiScale;
        }

        public static Size SizeS(int w, int h)
        {
            return new Size(S(w), S(h));
        }

        public static Padding PadS(int all)
        {
            int v = S(all);
            return new Padding(v);
        }

        public static Padding PadS(int left, int top, int right, int bottom)
        {
            return new Padding(S(left), S(top), S(right), S(bottom));
        }

        public static int MeasureButtonWidth(string text, Font font, int horizontalPaddingLogical, int minLogicalWidth)
        {
            Size measured = System.Windows.Forms.TextRenderer.MeasureText(
                text ?? string.Empty,
                font ?? BodyFont,
                new Size(int.MaxValue, int.MaxValue),
                System.Windows.Forms.TextFormatFlags.SingleLine);
            return Math.Max(S(minLogicalWidth), measured.Width + S(horizontalPaddingLogical));
        }

        // Shared Font Scale
        private const string PrimaryFamily = "Microsoft YaHei UI";
        private const string MonoFamily = "Consolas";

        public static readonly Font TitleFont = new Font(PrimaryFamily, 15F, FontStyle.Bold);
        public static readonly Font SectionFont = new Font(PrimaryFamily, 9.5F, FontStyle.Bold);
        public static readonly Font BodyFont = new Font(PrimaryFamily, 9F, FontStyle.Regular);
        public static readonly Font BodyBoldFont = new Font(PrimaryFamily, 9F, FontStyle.Bold);
        public static readonly Font InputFont = new Font(PrimaryFamily, 9.25F, FontStyle.Regular);
        public static readonly Font CaptionFont = new Font(PrimaryFamily, 8.25F, FontStyle.Regular);
        public static readonly Font CaptionBoldFont = new Font(PrimaryFamily, 8.25F, FontStyle.Bold);
        public static readonly Font MonoFont = new Font(MonoFamily, 8.5F, FontStyle.Regular);

        public static Color GetToneForeground(SemanticTone tone)
        {
            switch (tone)
            {
                case SemanticTone.Accent: return Accent;
                case SemanticTone.Success: return Success;
                case SemanticTone.Warning: return Warning;
                case SemanticTone.Danger: return Danger;
                default: return TextSecondary;
            }
        }

        public static Color GetToneSoftBackground(SemanticTone tone)
        {
            switch (tone)
            {
                case SemanticTone.Accent: return AccentSoft;
                case SemanticTone.Success: return SuccessSoft;
                case SemanticTone.Warning: return WarningSoft;
                case SemanticTone.Danger: return DangerSoft;
                default: return SurfaceSecondary;
            }
        }

        public static Color GetToneDot(SemanticTone tone)
        {
            switch (tone)
            {
                case SemanticTone.Accent: return Accent;
                case SemanticTone.Success: return SuccessDot;
                case SemanticTone.Warning: return WarningDot;
                case SemanticTone.Danger: return DangerDot;
                default: return NeutralDot;
            }
        }

        public static void ConfigureGraphics(Graphics graphics)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public static GraphicsPath CreateRoundedRectangle(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float diameter = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
            if (diameter <= 0.5f)
            {
                path.AddRectangle(rect);
                return path;
            }
            RectangleF arc = new RectangleF(rect.X, rect.Y, diameter, diameter);
            path.AddArc(arc, 180, 90);
            arc.X = rect.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = rect.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = rect.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundedRectangle(Graphics graphics, RectangleF rect, float radius, Color color)
        {
            using (GraphicsPath path = CreateRoundedRectangle(rect, radius))
            using (SolidBrush brush = new SolidBrush(color))
            {
                graphics.FillPath(brush, path);
            }
        }

        public static void DrawRoundedRectangle(Graphics graphics, RectangleF rect, float radius, Color color, float width = 1f)
        {
            using (GraphicsPath path = CreateRoundedRectangle(rect, radius))
            using (Pen pen = new Pen(color, width))
            {
                graphics.DrawPath(pen, path);
            }
        }

        public static void EnableDpiAwareness()
        {
            DpiBootstrap.Enable();
            dpiScale = -1f;
        }

        public static void ApplyNativeWindowChrome(IntPtr handle)
        {
            if (handle == IntPtr.Zero)
            {
                return;
            }
            try
            {
                int captionColor = ColorTranslator.ToWin32(Canvas);
                int textColor = ColorTranslator.ToWin32(TextPrimary);
                int borderColor = ColorTranslator.ToWin32(CardBorder);
                DwmSetWindowAttribute(handle, 35, ref captionColor, sizeof(int)); // DWMWA_CAPTION_COLOR
                DwmSetWindowAttribute(handle, 36, ref textColor, sizeof(int));    // DWMWA_TEXT_COLOR
                DwmSetWindowAttribute(handle, 34, ref borderColor, sizeof(int));  // DWMWA_BORDER_COLOR
            }
            catch
            {
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    }
}
