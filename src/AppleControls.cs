using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WeGameShoutTool
{
    internal enum AppleButtonVariant
    {
        Primary,
        Secondary,
        Tint,
        Ghost,
        Success,
        Warning,
        Danger
    }

    internal sealed class DoubleBufferedFlowPanel : FlowLayoutPanel
    {
        public DoubleBufferedFlowPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }
    }

    internal sealed class DoubleBufferedTablePanel : TableLayoutPanel
    {
        public DoubleBufferedTablePanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }
    }

    internal class AppleCardPanel : Panel
    {
        public int CornerRadius { get; set; }
        public Color CardFillColor { get; set; }
        public Color CardBorderColor { get; set; }
        public bool DrawShadow { get; set; }

        public AppleCardPanel()
        {
            CornerRadius = AppleTheme.S(AppleTheme.CardRadius);
            CardFillColor = AppleTheme.Surface;
            CardBorderColor = AppleTheme.CardBorder;
            DrawShadow = true;
            BackColor = AppleTheme.Surface;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color outer = Parent == null ? AppleTheme.Canvas : Parent.BackColor;
            using (SolidBrush outerBrush = new SolidBrush(outer))
            {
                e.Graphics.FillRectangle(outerBrush, ClientRectangle);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            AppleTheme.ConfigureGraphics(e.Graphics);
            int shadowOffset = DrawShadow ? 2 : 0;
            RectangleF cardRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f - shadowOffset);
            if (cardRect.Width <= 2 || cardRect.Height <= 2)
            {
                return;
            }
            if (DrawShadow)
            {
                RectangleF shadowRect = new RectangleF(cardRect.X, cardRect.Y + 1.5f, cardRect.Width, cardRect.Height);
                AppleTheme.FillRoundedRectangle(e.Graphics, shadowRect, CornerRadius, AppleTheme.CardShadow);
            }
            AppleTheme.FillRoundedRectangle(e.Graphics, cardRect, CornerRadius, CardFillColor);
            AppleTheme.DrawRoundedRectangle(e.Graphics, cardRect, CornerRadius, CardBorderColor, 1f);
        }
    }

    internal sealed class AppleButton : Button
    {
        private AppleButtonVariant variant = AppleButtonVariant.Secondary;
        private bool isHovered;
        private bool isPressed;

        public AppleButtonVariant Variant
        {
            get { return variant; }
            set
            {
                if (variant != value)
                {
                    variant = value;
                    Invalidate();
                }
            }
        }

        public int CornerRadius { get; set; }

        public AppleButton()
        {
            CornerRadius = AppleTheme.S(AppleTheme.ControlRadius);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Font = AppleTheme.BodyFont;
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            isHovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            isHovered = false;
            isPressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left)
            {
                isPressed = true;
                Invalidate();
            }
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            isPressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            AppleTheme.ConfigureGraphics(g);

            Color parentBack = Parent == null ? AppleTheme.Surface : Parent.BackColor;
            using (SolidBrush bg = new SolidBrush(parentBack))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            Color fill;
            Color border;
            Color textColor;
            ResolveColors(out fill, out border, out textColor);

            RectangleF rect = new RectangleF(1f, 1f, Width - 2.5f, Height - 2.5f);
            if (rect.Width > 2 && rect.Height > 2)
            {
                if (fill != Color.Transparent)
                {
                    AppleTheme.FillRoundedRectangle(g, rect, CornerRadius, fill);
                }
                if (border != Color.Transparent)
                {
                    AppleTheme.DrawRoundedRectangle(g, rect, CornerRadius, border, 1f);
                }
                if (Focused && ShowFocusCues && Enabled)
                {
                    RectangleF focusRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                    AppleTheme.DrawRoundedRectangle(g, focusRect, CornerRadius + 1, AppleTheme.AccentFocusRing, 1.5f);
                }
            }

            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            Rectangle textRect = new Rectangle(AppleTheme.S(6), 0, Math.Max(0, Width - AppleTheme.S(12)), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, textColor, flags);
        }

        private void ResolveColors(out Color fill, out Color border, out Color text)
        {
            if (!Enabled)
            {
                fill = variant == AppleButtonVariant.Ghost ? Color.Transparent : AppleTheme.SurfaceSecondary;
                border = variant == AppleButtonVariant.Ghost ? Color.Transparent : AppleTheme.Hairline;
                text = AppleTheme.TextMuted;
                return;
            }

            switch (variant)
            {
                case AppleButtonVariant.Primary:
                    fill = isPressed ? AppleTheme.AccentPressed : (isHovered ? AppleTheme.AccentHover : AppleTheme.Accent);
                    border = fill;
                    text = Color.White;
                    break;
                case AppleButtonVariant.Tint:
                    fill = isPressed ? Color.FromArgb(209, 229, 255) : (isHovered ? Color.FromArgb(220, 236, 255) : AppleTheme.AccentSoft);
                    border = Color.FromArgb(196, 222, 255);
                    text = AppleTheme.Accent;
                    break;
                case AppleButtonVariant.Success:
                    fill = isPressed ? Color.FromArgb(207, 238, 217) : (isHovered ? Color.FromArgb(220, 243, 227) : AppleTheme.SuccessSoft);
                    border = Color.FromArgb(182, 230, 198);
                    text = AppleTheme.Success;
                    break;
                case AppleButtonVariant.Warning:
                    fill = isPressed ? Color.FromArgb(250, 230, 198) : (isHovered ? Color.FromArgb(253, 237, 212) : AppleTheme.WarningSoft);
                    border = Color.FromArgb(245, 216, 170);
                    text = AppleTheme.Warning;
                    break;
                case AppleButtonVariant.Danger:
                    fill = isPressed ? Color.FromArgb(250, 214, 214) : (isHovered ? Color.FromArgb(252, 224, 224) : AppleTheme.DangerSoft);
                    border = Color.FromArgb(247, 198, 198);
                    text = AppleTheme.Danger;
                    break;
                case AppleButtonVariant.Ghost:
                    fill = isPressed ? AppleTheme.SurfacePressed : (isHovered ? AppleTheme.SurfaceSecondary : Color.Transparent);
                    border = Color.Transparent;
                    text = isHovered ? AppleTheme.TextPrimary : AppleTheme.TextSecondary;
                    break;
                default: // Secondary
                    fill = isPressed ? AppleTheme.SurfacePressed : (isHovered ? AppleTheme.SurfaceHover : AppleTheme.SurfaceSecondary);
                    border = AppleTheme.CardBorder;
                    text = AppleTheme.TextPrimary;
                    break;
            }
        }
    }

    internal sealed class AppleStatusPill : Label
    {
        private SemanticTone tone = SemanticTone.Neutral;

        public SemanticTone Tone
        {
            get { return tone; }
            set
            {
                if (tone != value)
                {
                    tone = value;
                    Invalidate();
                }
            }
        }

        public bool ShowDot { get; set; }

        public AppleStatusPill()
        {
            ShowDot = true;
            AutoSize = false;
            Font = AppleTheme.CaptionBoldFont;
            Height = AppleTheme.S(26);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetState(string text, SemanticTone newTone)
        {
            bool changed = Text != (text ?? string.Empty) || tone != newTone;
            Text = text ?? string.Empty;
            tone = newTone;
            if (changed)
            {
                Invalidate();
            }
        }

        public int MeasurePreferredWidth(int minLogicalWidth = 50)
        {
            Size measured = TextRenderer.MeasureText(
                Text ?? string.Empty,
                Font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int extra = ShowDot ? AppleTheme.S(32) : AppleTheme.S(20);
            return Math.Max(AppleTheme.S(minLogicalWidth), measured.Width + extra);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            AppleTheme.ConfigureGraphics(g);

            Color parentBack = Parent == null ? AppleTheme.Surface : Parent.BackColor;
            using (SolidBrush bg = new SolidBrush(parentBack))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            RectangleF pillRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float radius = Math.Max(4f, (Height - 2f) / 2f);
            Color fill = AppleTheme.GetToneSoftBackground(tone);
            Color fg = AppleTheme.GetToneForeground(tone);

            AppleTheme.FillRoundedRectangle(g, pillRect, radius, fill);

            int textLeft = AppleTheme.S(10);
            if (ShowDot)
            {
                float dotSize = AppleTheme.Sf(6.5f);
                float dotY = (Height - dotSize) / 2f;
                using (SolidBrush dotBrush = new SolidBrush(AppleTheme.GetToneDot(tone)))
                {
                    g.FillEllipse(dotBrush, AppleTheme.Sf(10f), dotY, dotSize, dotSize);
                }
                textLeft = AppleTheme.S(21);
            }

            Rectangle textRect = new Rectangle(textLeft, 0, Math.Max(0, Width - textLeft - AppleTheme.S(8)), Height);
            TextFormatFlags flags = (ShowDot ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter)
                | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            if (!ShowDot)
            {
                textRect = new Rectangle(AppleTheme.S(6), 0, Math.Max(0, Width - AppleTheme.S(12)), Height);
            }
            TextRenderer.DrawText(g, Text, Font, textRect, fg, flags);
        }
    }

    internal sealed class AppleBanner : Label
    {
        private SemanticTone tone = SemanticTone.Warning;

        public SemanticTone Tone
        {
            get { return tone; }
            set
            {
                if (tone != value)
                {
                    tone = value;
                    Invalidate();
                }
            }
        }

        public AppleBanner()
        {
            AutoSize = false;
            Font = AppleTheme.BodyBoldFont;
            Height = 40;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetState(string text, SemanticTone newTone)
        {
            Text = text ?? string.Empty;
            tone = newTone;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            AppleTheme.ConfigureGraphics(g);

            Color parentBack = Parent == null ? AppleTheme.Surface : Parent.BackColor;
            using (SolidBrush bg = new SolidBrush(parentBack))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill = AppleTheme.GetToneSoftBackground(tone);
            Color fg = AppleTheme.GetToneForeground(tone);
            Color dot = AppleTheme.GetToneDot(tone);

            AppleTheme.FillRoundedRectangle(g, rect, AppleTheme.Sf(10f), fill);
            using (SolidBrush accentBar = new SolidBrush(dot))
            {
                float dotSize = AppleTheme.Sf(8f);
                g.FillEllipse(accentBar, AppleTheme.Sf(14f), (Height - dotSize) / 2f, dotSize, dotSize);
            }

            int left = AppleTheme.S(30);
            Rectangle textRect = new Rectangle(left, 0, Math.Max(0, Width - left - AppleTheme.S(12)), Height);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                textRect,
                fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    internal sealed class AppleProgressBar : ProgressBar
    {
        public AppleProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 8;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            AppleTheme.ConfigureGraphics(g);

            Color parentBack = Parent == null ? AppleTheme.Surface : Parent.BackColor;
            using (SolidBrush bg = new SolidBrush(parentBack))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            float trackHeight = Math.Min(8f, Height - 1f);
            float trackY = (Height - trackHeight) / 2f;
            RectangleF track = new RectangleF(0.5f, trackY, Width - 1.5f, trackHeight);
            float radius = trackHeight / 2f;
            AppleTheme.FillRoundedRectangle(g, track, radius, AppleTheme.Hairline);

            int range = Math.Max(1, Maximum - Minimum);
            float ratio = Math.Max(0f, Math.Min(1f, (float)(Value - Minimum) / range));
            if (ratio > 0f)
            {
                float fillWidth = Math.Max(trackHeight, track.Width * ratio);
                RectangleF fillRect = new RectangleF(track.X, track.Y, Math.Min(track.Width, fillWidth), trackHeight);
                Color barColor = Value >= Maximum ? AppleTheme.SuccessDot : AppleTheme.Accent;
                AppleTheme.FillRoundedRectangle(g, fillRect, radius, barColor);
            }
        }
    }

    internal sealed class AppleComboBox : ComboBox
    {
        private bool hovered;

        public AppleComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            ItemHeight = AppleTheme.S(24);
            Font = AppleTheme.BodyFont;
            BackColor = AppleTheme.SurfaceSecondary;
            ForeColor = AppleTheme.TextPrimary;
            IntegralHeight = false;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count)
            {
                return;
            }
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color back = selected ? AppleTheme.AccentSoft : AppleTheme.Surface;
            Color fore = selected ? AppleTheme.Accent : AppleTheme.TextPrimary;
            using (SolidBrush brush = new SolidBrush(back))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
            }
            Rectangle textRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                GetItemText(Items[e.Index]),
                Font,
                textRect,
                fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F) // WM_PAINT
            {
                using (Graphics g = Graphics.FromHwnd(Handle))
                {
                    AppleTheme.ConfigureGraphics(g);
                    Color outer = Parent == null ? AppleTheme.Surface : Parent.BackColor;
                    using (SolidBrush outerBrush = new SolidBrush(outer))
                    {
                        g.FillRectangle(outerBrush, ClientRectangle);
                    }
                    RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                    Color fill = !Enabled ? AppleTheme.SurfaceSecondary : (hovered || DroppedDown ? AppleTheme.SurfaceHover : AppleTheme.SurfaceSecondary);
                    Color border = DroppedDown || Focused ? AppleTheme.Accent : AppleTheme.CardBorder;
                    float radius = AppleTheme.Sf(AppleTheme.SmallRadius);
                    AppleTheme.FillRoundedRectangle(g, rect, radius, fill);
                    AppleTheme.DrawRoundedRectangle(g, rect, radius, border, 1f);

                    string text = SelectedIndex >= 0 && SelectedIndex < Items.Count ? GetItemText(Items[SelectedIndex]) : string.Empty;
                    Rectangle textRect = new Rectangle(AppleTheme.S(9), 0, Math.Max(0, Width - AppleTheme.S(26)), Height);
                    TextRenderer.DrawText(
                        g,
                        text,
                        Font,
                        textRect,
                        Enabled ? AppleTheme.TextPrimary : AppleTheme.TextMuted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

                    // Draw sleek chevron
                    float cx = Width - AppleTheme.Sf(13f);
                    float cy = Height / 2f;
                    float cw = AppleTheme.Sf(3.5f);
                    float ch = AppleTheme.Sf(1.8f);
                    using (Pen pen = new Pen(Enabled ? AppleTheme.TextSecondary : AppleTheme.TextMuted, AppleTheme.Sf(1.4f)))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(cx - cw, cy - ch),
                            new PointF(cx, cy + ch),
                            new PointF(cx + cw, cy - ch)
                        });
                    }
                }
            }
        }
    }

    internal sealed class AppleSegmentedToggle : Control
    {
        private int selectedIndex;
        private int hoveredIndex = -1;
        private readonly string[] labels = new string[] { "队伍", "所有人" };

        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                int clamped = value == 1 ? 1 : 0;
                if (selectedIndex != clamped)
                {
                    selectedIndex = clamped;
                    Invalidate();
                    if (SelectedIndexChanged != null)
                    {
                        SelectedIndexChanged(this, EventArgs.Empty);
                    }
                }
            }
        }

        public void SetSelectedIndexSilently(int index)
        {
            int clamped = index == 1 ? 1 : 0;
            if (selectedIndex != clamped)
            {
                selectedIndex = clamped;
                Invalidate();
            }
        }

        public AppleSegmentedToggle()
        {
            Size = AppleTheme.SizeS(112, 28);
            Font = AppleTheme.CaptionBoldFont;
            Cursor = Cursors.Hand;
            TabStop = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int nextHover = e.X < Width / 2 ? 0 : 1;
            if (hoveredIndex != nextHover)
            {
                hoveredIndex = nextHover;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hoveredIndex = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                int clicked = e.X < Width / 2 ? 0 : 1;
                SelectedIndex = clicked;
            }
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Space)
            {
                return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left)
            {
                SelectedIndex = 0;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right)
            {
                SelectedIndex = 1;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                SelectedIndex = selectedIndex == 0 ? 1 : 0;
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            AppleTheme.ConfigureGraphics(g);

            Color parentBack = Parent == null ? AppleTheme.Surface : Parent.BackColor;
            using (SolidBrush bg = new SolidBrush(parentBack))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            RectangleF track = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float trackRadius = AppleTheme.Sf(7f);
            float pad = AppleTheme.Sf(3f);
            AppleTheme.FillRoundedRectangle(g, track, trackRadius, AppleTheme.SurfaceSecondary);

            float halfWidth = (Width - pad * 2f) / 2f;
            RectangleF activePill = new RectangleF(
                selectedIndex == 0 ? pad : pad + halfWidth,
                pad,
                halfWidth,
                Height - pad * 2f);

            float pillRadius = AppleTheme.Sf(5.5f);
            RectangleF shadowPill = new RectangleF(activePill.X, activePill.Y + 1f, activePill.Width, activePill.Height);
            AppleTheme.FillRoundedRectangle(g, shadowPill, pillRadius, Color.FromArgb(18, 0, 0, 0));
            AppleTheme.FillRoundedRectangle(g, activePill, pillRadius, AppleTheme.Surface);
            AppleTheme.DrawRoundedRectangle(g, activePill, pillRadius, Color.FromArgb(228, 228, 234), 0.8f);

            if (Focused && ShowFocusCues)
            {
                AppleTheme.DrawRoundedRectangle(g, track, trackRadius, AppleTheme.AccentFocusRing, 1.5f);
            }

            for (int i = 0; i < 2; i++)
            {
                Rectangle cell = new Rectangle(
                    i == 0 ? (int)Math.Round(pad) : (int)Math.Round(pad + halfWidth),
                    0,
                    (int)Math.Round(halfWidth),
                    Height);
                bool active = i == selectedIndex;
                Color textColor = active
                    ? (i == 1 ? AppleTheme.Accent : AppleTheme.TextPrimary)
                    : (hoveredIndex == i ? AppleTheme.TextPrimary : AppleTheme.TextSecondary);
                TextRenderer.DrawText(
                    g,
                    labels[i],
                    active ? AppleTheme.CaptionBoldFont : AppleTheme.CaptionFont,
                    cell,
                    textColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }
    }

    internal sealed class AppleInputFrame : Panel
    {
        public TextBox InnerTextBox { get; private set; }
        private readonly Label counterLabel;
        private bool focused;
        private bool hovered;

        public AppleInputFrame(int rowIndex)
        {
            Height = AppleTheme.S(30);
            BackColor = AppleTheme.InputWell;
            Padding = new Padding(AppleTheme.S(10), AppleTheme.S(5), AppleTheme.S(64), AppleTheme.S(4));
            AllowDrop = true;
            Tag = rowIndex;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            InnerTextBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Font = AppleTheme.InputFont,
                BackColor = AppleTheme.InputWell,
                ForeColor = AppleTheme.TextPrimary,
                MaxLength = Patcher.MaxPhraseLength,
                Dock = DockStyle.Fill,
                AllowDrop = true,
                Tag = rowIndex
            };
            InnerTextBox.GotFocus += delegate
            {
                focused = true;
                SyncInnerColor();
                Invalidate();
            };
            InnerTextBox.LostFocus += delegate
            {
                focused = false;
                SyncInnerColor();
                Invalidate();
            };
            InnerTextBox.MouseEnter += delegate
            {
                hovered = true;
                SyncInnerColor();
                Invalidate();
            };
            InnerTextBox.MouseLeave += delegate
            {
                hovered = false;
                SyncInnerColor();
                Invalidate();
            };
            InnerTextBox.TextChanged += delegate
            {
                UpdateCounter();
            };

            int counterWidth = AppleTheme.S(58);
            int counterHeight = AppleTheme.S(20);
            counterLabel = new Label
            {
                Text = "0/50",
                Font = AppleTheme.CaptionFont,
                ForeColor = AppleTheme.TextMuted,
                BackColor = AppleTheme.InputWell,
                TextAlign = ContentAlignment.MiddleRight,
                Size = new Size(counterWidth, counterHeight),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(Width - counterWidth - AppleTheme.S(8), (Height - counterHeight) / 2),
                Tag = rowIndex,
                AllowDrop = true
            };
            counterLabel.Click += delegate { InnerTextBox.Focus(); };

            Controls.Add(InnerTextBox);
            Controls.Add(counterLabel);
            counterLabel.BringToFront();

            Resize += delegate
            {
                counterLabel.Location = new Point(Math.Max(0, Width - counterLabel.Width - AppleTheme.S(8)), (Height - counterLabel.Height) / 2);
            };
            Click += delegate { InnerTextBox.Focus(); };
        }

        public void UpdateCounter()
        {
            int len = InnerTextBox.Text == null ? 0 : InnerTextBox.Text.Trim().Length;
            counterLabel.Text = len + "/" + Patcher.WeGameMaxPhraseLength;
            if (len > Patcher.MaxPhraseLength)
            {
                counterLabel.ForeColor = AppleTheme.Danger;
            }
            else if (len > Patcher.WeGameMaxPhraseLength)
            {
                counterLabel.ForeColor = AppleTheme.Warning;
            }
            else if (len == 0)
            {
                counterLabel.ForeColor = AppleTheme.TextMuted;
            }
            else
            {
                counterLabel.ForeColor = AppleTheme.TextTertiary;
            }
            Invalidate();
        }

        private void SyncInnerColor()
        {
            Color target = focused ? AppleTheme.Surface : (hovered ? AppleTheme.InputWellHover : AppleTheme.InputWell);
            BackColor = target;
            InnerTextBox.BackColor = target;
            counterLabel.BackColor = target;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color outer = Parent == null ? AppleTheme.Surface : Parent.BackColor;
            using (SolidBrush brush = new SolidBrush(outer))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            AppleTheme.ConfigureGraphics(g);

            int len = InnerTextBox.Text == null ? 0 : InnerTextBox.Text.Trim().Length;
            Color fill = focused ? AppleTheme.Surface : (hovered ? AppleTheme.InputWellHover : AppleTheme.InputWell);
            Color border = focused
                ? AppleTheme.Accent
                : (len > Patcher.WeGameMaxPhraseLength ? Color.FromArgb(245, 196, 130) : (hovered ? AppleTheme.ControlBorder : AppleTheme.Hairline));

            RectangleF rect = new RectangleF(1f, 1f, Width - 2.5f, Height - 2.5f);
            AppleTheme.FillRoundedRectangle(g, rect, AppleTheme.ControlRadius, fill);
            AppleTheme.DrawRoundedRectangle(g, rect, AppleTheme.ControlRadius, border, focused ? 1.5f : 1f);
        }
    }

    internal sealed class ApplePhraseRow : Panel
    {
        public int RowIndex { get; private set; }
        public AppleInputFrame InputFrame { get; private set; }
        public TextBox PhraseBox { get { return InputFrame.InnerTextBox; } }
        public AppleSegmentedToggle AudienceToggle { get; private set; }
        public AppleButton RandomButton { get; private set; }
        public Control DragHandle { get { return dragHandle; } }

        private readonly Panel dragHandle;
        private readonly Label numberBadge;
        private readonly bool drawBottomDivider;
        private bool dropHighlighted;
        private bool handleHovered;

        public ApplePhraseRow(int index, bool isLastRow)
        {
            RowIndex = index;
            drawBottomDivider = !isLastRow;
            Height = AppleTheme.S(38);
            BackColor = AppleTheme.Surface;
            AllowDrop = true;
            Tag = index;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            dragHandle = new Panel
            {
                Size = AppleTheme.SizeS(22, 28),
                Location = new Point(AppleTheme.S(6), (Height - AppleTheme.S(28)) / 2),
                Cursor = Cursors.SizeAll,
                BackColor = Color.Transparent,
                Tag = index
            };
            dragHandle.MouseEnter += delegate { handleHovered = true; dragHandle.Invalidate(); };
            dragHandle.MouseLeave += delegate { handleHovered = false; dragHandle.Invalidate(); };
            dragHandle.Paint += PaintDragHandle;
            Controls.Add(dragHandle);

            numberBadge = new Label
            {
                Text = (index + 1).ToString(),
                Font = AppleTheme.CaptionBoldFont,
                ForeColor = AppleTheme.TextTertiary,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent,
                Location = new Point(AppleTheme.S(28), (Height - AppleTheme.S(22)) / 2),
                Size = AppleTheme.SizeS(30, 22),
                Tag = index,
                AllowDrop = true
            };
            Controls.Add(numberBadge);

            AudienceToggle = new AppleSegmentedToggle
            {
                Location = new Point(AppleTheme.S(60), (Height - AppleTheme.S(28)) / 2),
                Size = AppleTheme.SizeS(112, 28),
                Tag = index
            };
            Controls.Add(AudienceToggle);

            RandomButton = new AppleButton
            {
                Text = "随机",
                Variant = AppleButtonVariant.Ghost,
                Font = AppleTheme.CaptionBoldFont,
                Size = new Size(AppleTheme.MeasureButtonWidth("随机", AppleTheme.CaptionBoldFont, 22, 54), AppleTheme.S(28)),
                CornerRadius = AppleTheme.S(7),
                Tag = index
            };
            Controls.Add(RandomButton);

            InputFrame = new AppleInputFrame(index)
            {
                Location = new Point(AppleTheme.S(184), (Height - AppleTheme.S(30)) / 2),
                Height = AppleTheme.S(30)
            };
            Controls.Add(InputFrame);

            Resize += delegate { LayoutChildren(); };
            LayoutChildren();
        }

        public void SetDropHighlight(bool highlighted)
        {
            if (dropHighlighted != highlighted)
            {
                dropHighlighted = highlighted;
                BackColor = highlighted ? AppleTheme.AccentSoft : AppleTheme.Surface;
                Invalidate();
            }
        }

        public void AttachDragHandlers(
            MouseEventHandler handleMouseDown,
            DragEventHandler dragEnter,
            DragEventHandler dragDrop,
            EventHandler dragLeave)
        {
            dragHandle.MouseDown += handleMouseDown;
            DragEnter += dragEnter;
            DragDrop += dragDrop;
            DragLeave += dragLeave;
            numberBadge.DragEnter += dragEnter;
            numberBadge.DragDrop += dragDrop;
            numberBadge.DragLeave += dragLeave;
            InputFrame.DragEnter += dragEnter;
            InputFrame.DragDrop += dragDrop;
            InputFrame.DragLeave += dragLeave;
            PhraseBox.DragEnter += dragEnter;
            PhraseBox.DragDrop += dragDrop;
            PhraseBox.DragLeave += dragLeave;
        }

        private void LayoutChildren()
        {
            int rightMargin = AppleTheme.S(8);
            int randomLeft = Math.Max(AppleTheme.S(260), Width - rightMargin - RandomButton.Width);
            RandomButton.Location = new Point(randomLeft, (Height - RandomButton.Height) / 2);

            int inputLeft = AudienceToggle.Right + AppleTheme.S(10);
            int inputHeight = AppleTheme.S(30);
            int inputWidth = Math.Max(AppleTheme.S(120), randomLeft - inputLeft - AppleTheme.S(8));
            InputFrame.Location = new Point(inputLeft, (Height - inputHeight) / 2);
            InputFrame.Size = new Size(inputWidth, inputHeight);
        }

        private void PaintDragHandle(object sender, PaintEventArgs e)
        {
            AppleTheme.ConfigureGraphics(e.Graphics);
            Color dotColor = handleHovered ? AppleTheme.Accent : AppleTheme.TextMuted;
            float dotSize = AppleTheme.Sf(3f);
            using (SolidBrush brush = new SolidBrush(dotColor))
            {
                float[] xs = new float[] { AppleTheme.Sf(6.5f), AppleTheme.Sf(12.5f) };
                float[] ys = new float[] { AppleTheme.Sf(8f), AppleTheme.Sf(13.5f), AppleTheme.Sf(19f) };
                for (int r = 0; r < ys.Length; r++)
                {
                    for (int c = 0; c < xs.Length; c++)
                    {
                        e.Graphics.FillEllipse(brush, xs[c], ys[r], dotSize, dotSize);
                    }
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (dropHighlighted)
            {
                using (SolidBrush indicator = new SolidBrush(AppleTheme.Accent))
                {
                    e.Graphics.FillRectangle(indicator, AppleTheme.S(8), 0, Math.Max(0, Width - AppleTheme.S(16)), 2);
                }
            }
            if (drawBottomDivider)
            {
                using (Pen pen = new Pen(AppleTheme.Hairline, 1f))
                {
                    e.Graphics.DrawLine(pen, AudienceToggle.Left, Height - 1, Width - AppleTheme.S(12), Height - 1);
                }
            }
        }
    }

    internal sealed class AppleMetricTile : Panel
    {
        private readonly string caption;
        private string valueText = string.Empty;
        private SemanticTone tone = SemanticTone.Neutral;

        public string ValueText
        {
            get { return valueText; }
            set
            {
                string next = value ?? string.Empty;
                if (valueText != next)
                {
                    valueText = next;
                    Invalidate();
                }
            }
        }

        public SemanticTone Tone
        {
            get { return tone; }
            set
            {
                if (tone != value)
                {
                    tone = value;
                    Invalidate();
                }
            }
        }

        public AppleMetricTile(string title, string initialValue)
        {
            caption = title;
            valueText = initialValue ?? string.Empty;
            Height = AppleTheme.S(54);
            BackColor = AppleTheme.SurfaceSecondary;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetState(string value, SemanticTone newTone)
        {
            ValueText = value;
            Tone = newTone;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            AppleTheme.ConfigureGraphics(g);

            Color parentBack = Parent == null ? AppleTheme.Surface : Parent.BackColor;
            using (SolidBrush bg = new SolidBrush(parentBack))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            AppleTheme.FillRoundedRectangle(g, rect, AppleTheme.Sf(10f), AppleTheme.SurfaceSecondary);

            float dotSize = AppleTheme.Sf(6.5f);
            int topRowHeight = AppleTheme.S(20);
            int topRowY = AppleTheme.S(6);
            using (SolidBrush dot = new SolidBrush(AppleTheme.GetToneDot(tone)))
            {
                g.FillEllipse(dot, AppleTheme.Sf(12f), topRowY + (topRowHeight - dotSize) / 2f, dotSize, dotSize);
            }

            int captionLeft = AppleTheme.S(24);
            Rectangle captionRect = new Rectangle(captionLeft, topRowY, Math.Max(0, Width - captionLeft - AppleTheme.S(10)), topRowHeight);
            TextRenderer.DrawText(
                g,
                caption,
                AppleTheme.CaptionFont,
                captionRect,
                AppleTheme.TextTertiary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            int valueY = topRowY + topRowHeight + AppleTheme.S(2);
            int valueHeight = Math.Max(AppleTheme.S(20), Height - valueY - AppleTheme.S(5));
            Rectangle valRect = new Rectangle(AppleTheme.S(12), valueY, Math.Max(0, Width - AppleTheme.S(22)), valueHeight);
            Color valueColor = tone == SemanticTone.Neutral ? AppleTheme.TextPrimary : AppleTheme.GetToneForeground(tone);
            TextRenderer.DrawText(
                g,
                valueText,
                AppleTheme.BodyBoldFont,
                valRect,
                valueColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }
}
