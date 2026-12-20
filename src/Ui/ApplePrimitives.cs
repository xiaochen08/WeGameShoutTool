using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace WeGameShoutTool.Ui
{
    internal enum AppleButtonStyle
    {
        Primary,
        Tinted,
        Secondary,
        Plain,
        Success,
        Warning,
        Danger
    }

    internal static class AppleMotion
    {
        public static void AnimateOpacity(UIElement target, double to, double ms = 180)
        {
            DoubleAnimation anim = new DoubleAnimation(to, AppleDesignTokens.DurationFromMs(ms))
            {
                EasingFunction = AppleDesignTokens.EaseOut
            };
            target.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        public static void AnimateScale(ScaleTransform transform, double to, double ms = 120)
        {
            DoubleAnimation anim = new DoubleAnimation(to, AppleDesignTokens.DurationFromMs(ms))
            {
                EasingFunction = AppleDesignTokens.EaseOut
            };
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }

        public static void AnimateTranslateX(TranslateTransform transform, double to, double ms = 200)
        {
            DoubleAnimation anim = new DoubleAnimation(to, AppleDesignTokens.DurationFromMs(ms))
            {
                EasingFunction = AppleDesignTokens.EaseOutQuint
            };
            transform.BeginAnimation(TranslateTransform.XProperty, anim);
        }

        public static void AnimateTranslateY(TranslateTransform transform, double from, double to, double ms = 220)
        {
            transform.Y = from;
            DoubleAnimation anim = new DoubleAnimation(from, to, AppleDesignTokens.DurationFromMs(ms))
            {
                EasingFunction = AppleDesignTokens.EaseOutQuint
            };
            transform.BeginAnimation(TranslateTransform.YProperty, anim);
        }

        public static void AnimateColor(SolidColorBrush brush, Color to, double ms = 150)
        {
            if (brush == null || brush.IsFrozen)
            {
                return;
            }
            ColorAnimation anim = new ColorAnimation(to, AppleDesignTokens.DurationFromMs(ms))
            {
                EasingFunction = AppleDesignTokens.EaseOut
            };
            brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
        }

        public static void PlayViewEntrance(FrameworkElement element)
        {
            if (element == null)
            {
                return;
            }
            TranslateTransform tt = element.RenderTransform as TranslateTransform;
            if (tt == null)
            {
                tt = new TranslateTransform();
                element.RenderTransform = tt;
            }
            element.Opacity = 0;
            AnimateOpacity(element, 1, 210);
            AnimateTranslateY(tt, 10, 0, 240);
        }

        public static void PlayPulse(FrameworkElement element)
        {
            if (element == null)
            {
                return;
            }
            ScaleTransform st = element.RenderTransform as ScaleTransform;
            if (st == null)
            {
                st = new ScaleTransform(1, 1);
                element.RenderTransformOrigin = new Point(0.5, 0.5);
                element.RenderTransform = st;
            }
            DoubleAnimationUsingKeyFrames anim = new DoubleAnimationUsingKeyFrames();
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.03, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(95)), AppleDesignTokens.EaseOut));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)), AppleDesignTokens.EaseOut));
            st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }
    }

    /// <summary>
    /// 仿 SF Symbols 风格的 1.5px 几何线框矢量图标库。
    /// </summary>
    internal static class AppleIcons
    {
        public const string Chat = "M4,6.5 A2.5,2.5 0 0,1 6.5,4 L17.5,4 A2.5,2.5 0 0,1 20,6.5 L20,13.5 A2.5,2.5 0 0,1 17.5,16 L10,16 L6,19.5 L6,16 L6.5,16 A2.5,2.5 0 0,1 4,13.5 Z";
        public const string Library = "M4,5.5 A1.5,1.5 0 0,1 5.5,4 L11,4 A1.5,1.5 0 0,1 12.5,5.5 L12.5,18.5 A1.5,1.5 0 0,1 11,20 L5.5,20 A1.5,1.5 0 0,1 4,18.5 Z M15,4.5 L18.5,5.5 A1.5,1.5 0 0,1 19.6,7.3 L17,18.8 A1.5,1.5 0 0,1 15.2,19.9 L14,19.6";
        public const string Shield = "M12,3 L19,6 L19,11.5 C19,16.1 16,19.4 12,21 C8,19.4 5,16.1 5,11.5 L5,6 Z M9,12 L11.2,14.2 L15.5,9.8";
        public const string Terminal = "M4,6 A2,2 0 0,1 6,4 L18,4 A2,2 0 0,1 20,6 L20,18 A2,2 0 0,1 18,20 L6,20 A2,2 0 0,1 4,18 Z M7.5,9.5 L10.5,12 L7.5,14.5 M12,15 L16,15";
        public const string Search = "M10.5,4 A6.5,6.5 0 1,1 10.49,4 Z M15.5,15.5 L20,20";
        public const string Undo = "M9,7 L4,11 L9,15 M4,11 L14,11 C17.3,11 20,13.4 20,16.5";
        public const string Redo = "M15,7 L20,11 L15,15 M20,11 L10,11 C6.7,11 4,13.4 4,16.5";
        public const string Shuffle = "M4,7 L7.5,7 C9.5,7 11,8.5 12,10.5 C13,12.5 14.5,17 17,17 L20,17 M4,17 L7.5,17 C9,17 10,16 11,14.8 M13,9.2 C14,8 15,7 17,7 L20,7 M17.5,4.5 L20,7 L17.5,9.5 M17.5,14.5 L20,17 L17.5,19.5";
        public const string Dice = "M5,5 A2,2 0 0,1 7,3 L17,3 A2,2 0 0,1 19,5 L19,17 A2,2 0 0,1 17,19 L7,19 A2,2 0 0,1 5,17 Z M9,7.5 L9.01,7.5 M15,7.5 L15.01,7.5 M12,11 L12.01,11 M9,14.5 L9.01,14.5 M15,14.5 L15.01,14.5";
        public const string Copy = "M9,9 A2,2 0 0,1 11,7 L18,7 A2,2 0 0,1 20,9 L20,18 A2,2 0 0,1 18,20 L11,20 A2,2 0 0,1 9,18 Z M15,7 L15,6 A2,2 0 0,0 13,4 L6,4 A2,2 0 0,0 4,6 L4,15 A2,2 0 0,0 6,17 L9,17";
        public const string Trash = "M4,7 L20,7 M9,7 L9,5 A1,1 0 0,1 10,4 L14,4 A1,1 0 0,1 15,5 L15,7 M6.5,7 L7.5,19 A1.5,1.5 0 0,0 9,20.3 L15,20.3 A1.5,1.5 0 0,0 16.5,19 L17.5,7";
        public const string Import = "M12,4 L12,15 M8,11 L12,15 L16,11 M5,16 L5,18 A2,2 0 0,0 7,20 L17,20 A2,2 0 0,0 19,18 L19,16";
        public const string Export = "M12,15 L12,4 M8,8 L12,4 L16,8 M5,15 L5,18 A2,2 0 0,0 7,20 L17,20 A2,2 0 0,0 19,18 L19,15";
        public const string Sun = "M12,8 A4,4 0 1,1 11.99,8 Z M12,2.5 L12,4.5 M12,19.5 L12,21.5 M2.5,12 L4.5,12 M19.5,12 L21.5,12 M5.3,5.3 L6.7,6.7 M17.3,17.3 L18.7,18.7 M18.7,5.3 L17.3,6.7 M6.7,17.3 L5.3,18.7";
        public const string Moon = "M19,14.5 A7.5,7.5 0 1,1 9.5,5 A6,6 0 0,0 19,14.5 Z";
        public const string Refresh = "M19.5,12 A7.5,7.5 0 1,1 17,6.4 M19.5,4 L19.5,8 L15.5,8";
        public const string Check = "M5,12.5 L10,17.5 L19,7";
        public const string Alert = "M12,3.5 L21,19.5 L3,19.5 Z M12,10 L12,14 M12,16.8 L12.01,16.8";
        public const string Pause = "M8,6 L8,18 M16,6 L16,18";
        public const string Play = "M7,5 L19,12 L7,19 Z";
        public const string Folder = "M4,7 A2,2 0 0,1 6,5 L10,5 L12,7.5 L18,7.5 A2,2 0 0,1 20,9.5 L20,17 A2,2 0 0,1 18,19 L6,19 A2,2 0 0,1 4,17 Z";
        public const string Bolt = "M13,3 L5,13 L11.5,13 L10.5,21 L19,10.5 L12.5,10.5 Z";
        public const string External = "M14,4 L20,4 L20,10 M20,4 L11,13 M10,6 L6,6 A2,2 0 0,0 4,8 L4,18 A2,2 0 0,0 6,20 L16,20 A2,2 0 0,0 18,18 L18,14";
        public const string Lock = "M7,11 L7,8 A5,5 0 0,1 17,8 L17,11 M5.5,11 L18.5,11 A1.5,1.5 0 0,1 20,12.5 L20,18.5 A1.5,1.5 0 0,1 18.5,20 L5.5,20 A1.5,1.5 0 0,1 4,18.5 L4,12.5 A1.5,1.5 0 0,1 5.5,11 Z";
        public const string ChevronDown = "M6.5,9.5 L12,15 L17.5,9.5";
        public const string Sparkle = "M12,3 L13.8,9.2 L20,11 L13.8,12.8 L12,19 L10.2,12.8 L4,11 L10.2,9.2 Z";
        public const string Close = "M6,6 L18,18 M18,6 L6,18";

        public static UIElement Create(string pathData, double size, Brush stroke, double strokeThickness = 1.65)
        {
            Path path = new Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = stroke,
                StrokeThickness = strokeThickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Stretch = Stretch.Uniform,
                Width = size,
                Height = size,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false
            };
            return path;
        }
    }

    /// <summary>
    /// 苹果风格高质感按钮：支持 7 种语义变体、悬停渐变过渡、按压微缩放回弹、图标与可选徽标。
    /// </summary>
    internal sealed class AppleButton : Border
    {
        private AppleButtonStyle styleVariant;
        private readonly SolidColorBrush bgBrush;
        private readonly SolidColorBrush borderBrush;
        private readonly TextBlock label;
        private readonly StackPanel contentPanel;
        private readonly ScaleTransform scaleTransform;
        private readonly Border badgeBorder;
        private readonly TextBlock badgeText;
        private Path iconPath;
        private bool isEnabled = true;
        private bool isHovered;
        private bool isPressed;

        public event RoutedEventHandler Click;

        public string Text
        {
            get { return label.Text; }
            set
            {
                label.Text = value ?? string.Empty;
                label.Visibility = string.IsNullOrEmpty(label.Text) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        public AppleButtonStyle StyleVariant
        {
            get { return styleVariant; }
            set
            {
                styleVariant = value;
                ApplyVisualState(false);
            }
        }

        public bool IsButtonEnabled
        {
            get { return isEnabled; }
            set
            {
                if (isEnabled != value)
                {
                    isEnabled = value;
                    Cursor = value ? Cursors.Hand : Cursors.Arrow;
                    ApplyVisualState(true);
                }
            }
        }

        public AppleButton(string text = "", AppleButtonStyle variant = AppleButtonStyle.Secondary, string iconData = null, double height = 30)
        {
            styleVariant = variant;
            bgBrush = new SolidColorBrush(Colors.Transparent);
            borderBrush = new SolidColorBrush(Colors.Transparent);
            Background = bgBrush;
            BorderBrush = borderBrush;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(height / 2.0);
            Height = height;
            Padding = new Thickness(string.IsNullOrEmpty(text) ? 7 : 15, 0, string.IsNullOrEmpty(text) ? 7 : 15, 0);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            Focusable = true;
            FocusVisualStyle = null;

            scaleTransform = new ScaleTransform(1, 1);
            RenderTransformOrigin = new Point(0.5, 0.5);
            RenderTransform = scaleTransform;

            contentPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            if (!string.IsNullOrEmpty(iconData))
            {
                iconPath = new Path
                {
                    Data = Geometry.Parse(iconData),
                    StrokeThickness = 1.65,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Stretch = Stretch.Uniform,
                    Width = 13.5,
                    Height = 13.5,
                    Margin = string.IsNullOrEmpty(text) ? new Thickness(0) : new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                contentPanel.Children.Add(iconPath);
            }

            label = new TextBlock
            {
                Text = text ?? string.Empty,
                FontFamily = AppleDesignTokens.PrimaryFontFamily,
                FontSize = 12.5,
                FontWeight = variant == AppleButtonStyle.Primary ? FontWeights.Medium : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible
            };
            contentPanel.Children.Add(label);

            badgeText = new TextBlock
            {
                FontFamily = AppleDesignTokens.PrimaryFontFamily,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            badgeBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                MinWidth = 16,
                Height = 16,
                Padding = new Thickness(5, 0, 5, 0),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = AppleDesignTokens.WarningDotBrush,
                Visibility = Visibility.Collapsed,
                Child = badgeText
            };
            badgeText.HorizontalAlignment = HorizontalAlignment.Center;
            badgeText.VerticalAlignment = VerticalAlignment.Center;
            contentPanel.Children.Add(badgeBorder);

            Child = contentPanel;

            MouseEnter += delegate
            {
                isHovered = true;
                if (isEnabled) ApplyVisualState(true);
            };
            MouseLeave += delegate
            {
                isHovered = false;
                if (isPressed)
                {
                    isPressed = false;
                    AppleMotion.AnimateScale(scaleTransform, 1.0, 140);
                }
                if (isEnabled) ApplyVisualState(true);
            };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (!isEnabled) return;
                isPressed = true;
                CaptureMouse();
                AppleMotion.AnimateScale(scaleTransform, 0.965, 85);
                ApplyVisualState(true);
                e.Handled = true;
            };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!isPressed) return;
                isPressed = false;
                ReleaseMouseCapture();
                AppleMotion.AnimateScale(scaleTransform, 1.0, 140);
                ApplyVisualState(true);
                if (isEnabled && IsMouseOver && Click != null)
                {
                    Click(this, new RoutedEventArgs());
                }
                e.Handled = true;
            };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (isEnabled && (e.Key == Key.Enter || e.Key == Key.Space) && Click != null)
                {
                    AppleMotion.AnimateScale(scaleTransform, 0.965, 70);
                    Click(this, new RoutedEventArgs());
                    e.Handled = true;
                }
            };

            AppleDesignTokens.ThemeChanged += delegate { ApplyVisualState(false); };
            ApplyVisualState(false);
        }

        public void SetIcon(string pathData)
        {
            if (string.IsNullOrEmpty(pathData))
            {
                if (iconPath != null)
                {
                    contentPanel.Children.Remove(iconPath);
                    iconPath = null;
                }
                return;
            }
            if (iconPath == null)
            {
                iconPath = new Path
                {
                    StrokeThickness = 1.65,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Stretch = Stretch.Uniform,
                    Width = 13.5,
                    Height = 13.5,
                    Margin = string.IsNullOrEmpty(label.Text) ? new Thickness(0) : new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                contentPanel.Children.Insert(0, iconPath);
            }
            iconPath.Data = Geometry.Parse(pathData);
            ApplyVisualState(false);
        }

        public void SetBadge(string text, SolidColorBrush brush = null)
        {
            if (string.IsNullOrEmpty(text))
            {
                badgeBorder.Visibility = Visibility.Collapsed;
            }
            else
            {
                badgeText.Text = text;
                if (brush != null) badgeBorder.Background = brush;
                badgeBorder.Visibility = Visibility.Visible;
            }
        }

        public void SetFontSize(double size, FontWeight? weight = null)
        {
            label.FontSize = size;
            if (weight.HasValue)
            {
                label.FontWeight = weight.Value;
            }
        }

        private void ApplyVisualState(bool animate)
        {
            Color fill;
            Color stroke;
            Color fg;

            if (!isEnabled)
            {
                fill = styleVariant == AppleButtonStyle.Plain ? Colors.Transparent : AppleDesignTokens.SurfaceSecondaryColor;
                stroke = styleVariant == AppleButtonStyle.Plain ? Colors.Transparent : AppleDesignTokens.HairlineColor;
                fg = AppleDesignTokens.TextMutedColor;
            }
            else
            {
                switch (styleVariant)
                {
                    case AppleButtonStyle.Primary:
                        fill = isPressed ? AppleDesignTokens.AccentPressedColor : (isHovered ? AppleDesignTokens.AccentHoverColor : AppleDesignTokens.AccentColor);
                        stroke = Colors.Transparent;
                        fg = Colors.White;
                        break;
                    case AppleButtonStyle.Tinted:
                        fill = isPressed ? Color.FromArgb(72, AppleDesignTokens.AccentColor.R, AppleDesignTokens.AccentColor.G, AppleDesignTokens.AccentColor.B)
                            : (isHovered ? Color.FromArgb(50, AppleDesignTokens.AccentColor.R, AppleDesignTokens.AccentColor.G, AppleDesignTokens.AccentColor.B)
                            : AppleDesignTokens.AccentSoftColor);
                        stroke = AppleDesignTokens.AccentBorderColor;
                        fg = AppleDesignTokens.AccentColor;
                        break;
                    case AppleButtonStyle.Success:
                        fill = isPressed ? Color.FromArgb(76, AppleDesignTokens.SuccessDotColor.R, AppleDesignTokens.SuccessDotColor.G, AppleDesignTokens.SuccessDotColor.B)
                            : (isHovered ? Color.FromArgb(54, AppleDesignTokens.SuccessDotColor.R, AppleDesignTokens.SuccessDotColor.G, AppleDesignTokens.SuccessDotColor.B)
                            : AppleDesignTokens.SuccessSoftColor);
                        stroke = AppleDesignTokens.SuccessBorderColor;
                        fg = AppleDesignTokens.SuccessColor;
                        break;
                    case AppleButtonStyle.Warning:
                        fill = isPressed ? Color.FromArgb(76, AppleDesignTokens.WarningDotColor.R, AppleDesignTokens.WarningDotColor.G, AppleDesignTokens.WarningDotColor.B)
                            : (isHovered ? Color.FromArgb(54, AppleDesignTokens.WarningDotColor.R, AppleDesignTokens.WarningDotColor.G, AppleDesignTokens.WarningDotColor.B)
                            : AppleDesignTokens.WarningSoftColor);
                        stroke = AppleDesignTokens.WarningBorderColor;
                        fg = AppleDesignTokens.WarningColor;
                        break;
                    case AppleButtonStyle.Danger:
                        fill = isPressed ? Color.FromArgb(76, AppleDesignTokens.DangerDotColor.R, AppleDesignTokens.DangerDotColor.G, AppleDesignTokens.DangerDotColor.B)
                            : (isHovered ? Color.FromArgb(54, AppleDesignTokens.DangerDotColor.R, AppleDesignTokens.DangerDotColor.G, AppleDesignTokens.DangerDotColor.B)
                            : AppleDesignTokens.DangerSoftColor);
                        stroke = AppleDesignTokens.DangerBorderColor;
                        fg = AppleDesignTokens.DangerColor;
                        break;
                    case AppleButtonStyle.Plain:
                        fill = isPressed ? AppleDesignTokens.SurfacePressedColor
                            : (isHovered ? AppleDesignTokens.NavHoverFillColor : Colors.Transparent);
                        stroke = Colors.Transparent;
                        fg = isHovered ? AppleDesignTokens.TextPrimaryColor : AppleDesignTokens.TextSecondaryColor;
                        break;
                    default: // Secondary
                        fill = isPressed ? AppleDesignTokens.SurfacePressedColor
                            : (isHovered ? AppleDesignTokens.SurfaceHoverColor : AppleDesignTokens.SurfaceSecondaryColor);
                        stroke = AppleDesignTokens.ControlBorderColor;
                        fg = AppleDesignTokens.TextPrimaryColor;
                        break;
                }
            }

            if (animate)
            {
                AppleMotion.AnimateColor(bgBrush, fill, 130);
                AppleMotion.AnimateColor(borderBrush, stroke, 130);
            }
            else
            {
                bgBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                borderBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                bgBrush.Color = fill;
                borderBrush.Color = stroke;
            }

            SolidColorBrush fgBrush = new SolidColorBrush(fg);
            fgBrush.Freeze();
            label.Foreground = fgBrush;
            if (iconPath != null)
            {
                iconPath.Stroke = fgBrush;
            }
            if (styleVariant == AppleButtonStyle.Primary)
            {
                label.FontWeight = FontWeights.Medium;
            }
        }
    }

    /// <summary>
    /// 正常、精致的 Windows 11 原生风格右上角三联窗口控制按钮（最小化 / 最大化还原 / 关闭）。
    /// </summary>
    internal sealed class AppleWindowCaptionButtons : StackPanel
    {
        private readonly Window hostWindow;
        private readonly Path maxGlyph;
        private readonly List<Path> normalGlyphs = new List<Path>();
        private readonly List<Border> normalButtons = new List<Border>();
        private Path closeGlyph;

        public AppleWindowCaptionButtons(Window window)
        {
            hostWindow = window;
            Orientation = Orientation.Horizontal;
            VerticalAlignment = VerticalAlignment.Stretch;
            Background = Brushes.Transparent;

            Border minBtn = CreateCaptionButton("M0,5 L10,5", false, delegate { window.WindowState = WindowState.Minimized; }, "最小化", out _);
            Border maxBtn = CreateCaptionButton("M0.5,0.5 L9.5,0.5 L9.5,9.5 L0.5,9.5 Z", false, delegate
            {
                window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            }, "最大化 / 还原", out maxGlyph);
            Border closeBtn = CreateCaptionButton("M0.5,0.5 L9.5,9.5 M9.5,0.5 L0.5,9.5", true, delegate { window.Close(); }, "关闭", out closeGlyph);

            Children.Add(minBtn);
            Children.Add(maxBtn);
            Children.Add(closeBtn);

            window.StateChanged += delegate { UpdateMaximizeGlyph(); };
            AppleDesignTokens.ThemeChanged += delegate { ApplyTheme(); };
            ApplyTheme();
        }

        private void UpdateMaximizeGlyph()
        {
            if (maxGlyph == null) return;
            maxGlyph.Data = hostWindow.WindowState == WindowState.Maximized
                ? Geometry.Parse("M2.2,2.2 L2.2,0.5 L9.5,0.5 L9.5,7.8 L7.8,7.8 M0.5,2.5 L7.5,2.5 L7.5,9.5 L0.5,9.5 Z")
                : Geometry.Parse("M0.5,0.5 L9.5,0.5 L9.5,9.5 L0.5,9.5 Z");
        }

        private void ApplyTheme()
        {
            Brush fg = AppleDesignTokens.TextPrimaryBrush;
            foreach (Path p in normalGlyphs) p.Stroke = fg;
            if (closeGlyph != null) closeGlyph.Stroke = fg;
            foreach (Border b in normalButtons) b.Background = Brushes.Transparent;
        }

        private Border CreateCaptionButton(string pathData, bool isClose, Action onClick, string tip, out Path glyphOut)
        {
            Path glyph = new Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = AppleDesignTokens.TextPrimaryBrush,
                StrokeThickness = 1.05,
                Width = 10,
                Height = 10,
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };
            glyphOut = glyph;

            Border btn = new Border
            {
                Width = 46,
                Height = AppleDesignTokens.TopNavHeight,
                Background = Brushes.Transparent,
                Cursor = Cursors.Arrow,
                ToolTip = tip,
                Child = glyph
            };

            if (!isClose)
            {
                normalGlyphs.Add(glyph);
                normalButtons.Add(btn);
            }

            btn.MouseEnter += delegate
            {
                if (isClose)
                {
                    btn.Background = new SolidColorBrush(Color.FromRgb(232, 17, 35));
                    glyph.Stroke = Brushes.White;
                }
                else
                {
                    btn.Background = AppleDesignTokens.NavHoverFillBrush;
                }
            };
            btn.MouseLeave += delegate
            {
                btn.Background = Brushes.Transparent;
                if (isClose)
                {
                    glyph.Stroke = AppleDesignTokens.TextPrimaryBrush;
                }
            };
            btn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (isClose)
                {
                    btn.Background = new SolidColorBrush(Color.FromRgb(198, 15, 30));
                }
                else
                {
                    btn.Background = AppleDesignTokens.SurfacePressedBrush;
                }
                e.Handled = true;
            };
            btn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                onClick();
                e.Handled = true;
            };
            return btn;
        }
    }

    /// <summary>
    /// 带呼吸光环动画的语义状态点。
    /// </summary>
    internal sealed class AppleStatusDot : Grid
    {
        private readonly Ellipse core;
        private readonly Ellipse halo;
        private readonly Storyboard pulseBoard;
        private bool isPulsing;

        public AppleStatusDot(double size = 7.5)
        {
            Width = size;
            Height = size;
            VerticalAlignment = VerticalAlignment.Center;

            halo = new Ellipse
            {
                Fill = AppleDesignTokens.NeutralDotBrush,
                Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1, 1)
            };
            core = new Ellipse
            {
                Fill = AppleDesignTokens.NeutralDotBrush
            };
            Children.Add(halo);
            Children.Add(core);

            pulseBoard = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
            DoubleAnimation sx = new DoubleAnimation(1.0, 2.5, AppleDesignTokens.DurationFromMs(1500))
            {
                EasingFunction = AppleDesignTokens.EaseOut
            };
            Storyboard.SetTarget(sx, halo);
            Storyboard.SetTargetProperty(sx, new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleX)"));
            DoubleAnimation sy = new DoubleAnimation(1.0, 2.5, AppleDesignTokens.DurationFromMs(1500))
            {
                EasingFunction = AppleDesignTokens.EaseOut
            };
            Storyboard.SetTarget(sy, halo);
            Storyboard.SetTargetProperty(sy, new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleY)"));
            DoubleAnimation op = new DoubleAnimation(0.45, 0.0, AppleDesignTokens.DurationFromMs(1500))
            {
                EasingFunction = AppleDesignTokens.EaseOut
            };
            Storyboard.SetTarget(op, halo);
            Storyboard.SetTargetProperty(op, new PropertyPath(UIElement.OpacityProperty));
            pulseBoard.Children.Add(sx);
            pulseBoard.Children.Add(sy);
            pulseBoard.Children.Add(op);
        }

        public void SetTone(SemanticTone tone, bool pulse = false)
        {
            Brush brush = AppleDesignTokens.GetToneDot(tone);
            core.Fill = brush;
            halo.Fill = brush;
            if (pulse && !isPulsing)
            {
                isPulsing = true;
                pulseBoard.Begin(this, true);
            }
            else if (!pulse && isPulsing)
            {
                isPulsing = false;
                pulseBoard.Stop(this);
                halo.Opacity = 0;
            }
        }
    }

    /// <summary>
    /// 苹果风格语义胶囊徽标，支持点击联动（如安全校验失败直接跳到对应行）。
    /// </summary>
    internal sealed class AppleStatusPill : Border
    {
        private readonly AppleStatusDot dot;
        private readonly TextBlock textBlock;
        private SemanticTone currentTone = SemanticTone.Neutral;
        private bool currentPulse;

        public event RoutedEventHandler Click;

        public AppleStatusPill(bool showDot = true, double fontSize = 11.5)
        {
            CornerRadius = new CornerRadius(12);
            Height = 24;
            Padding = new Thickness(showDot ? 9 : 11, 0, 11, 0);
            BorderThickness = new Thickness(1);
            VerticalAlignment = VerticalAlignment.Center;
            SnapsToDevicePixels = true;

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            dot = new AppleStatusDot(6.5) { Margin = new Thickness(0, 0, 6, 0), Visibility = showDot ? Visibility.Visible : Visibility.Collapsed };
            textBlock = new TextBlock
            {
                FontFamily = AppleDesignTokens.PrimaryFontFamily,
                FontSize = fontSize,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            row.Children.Add(dot);
            row.Children.Add(textBlock);
            Child = row;

            MouseLeftButtonUp += delegate
            {
                if (Click != null) Click(this, new RoutedEventArgs());
            };
            AppleDesignTokens.ThemeChanged += delegate { ApplyTone(); };
            ApplyTone();
        }

        public void MakeClickable(bool clickable)
        {
            Cursor = clickable ? Cursors.Hand : Cursors.Arrow;
        }

        public void SetState(string text, SemanticTone tone, bool pulse = false)
        {
            textBlock.Text = text ?? string.Empty;
            currentTone = tone;
            currentPulse = pulse;
            ApplyTone();
        }

        private void ApplyTone()
        {
            Background = AppleDesignTokens.GetToneSoftBackground(currentTone);
            BorderBrush = AppleDesignTokens.GetToneBorder(currentTone);
            textBlock.Foreground = AppleDesignTokens.GetToneForeground(currentTone);
            dot.SetTone(currentTone, currentPulse);
        }
    }

    /// <summary>
    /// 真正的 macOS 分段控制器：白色/深灰浮起药丸滑块随切换平滑滑动，支持键盘左右方向键。
    /// </summary>
    internal sealed class AppleSegmentedControl : Border
    {
        private readonly string[] items;
        private readonly Grid innerGrid;
        private readonly Border thumb;
        private readonly TranslateTransform thumbTranslate;
        private readonly List<TextBlock> labels = new List<TextBlock>();
        private int selectedIndex;
        private bool suppressEvent;

        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                int clamped = Math.Max(0, Math.Min(items.Length - 1, value));
                if (selectedIndex != clamped)
                {
                    selectedIndex = clamped;
                    UpdateThumbPosition(true);
                    UpdateLabelColors();
                    if (!suppressEvent && SelectedIndexChanged != null)
                    {
                        SelectedIndexChanged(this, EventArgs.Empty);
                    }
                }
            }
        }

        public void SetSelectedIndexSilently(int index)
        {
            suppressEvent = true;
            SelectedIndex = index;
            suppressEvent = false;
        }

        public AppleSegmentedControl(string[] options, double height = 28, double fontSize = 12)
        {
            items = options ?? new string[] { "选项" };
            CornerRadius = new CornerRadius(7.5);
            Padding = new Thickness(2.5);
            Height = height;
            SnapsToDevicePixels = true;
            Cursor = Cursors.Hand;
            Focusable = true;
            FocusVisualStyle = null;

            innerGrid = new Grid();
            for (int i = 0; i < items.Length; i++)
            {
                innerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            thumbTranslate = new TranslateTransform();
            thumb = new Border
            {
                CornerRadius = new CornerRadius(5.5),
                BorderThickness = new Thickness(0.5),
                HorizontalAlignment = HorizontalAlignment.Left,
                RenderTransform = thumbTranslate,
                Effect = AppleDesignTokens.CreatePillShadow()
            };
            Grid.SetColumnSpan(thumb, items.Length);
            innerGrid.Children.Add(thumb);

            for (int i = 0; i < items.Length; i++)
            {
                int captureIndex = i;
                TextBlock tb = new TextBlock
                {
                    Text = items[i],
                    FontFamily = AppleDesignTokens.PrimaryFontFamily,
                    FontSize = fontSize,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Border hit = new Border
                {
                    Background = Brushes.Transparent,
                    Child = tb
                };
                hit.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    Focus();
                    SelectedIndex = captureIndex;
                    e.Handled = true;
                };
                Grid.SetColumn(hit, i);
                labels.Add(tb);
                innerGrid.Children.Add(hit);
            }

            Child = innerGrid;
            SizeChanged += delegate { UpdateThumbPosition(false); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Left) { SelectedIndex = selectedIndex - 1; e.Handled = true; }
                else if (e.Key == Key.Right) { SelectedIndex = selectedIndex + 1; e.Handled = true; }
                else if (e.Key == Key.Space || e.Key == Key.Enter) { SelectedIndex = (selectedIndex + 1) % items.Length; e.Handled = true; }
            };
            AppleDesignTokens.ThemeChanged += delegate { ApplyTheme(); };
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            Background = AppleDesignTokens.SegmentedTrackBrush;
            thumb.Background = AppleDesignTokens.SegmentedPillBrush;
            thumb.BorderBrush = AppleDesignTokens.BorderBrush;
            thumb.Effect = AppleDesignTokens.CreatePillShadow();
            UpdateLabelColors();
        }

        private void UpdateThumbPosition(bool animate)
        {
            double width = innerGrid.ActualWidth;
            if (width <= 0 || items.Length <= 0)
            {
                return;
            }
            double segmentWidth = width / items.Length;
            thumb.Width = Math.Max(0, segmentWidth);
            double targetX = segmentWidth * selectedIndex;
            if (animate)
            {
                AppleMotion.AnimateTranslateX(thumbTranslate, targetX, 200);
            }
            else
            {
                thumbTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                thumbTranslate.X = targetX;
            }
        }

        private void UpdateLabelColors()
        {
            for (int i = 0; i < labels.Count; i++)
            {
                bool active = i == selectedIndex;
                if (items.Length == 2 && items[1] == "所有人" && active && i == 1)
                {
                    labels[i].Foreground = AppleDesignTokens.AccentBrush;
                }
                else
                {
                    labels[i].Foreground = active ? AppleDesignTokens.TextPrimaryBrush : AppleDesignTokens.TextSecondaryBrush;
                }
                labels[i].FontWeight = active ? FontWeights.Medium : FontWeights.Normal;
            }
        }
    }

    /// <summary>
    /// 自定义矢量苹果风下拉选择框 + 带柔和阴影的 Popup 列表。
    /// </summary>
    internal sealed class AppleSelect : Border
    {
        private readonly TextBlock valueLabel;
        private readonly Path chevron;
        private readonly RotateTransform chevronRotate;
        private readonly Popup popup;
        private readonly StackPanel listPanel;
        private readonly List<string> items = new List<string>();
        private int selectedIndex = -1;
        private bool isEnabled = true;

        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                int next = items.Count == 0 ? -1 : Math.Max(0, Math.Min(items.Count - 1, value));
                if (selectedIndex != next)
                {
                    selectedIndex = next;
                    valueLabel.Text = selectedIndex >= 0 ? items[selectedIndex] : string.Empty;
                    if (SelectedIndexChanged != null)
                    {
                        SelectedIndexChanged(this, EventArgs.Empty);
                    }
                }
                else if (selectedIndex >= 0)
                {
                    valueLabel.Text = items[selectedIndex];
                }
            }
        }

        public bool IsSelectEnabled
        {
            get { return isEnabled; }
            set
            {
                isEnabled = value;
                Opacity = value ? 1.0 : 0.52;
                Cursor = value ? Cursors.Hand : Cursors.Arrow;
            }
        }

        public AppleSelect(double height = 30)
        {
            Height = height;
            CornerRadius = new CornerRadius(AppleDesignTokens.RadiusControl);
            BorderThickness = new Thickness(1);
            Padding = new Thickness(10, 0, 8, 0);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            valueLabel = new TextBlock
            {
                FontFamily = AppleDesignTokens.PrimaryFontFamily,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(valueLabel, 0);
            row.Children.Add(valueLabel);

            chevronRotate = new RotateTransform(0);
            chevron = new Path
            {
                Data = Geometry.Parse(AppleIcons.ChevronDown),
                StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 11,
                Height = 11,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = chevronRotate
            };
            Grid.SetColumn(chevron, 1);
            row.Children.Add(chevron);
            Child = row;

            listPanel = new StackPanel();
            Border popupCard = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4),
                Margin = new Thickness(8, 4, 8, 12),
                Effect = AppleDesignTokens.CreateFloatingShadow(),
                Child = new ScrollViewer
                {
                    MaxHeight = 280,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = listPanel
                }
            };

            popup = new Popup
            {
                PlacementTarget = this,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.Fade,
                Child = popupCard
            };
            popup.Opened += delegate
            {
                popupCard.Background = AppleDesignTokens.SurfaceElevatedBrush;
                popupCard.BorderBrush = AppleDesignTokens.BorderBrush;
                popupCard.MinWidth = Math.Max(140, ActualWidth);
                chevronRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(180, AppleDesignTokens.DurationFast) { EasingFunction = AppleDesignTokens.EaseOut });
                RebuildMenu();
            };
            popup.Closed += delegate
            {
                chevronRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, AppleDesignTokens.DurationFast) { EasingFunction = AppleDesignTokens.EaseOut });
            };

            MouseLeftButtonUp += delegate
            {
                if (!isEnabled || items.Count == 0) return;
                popup.IsOpen = !popup.IsOpen;
            };
            MouseEnter += delegate { if (isEnabled) Background = AppleDesignTokens.SurfaceHoverBrush; };
            MouseLeave += delegate { if (isEnabled) Background = AppleDesignTokens.SurfaceSecondaryBrush; };

            AppleDesignTokens.ThemeChanged += delegate { ApplyTheme(); };
            ApplyTheme();
        }

        public void SetItems(IEnumerable<string> newItems, int defaultIndex = 0)
        {
            items.Clear();
            if (newItems != null) items.AddRange(newItems);
            selectedIndex = items.Count == 0 ? -1 : Math.Max(0, Math.Min(items.Count - 1, defaultIndex));
            valueLabel.Text = selectedIndex >= 0 ? items[selectedIndex] : string.Empty;
        }

        private void RebuildMenu()
        {
            listPanel.Children.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                int idx = i;
                bool active = idx == selectedIndex;
                Border row = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(9, 6, 9, 6),
                    Cursor = Cursors.Hand,
                    Background = active ? AppleDesignTokens.AccentSoftBrush : Brushes.Transparent
                };
                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock tb = new TextBlock
                {
                    Text = items[i],
                    FontFamily = AppleDesignTokens.PrimaryFontFamily,
                    FontSize = 12.5,
                    FontWeight = active ? FontWeights.Medium : FontWeights.Normal,
                    Foreground = active ? AppleDesignTokens.AccentBrush : AppleDesignTokens.TextPrimaryBrush
                };
                g.Children.Add(tb);

                if (active)
                {
                    UIElement check = AppleIcons.Create(AppleIcons.Check, 12, AppleDesignTokens.AccentBrush, 2.0);
                    Grid.SetColumn(check, 1);
                    g.Children.Add(check);
                }

                row.Child = g;
                row.MouseEnter += delegate { if (idx != selectedIndex) row.Background = AppleDesignTokens.NavHoverFillBrush; };
                row.MouseLeave += delegate { if (idx != selectedIndex) row.Background = Brushes.Transparent; };
                row.MouseLeftButtonUp += delegate
                {
                    popup.IsOpen = false;
                    SelectedIndex = idx;
                };
                listPanel.Children.Add(row);
            }
        }

        private void ApplyTheme()
        {
            Background = AppleDesignTokens.SurfaceSecondaryBrush;
            BorderBrush = AppleDesignTokens.ControlBorderBrush;
            valueLabel.Foreground = AppleDesignTokens.TextPrimaryBrush;
            chevron.Stroke = AppleDesignTokens.TextSecondaryBrush;
        }
    }

    /// <summary>
    /// 平滑动画胶囊进度条。
    /// </summary>
    internal sealed class AppleProgressBar : Border
    {
        private readonly Border fill;
        private double progress; // 0..100

        public double Value
        {
            get { return progress; }
            set
            {
                double clamped = Math.Max(0, Math.Min(100, value));
                progress = clamped;
                UpdateBar(true);
            }
        }

        public AppleProgressBar(double height = 7)
        {
            Height = height;
            CornerRadius = new CornerRadius(height / 2.0);
            ClipToBounds = true;

            fill = new Border
            {
                CornerRadius = new CornerRadius(height / 2.0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 0
            };
            Child = fill;

            SizeChanged += delegate { UpdateBar(false); };
            AppleDesignTokens.ThemeChanged += delegate { ApplyTheme(); };
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            Background = AppleDesignTokens.HairlineBrush;
            fill.Background = progress >= 100 ? AppleDesignTokens.SuccessDotBrush : AppleDesignTokens.AccentBrush;
        }

        private void UpdateBar(bool animate)
        {
            double targetWidth = ActualWidth * (progress / 100.0);
            fill.Background = progress >= 100 ? AppleDesignTokens.SuccessDotBrush : AppleDesignTokens.AccentBrush;
            if (animate)
            {
                DoubleAnimation anim = new DoubleAnimation(targetWidth, AppleDesignTokens.DurationFromMs(260))
                {
                    EasingFunction = AppleDesignTokens.EaseOutQuint
                };
                fill.BeginAnimation(WidthProperty, anim);
            }
            else
            {
                fill.BeginAnimation(WidthProperty, null);
                fill.Width = targetWidth;
            }
        }
    }

    /// <summary>
    /// macOS Inset Grouped 卡片容器。
    /// </summary>
    internal sealed class AppleCard : Border
    {
        public bool ShowShadow { get; set; }

        public AppleCard(bool shadow = true, double radius = AppleDesignTokens.RadiusCard)
        {
            ShowShadow = shadow;
            CornerRadius = new CornerRadius(radius);
            BorderThickness = new Thickness(1);
            SnapsToDevicePixels = true;
            AppleDesignTokens.ThemeChanged += delegate { ApplyTheme(); };
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            Background = AppleDesignTokens.SurfaceBrush;
            // Keep ultra-subtle hairline on Apple.com cards
            BorderBrush = AppleDesignTokens.CurrentMode == AppleThemeMode.Dark
                ? AppleDesignTokens.BorderBrush
                : new SolidColorBrush(Color.FromArgb(10, 0, 0, 0));
            Effect = ShowShadow ? AppleDesignTokens.CreateCardShadow() : null;
        }
    }

    /// <summary>
    /// 苹果风格极细 Overlay 滚动条模板工厂。
    /// </summary>
    internal static class AppleScrollStyle
    {
        public static ScrollViewer Wrap(UIElement content, ScrollBarVisibility vertical = ScrollBarVisibility.Auto)
        {
            ScrollViewer sv = new ScrollViewer
            {
                Content = content,
                VerticalScrollBarVisibility = vertical,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CanContentScroll = false,
                PanningMode = PanningMode.VerticalOnly
            };
            sv.Resources.Add(typeof(ScrollBar), CreateThinScrollBarStyle());
            return sv;
        }

        public static Style CreateThinScrollBarStyle()
        {
            Style thumbStyle = new Style(typeof(Thumb));
            ControlTemplate thumbTemplate = new ControlTemplate(typeof(Thumb));
            FrameworkElementFactory rect = new FrameworkElementFactory(typeof(Border));
            rect.Name = "ThumbBorder";
            rect.SetValue(Border.CornerRadiusProperty, new CornerRadius(3.5));
            rect.SetValue(Border.BackgroundProperty, new DynamicResourceExtension("ScrollThumbBrush"));
            rect.SetValue(FrameworkElement.MarginProperty, new Thickness(2));
            thumbTemplate.VisualTree = rect;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("ScrollThumbHoverBrush"), "ThumbBorder"));
            thumbTemplate.Triggers.Add(hover);

            thumbStyle.Setters.Add(new Setter(Control.TemplateProperty, thumbTemplate));

            Style style = new Style(typeof(ScrollBar));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 9.0));
            style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 9.0));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));

            ControlTemplate barTemplate = System.Windows.Markup.XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>"
                + "<Track x:Name='PART_Track' IsDirectionReversed='true'>"
                + "<Track.Thumb><Thumb Margin='2,0,2,0'>"
                + "<Thumb.Template><ControlTemplate TargetType='Thumb'>"
                + "<Border x:Name='T' CornerRadius='3.5' Background='{DynamicResource ScrollThumbBrush}'/>"
                + "<ControlTemplate.Triggers>"
                + "<Trigger Property='IsMouseOver' Value='True'>"
                + "<Setter TargetName='T' Property='Background' Value='{DynamicResource ScrollThumbHoverBrush}'/>"
                + "</Trigger>"
                + "</ControlTemplate.Triggers>"
                + "</ControlTemplate></Thumb.Template>"
                + "</Thumb></Track.Thumb>"
                + "</Track></ControlTemplate>") as ControlTemplate;

            style.Setters.Add(new Setter(Control.TemplateProperty, barTemplate));
            return style;
        }
    }

    /// <summary>
    /// 右上/底部悬浮 Toast 通知容器：丝滑上浮淡入、自动消失、支持点击关闭。
    /// </summary>
    internal sealed class AppleToastHost : StackPanel
    {
        public AppleToastHost()
        {
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Bottom;
            Margin = new Thickness(0, 0, 0, 78);
            IsHitTestVisible = true;
        }

        public void Show(string message, SemanticTone tone = SemanticTone.Success, double durationMs = 2600)
        {
            // Keep max 2 visible toasts for calm UI
            while (Children.Count >= 2)
            {
                Children.RemoveAt(0);
            }

            TranslateTransform tt = new TranslateTransform(0, 14);
            Border pill = new Border
            {
                CornerRadius = new CornerRadius(17),
                Height = 34,
                Background = AppleDesignTokens.SurfaceElevatedBrush,
                BorderBrush = AppleDesignTokens.GetToneBorder(tone),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(15, 0, 15, 0),
                Margin = new Thickness(0, 6, 0, 0),
                Opacity = 0,
                RenderTransform = tt,
                Effect = AppleDesignTokens.CreateFloatingShadow(),
                Cursor = Cursors.Hand
            };

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            AppleStatusDot dot = new AppleStatusDot(7) { Margin = new Thickness(0, 0, 8, 0) };
            dot.SetTone(tone, false);
            TextBlock tb = new TextBlock
            {
                Text = message,
                FontFamily = AppleDesignTokens.PrimaryFontFamily,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = AppleDesignTokens.TextPrimaryBrush,
                MaxWidth = 520,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            row.Children.Add(dot);
            row.Children.Add(tb);
            pill.Child = row;

            Children.Add(pill);
            AppleMotion.AnimateOpacity(pill, 1, 180);
            AppleMotion.AnimateTranslateY(tt, 14, 0, 220);

            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(durationMs) };
            Action dismiss = delegate
            {
                timer.Stop();
                DoubleAnimation fade = new DoubleAnimation(0, AppleDesignTokens.DurationFromMs(180)) { EasingFunction = AppleDesignTokens.EaseOut };
                fade.Completed += delegate { Children.Remove(pill); };
                pill.BeginAnimation(OpacityProperty, fade);
                AppleMotion.AnimateTranslateY(tt, 0, 8, 180);
            };
            timer.Tick += delegate { dismiss(); };
            pill.MouseLeftButtonUp += delegate { dismiss(); };
            timer.Start();
        }
    }

    /// <summary>
    /// macOS 居中模态 Sheet 弹窗（带磨砂半透明遮罩 + scale(0.95→1) 入场动画），全面替代原生 Win32 MessageBox。
    /// </summary>
    internal sealed class AppleSheetOverlay : Grid
    {
        private readonly Border scrim;
        private readonly Border card;
        private readonly ScaleTransform cardScale;
        private readonly TextBlock titleBlock;
        private readonly TextBlock bodyBlock;
        private readonly StackPanel buttonBar;
        private readonly Border iconBadge;
        private Action<bool> currentCallback;

        public bool IsOpen { get; private set; }

        public AppleSheetOverlay()
        {
            Visibility = Visibility.Collapsed;
            Panel.SetZIndex(this, 100);

            scrim = new Border
            {
                Background = AppleDesignTokens.OverlayScrimBrush,
                Opacity = 0
            };
            scrim.MouseLeftButtonUp += delegate
            {
                // Click outside behaves like cancel only for non-critical confirm dialogs
                Close(false);
            };
            Children.Add(scrim);

            cardScale = new ScaleTransform(0.95, 0.95);
            card = new Border
            {
                Width = 440,
                MaxWidth = 520,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(24, 22, 24, 20),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = cardScale,
                Opacity = 0,
                Effect = AppleDesignTokens.CreateFloatingShadow()
            };

            StackPanel stack = new StackPanel();
            StackPanel header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };

            iconBadge = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            titleBlock = new TextBlock
            {
                FontFamily = AppleDesignTokens.DisplayFontFamily,
                FontSize = 15.5,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            header.Children.Add(iconBadge);
            header.Children.Add(titleBlock);
            stack.Children.Add(header);

            ScrollViewer bodyScroll = AppleScrollStyle.Wrap(new Border(), ScrollBarVisibility.Auto);
            bodyScroll.MaxHeight = 260;
            bodyBlock = new TextBlock
            {
                FontFamily = AppleDesignTokens.PrimaryFontFamily,
                FontSize = 13,
                LineHeight = 20,
                TextWrapping = TextWrapping.Wrap
            };
            bodyScroll.Content = bodyBlock;
            stack.Children.Add(bodyScroll);

            buttonBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 20, 0, 0)
            };
            stack.Children.Add(buttonBar);
            card.Child = stack;
            Children.Add(card);
        }

        public void ShowInfo(string title, string message, SemanticTone tone = SemanticTone.Accent, string confirmText = "知道了")
        {
            ShowInternal(title, message, tone, confirmText, null, null);
        }

        public void ShowConfirm(string title, string message, SemanticTone tone, string confirmText, string cancelText, Action<bool> onResult)
        {
            ShowInternal(title, message, tone, confirmText, cancelText, onResult);
        }

        private void ShowInternal(string title, string message, SemanticTone tone, string confirmText, string cancelText, Action<bool> onResult)
        {
            currentCallback = onResult;
            scrim.Background = AppleDesignTokens.OverlayScrimBrush;
            card.Background = AppleDesignTokens.SurfaceElevatedBrush;
            card.BorderBrush = AppleDesignTokens.BorderBrush;
            card.Effect = AppleDesignTokens.CreateFloatingShadow();

            iconBadge.Background = AppleDesignTokens.GetToneSoftBackground(tone);
            string iconPath = tone == SemanticTone.Success ? AppleIcons.Check
                : (tone == SemanticTone.Danger || tone == SemanticTone.Warning ? AppleIcons.Alert : AppleIcons.Sparkle);
            iconBadge.Child = AppleIcons.Create(iconPath, 15, AppleDesignTokens.GetToneForeground(tone), 1.9);

            titleBlock.Text = title ?? string.Empty;
            titleBlock.Foreground = AppleDesignTokens.TextPrimaryBrush;
            bodyBlock.Text = message ?? string.Empty;
            bodyBlock.Foreground = AppleDesignTokens.TextSecondaryBrush;

            buttonBar.Children.Clear();
            if (!string.IsNullOrEmpty(cancelText))
            {
                AppleButton cancelBtn = new AppleButton(cancelText, AppleButtonStyle.Secondary, null, 32)
                {
                    MinWidth = 78,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                cancelBtn.Click += delegate { Close(false); };
                buttonBar.Children.Add(cancelBtn);
            }

            AppleButtonStyle okStyle = tone == SemanticTone.Danger ? AppleButtonStyle.Danger : AppleButtonStyle.Primary;
            AppleButton okBtn = new AppleButton(confirmText ?? "确定", okStyle, null, 32)
            {
                MinWidth = 84
            };
            okBtn.Click += delegate { Close(true); };
            buttonBar.Children.Add(okBtn);

            IsOpen = true;
            Visibility = Visibility.Visible;
            scrim.Opacity = 0;
            card.Opacity = 0;
            cardScale.ScaleX = 0.95;
            cardScale.ScaleY = 0.95;

            AppleMotion.AnimateOpacity(scrim, 1, 180);
            AppleMotion.AnimateOpacity(card, 1, 190);
            AppleMotion.AnimateScale(cardScale, 1.0, 210);
        }

        public void Close(bool confirmed)
        {
            if (!IsOpen) return;
            IsOpen = false;
            Action<bool> cb = currentCallback;
            currentCallback = null;

            DoubleAnimation fadeOut = new DoubleAnimation(0, AppleDesignTokens.DurationFromMs(140)) { EasingFunction = AppleDesignTokens.EaseOut };
            fadeOut.Completed += delegate
            {
                Visibility = Visibility.Collapsed;
                if (cb != null) cb(confirmed);
            };
            scrim.BeginAnimation(OpacityProperty, fadeOut);
            AppleMotion.AnimateOpacity(card, 0, 120);
            AppleMotion.AnimateScale(cardScale, 0.96, 130);
        }
    }

    internal sealed class CommandItem
    {
        public string Title;
        public string Subtitle;
        public string Shortcut;
        public string IconData;
        public Action Execute;
    }

    /// <summary>
    /// Raycast / Spotlight 风格 ⌘K / Ctrl+K 快捷命令面板。
    /// </summary>
    internal sealed class AppleCommandPalette : Grid
    {
        private readonly Border scrim;
        private readonly Border card;
        private readonly ScaleTransform cardScale;
        private readonly TextBox searchBox;
        private readonly StackPanel resultsPanel;
        private readonly Border escBadge;
        private readonly TextBlock escBadgeText;
        private readonly Border paletteDivider;
        private readonly Path searchIconPath;
        private readonly List<CommandItem> allCommands = new List<CommandItem>();
        private readonly List<CommandItem> filtered = new List<CommandItem>();
        private int selectedIndex;

        public bool IsOpen { get; private set; }

        public AppleCommandPalette()
        {
            Visibility = Visibility.Collapsed;
            Panel.SetZIndex(this, 120);

            scrim = new Border { Background = AppleDesignTokens.OverlayScrimBrush, Opacity = 0 };
            scrim.MouseLeftButtonUp += delegate { Close(); };
            Children.Add(scrim);

            cardScale = new ScaleTransform(0.96, 0.96);
            card = new Border
            {
                Width = 540,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 86, 0, 0),
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                RenderTransformOrigin = new Point(0.5, 0),
                RenderTransform = cardScale,
                Opacity = 0,
                Effect = AppleDesignTokens.CreateFloatingShadow()
            };

            StackPanel stack = new StackPanel();
            Grid inputRow = new Grid { Margin = new Thickness(16, 12, 16, 12) };
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            searchIconPath = (Path)AppleIcons.Create(AppleIcons.Search, 16, AppleDesignTokens.TextTertiaryBrush, 1.8);
            inputRow.Children.Add(searchIconPath);

            searchBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontFamily = AppleDesignTokens.PrimaryFontFamily,
                FontSize = 15,
                Margin = new Thickness(10, 0, 10, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                CaretBrush = AppleDesignTokens.AccentBrush
            };
            searchBox.TextChanged += delegate { RefreshList(); };
            searchBox.PreviewKeyDown += SearchBoxKeyDown;
            Grid.SetColumn(searchBox, 1);
            inputRow.Children.Add(searchBox);

            escBadgeText = new TextBlock { Text = "ESC", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = AppleDesignTokens.TextTertiaryBrush };
            escBadge = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 2, 6, 2),
                BorderThickness = new Thickness(1),
                BorderBrush = AppleDesignTokens.BorderBrush,
                Background = AppleDesignTokens.SurfaceSecondaryBrush,
                Child = escBadgeText
            };
            Grid.SetColumn(escBadge, 2);
            inputRow.Children.Add(escBadge);
            stack.Children.Add(inputRow);

            paletteDivider = new Border { Height = 1, Background = AppleDesignTokens.HairlineBrush };
            stack.Children.Add(paletteDivider);

            resultsPanel = new StackPanel { Margin = new Thickness(6) };
            ScrollViewer scroll = AppleScrollStyle.Wrap(resultsPanel, ScrollBarVisibility.Auto);
            scroll.MaxHeight = 330;
            stack.Children.Add(scroll);

            card.Child = stack;
            Children.Add(card);
        }

        public void RegisterCommands(IEnumerable<CommandItem> items)
        {
            allCommands.Clear();
            if (items != null) allCommands.AddRange(items);
        }

        public void Open()
        {
            scrim.Background = AppleDesignTokens.OverlayScrimBrush;
            card.Background = AppleDesignTokens.SurfaceElevatedBrush;
            card.BorderBrush = AppleDesignTokens.BorderBrush;
            card.Effect = AppleDesignTokens.CreateFloatingShadow();
            searchBox.Foreground = AppleDesignTokens.TextPrimaryBrush;
            searchBox.CaretBrush = AppleDesignTokens.AccentBrush;
            searchIconPath.Stroke = AppleDesignTokens.TextTertiaryBrush;
            paletteDivider.Background = AppleDesignTokens.HairlineBrush;
            escBadge.Background = AppleDesignTokens.SurfaceSecondaryBrush;
            escBadge.BorderBrush = AppleDesignTokens.BorderBrush;
            escBadgeText.Foreground = AppleDesignTokens.TextTertiaryBrush;

            searchBox.Text = string.Empty;
            selectedIndex = 0;
            RefreshList();

            IsOpen = true;
            Visibility = Visibility.Visible;
            scrim.Opacity = 0;
            card.Opacity = 0;
            cardScale.ScaleX = 0.96;
            cardScale.ScaleY = 0.96;
            AppleMotion.AnimateOpacity(scrim, 1, 140);
            AppleMotion.AnimateOpacity(card, 1, 150);
            AppleMotion.AnimateScale(cardScale, 1.0, 170);

            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { searchBox.Focus(); }));
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            DoubleAnimation fadeOut = new DoubleAnimation(0, AppleDesignTokens.DurationFromMs(120));
            fadeOut.Completed += delegate { Visibility = Visibility.Collapsed; };
            scrim.BeginAnimation(OpacityProperty, fadeOut);
            AppleMotion.AnimateOpacity(card, 0, 100);
        }

        private void SearchBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Down)
            {
                if (filtered.Count > 0)
                {
                    selectedIndex = (selectedIndex + 1) % filtered.Count;
                    RenderResults();
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Up)
            {
                if (filtered.Count > 0)
                {
                    selectedIndex = (selectedIndex - 1 + filtered.Count) % filtered.Count;
                    RenderResults();
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                if (filtered.Count > 0 && selectedIndex >= 0 && selectedIndex < filtered.Count)
                {
                    Action act = filtered[selectedIndex].Execute;
                    Close();
                    if (act != null) act();
                }
                e.Handled = true;
            }
        }

        private void RefreshList()
        {
            string query = (searchBox.Text ?? string.Empty).Trim().ToLowerInvariant();
            filtered.Clear();
            foreach (CommandItem item in allCommands)
            {
                if (query.Length == 0
                    || (item.Title ?? string.Empty).ToLowerInvariant().Contains(query)
                    || (item.Subtitle ?? string.Empty).ToLowerInvariant().Contains(query))
                {
                    filtered.Add(item);
                }
            }
            selectedIndex = 0;
            RenderResults();
        }

        private void RenderResults()
        {
            resultsPanel.Children.Clear();
            if (filtered.Count == 0)
            {
                resultsPanel.Children.Add(new TextBlock
                {
                    Text = "没有匹配的命令",
                    FontSize = 13,
                    Foreground = AppleDesignTokens.TextTertiaryBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 28, 0, 28)
                });
                return;
            }

            for (int i = 0; i < filtered.Count; i++)
            {
                int idx = i;
                CommandItem item = filtered[i];
                bool active = idx == selectedIndex;

                Border row = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 8, 12, 8),
                    Cursor = Cursors.Hand,
                    Background = active ? AppleDesignTokens.AccentSoftBrush : Brushes.Transparent
                };

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Border iconHost = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(7),
                    Margin = new Thickness(0, 0, 10, 0),
                    Background = active ? AppleDesignTokens.SurfaceBrush : AppleDesignTokens.SurfaceSecondaryBrush,
                    Child = AppleIcons.Create(item.IconData ?? AppleIcons.Sparkle, 14, active ? AppleDesignTokens.AccentBrush : AppleDesignTokens.TextSecondaryBrush, 1.7)
                };
                g.Children.Add(iconHost);

                StackPanel textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                textStack.Children.Add(new TextBlock
                {
                    Text = item.Title,
                    FontSize = 13,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium,
                    Foreground = active ? AppleDesignTokens.AccentBrush : AppleDesignTokens.TextPrimaryBrush
                });
                if (!string.IsNullOrEmpty(item.Subtitle))
                {
                    textStack.Children.Add(new TextBlock
                    {
                        Text = item.Subtitle,
                        FontSize = 11.5,
                        Foreground = AppleDesignTokens.TextTertiaryBrush
                    });
                }
                Grid.SetColumn(textStack, 1);
                g.Children.Add(textStack);

                if (!string.IsNullOrEmpty(item.Shortcut))
                {
                    Border kbd = new Border
                    {
                        CornerRadius = new CornerRadius(5),
                        Padding = new Thickness(6, 2, 6, 2),
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = AppleDesignTokens.SurfaceSecondaryBrush,
                        BorderBrush = AppleDesignTokens.BorderBrush,
                        BorderThickness = new Thickness(1),
                        Child = new TextBlock
                        {
                            Text = item.Shortcut,
                            FontSize = 10.5,
                            FontFamily = AppleDesignTokens.MonoFontFamily,
                            Foreground = AppleDesignTokens.TextTertiaryBrush
                        }
                    };
                    Grid.SetColumn(kbd, 2);
                    g.Children.Add(kbd);
                }

                row.Child = g;
                row.MouseEnter += delegate
                {
                    selectedIndex = idx;
                    RenderResults();
                };
                row.MouseLeftButtonUp += delegate
                {
                    Action act = item.Execute;
                    Close();
                    if (act != null) act();
                };
                resultsPanel.Children.Add(row);
            }
        }
    }
}
