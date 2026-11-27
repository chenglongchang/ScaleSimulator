using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace ScaleSimulator.UI
{
    // =====================================================================
    //  卡片容器
    // =====================================================================
    internal sealed class CardPanel : Panel
    {
        public string Title { get; set; }
        public int Radius { get; set; }

        public CardPanel()
        {
            Radius = 12;
            DoubleBuffered = true;
            BackColor = Theme.Bg;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Shape.Round(rect, Theme.S(Radius)))
            using (var fill = new SolidBrush(Theme.Card))
            using (var pen = new Pen(Theme.Border, Math.Max(1f, Theme.Scale)))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            if (!string.IsNullOrEmpty(Title))
            {
                TextRenderer.DrawText(g, Title, Theme.Ui(14, true),
                    new Point(Theme.S(18), Theme.S(15)), Theme.Text,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }
    }

    // =====================================================================
    //  扁平按钮（主按钮 = 蓝底白字）
    // =====================================================================
    internal sealed class FlatButton : Control
    {
        private bool _hover;
        private bool _down;

        public bool Primary { get; set; }
        public int Radius { get; set; }
        public bool Danger { get; set; }

        public FlatButton()
        {
            Radius = 8;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = Theme.Ui(13);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill, border, fore;
            if (!Enabled)
            {
                fill = Primary ? ColorTranslator.FromHtml("#BFCDEF") : Theme.Field;
                border = Theme.FieldBorder;
                fore = Primary ? Color.White : Theme.Faint;
            }
            else if (Primary)
            {
                fill = _down ? Theme.AccentDown : (_hover ? Theme.AccentHover : Theme.Accent);
                border = fill;
                fore = Color.White;
            }
            else if (Danger)
            {
                fill = _hover ? ColorTranslator.FromHtml("#F7DEDE") : Theme.DangerBg;
                border = Theme.DangerBorder;
                fore = Theme.Danger;
            }
            else
            {
                fill = _down ? ColorTranslator.FromHtml("#E7EBF3") : (_hover ? ColorTranslator.FromHtml("#F8FAFD") : Theme.Field);
                border = Theme.FieldBorder;
                fore = Theme.Text;
            }

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Shape.Round(rect, Theme.S(Radius)))
            using (var b = new SolidBrush(fill))
            using (var p = new Pen(border, Math.Max(1f, Theme.Scale)))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }

            TextRenderer.DrawText(g, Text, Font, rect, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        public void AutoWidth(int padding = 28)
        {
            var size = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            Width = size.Width + Theme.S(padding);
        }
    }

    // =====================================================================
    //  下拉框（自绘条目，去掉系统蓝色选中条）
    // =====================================================================
    internal sealed class FlatCombo : ComboBox
    {
        public FlatCombo()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            DrawMode = DrawMode.OwnerDrawFixed;
            Font = Theme.Ui(13);
            BackColor = Color.White;
            ForeColor = Theme.Text;
            ItemHeight = Theme.S(22);
        }

        public void SetItems(params string[] items)
        {
            Items.Clear();
            if (items != null && items.Length > 0) Items.AddRange(items);
            if (Items.Count > 0 && SelectedIndex < 0) SelectedIndex = 0;
        }

        public void SelectText(string text)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (string.Equals(Convert.ToString(Items[i], CultureInfo.InvariantCulture), text, StringComparison.OrdinalIgnoreCase))
                {
                    SelectedIndex = i;
                    return;
                }
            }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0)
            {
                e.DrawBackground();
                return;
            }

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (var b = new SolidBrush(selected ? Theme.Accent : Color.White))
                e.Graphics.FillRectangle(b, e.Bounds);

            string text = Convert.ToString(Items[e.Index], CultureInfo.InvariantCulture);
            var rect = new Rectangle(e.Bounds.X + Theme.S(6), e.Bounds.Y, Math.Max(8, e.Bounds.Width - Theme.S(4)), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, text, Font, rect, selected ? Color.White : Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    // =====================================================================
    //  单行输入框（圆角边框 + 内嵌无边框 TextBox）
    // =====================================================================
    internal sealed class Field : Panel
    {
        private readonly TextBox _box = new TextBox();

        public TextBox Inner { get { return _box; } }

        public override string Text
        {
            get { return _box.Text; }
            set { _box.Text = value; }
        }

        public bool ReadOnly
        {
            get { return _box.ReadOnly; }
            set
            {
                _box.ReadOnly = value;
                _box.BackColor = value ? Theme.Field : Color.White;
                Invalidate();
            }
        }

        public HorizontalAlignment TextAlign
        {
            get { return _box.TextAlign; }
            set { _box.TextAlign = value; }
        }

        public Field()
        {
            DoubleBuffered = true;
            BackColor = Color.White;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            _box.BorderStyle = BorderStyle.None;
            _box.Font = Theme.Ui(14, true);
            _box.ForeColor = Theme.Text;
            _box.BackColor = Color.White;
            _box.TextAlign = HorizontalAlignment.Center;
            Controls.Add(_box);
            Resize += (s, e) => LayoutBox();
            LayoutBox();
        }

        private void LayoutBox()
        {
            int h = _box.PreferredHeight;
            _box.SetBounds(Theme.S(8), Math.Max(0, (Height - h) / 2), Math.Max(1, Width - Theme.S(16)), h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Shape.Round(rect, Theme.S(8)))
            using (var b = new SolidBrush(ReadOnly ? Theme.Field : Color.White))
            using (var p = new Pen(Theme.FieldBorder, Math.Max(1f, Theme.Scale)))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }
        }
    }

    // =====================================================================
    //  细滑块
    // =====================================================================
    internal sealed class ThinSlider : Control
    {
        private bool _dragging;
        private double _value;

        public double Minimum { get; set; }
        public double Maximum { get; set; }

        public double Value
        {
            get { return _value; }
            set
            {
                double v = Math.Max(Minimum, Math.Min(Maximum, value));
                if (Math.Abs(v - _value) < 1e-9) return;
                _value = v;
                Invalidate();
                var h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public event EventHandler ValueChanged;

        public ThinSlider()
        {
            Minimum = 0;
            Maximum = 1;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = Theme.S(24);
            Cursor = Cursors.Hand;
        }

        private int TrackY { get { return Height / 2; } }

        private int ThumbX
        {
            get
            {
                int pad = Theme.S(8);
                int usable = Math.Max(1, Width - pad * 2);
                double frac = Maximum > Minimum ? (_value - Minimum) / (Maximum - Minimum) : 0;
                return pad + (int)Math.Round(usable * frac);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _dragging = true;
            SetFromX(e.X);
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging) SetFromX(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _dragging = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            double step = (Maximum - Minimum) / 200.0;
            Value = _value + (e.Delta > 0 ? step : -step);
            base.OnMouseWheel(e);
        }

        private void SetFromX(int x)
        {
            int pad = Theme.S(8);
            int usable = Math.Max(1, Width - pad * 2);
            double frac = (x - pad) / (double)usable;
            frac = Math.Max(0, Math.Min(1, frac));
            Value = Minimum + frac * (Maximum - Minimum);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int pad = Theme.S(8);
            int usable = Math.Max(1, Width - pad * 2);
            int y = TrackY;
            int trackH = Math.Max(Theme.S(6), 6);

            var full = new Rectangle(pad, y - trackH / 2, usable, trackH);
            using (var b = new SolidBrush(Theme.Track))
            using (var path = Shape.Round(full, trackH / 2))
                g.FillPath(b, path);

            int tx = ThumbX;
            if (tx > pad)
            {
                var done = new Rectangle(pad, y - trackH / 2, tx - pad, trackH);
                using (var b = new SolidBrush(Theme.Accent))
                using (var path = Shape.Round(done, trackH / 2))
                    g.FillPath(b, path);
            }

            int r = Theme.S(8);
            var thumb = new Rectangle(tx - r, y - r, r * 2, r * 2);
            using (var b = new SolidBrush(Color.White))
            using (var p = new Pen(Theme.Accent, Math.Max(2f, Theme.Scale * 2)))
            {
                g.FillEllipse(b, thumb);
                g.DrawEllipse(p, thumb);
            }
        }
    }

    // =====================================================================
    //  分段选择（kg | g）
    // =====================================================================
    internal sealed class SegmentedToggle : Control
    {
        private string[] _items = new string[0];
        private int _index;

        public event EventHandler SelectedIndexChanged;

        public string[] Items
        {
            get { return _items; }
            set { _items = value ?? new string[0]; _index = 0; Invalidate(); }
        }

        public int SelectedIndex
        {
            get { return _index; }
            set
            {
                int v = Math.Max(0, Math.Min(_items.Length - 1, value));
                if (v == _index) return;
                _index = v;
                Invalidate();
                var h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public string SelectedItem
        {
            get { return _items.Length == 0 ? string.Empty : _items[_index]; }
        }

        public SegmentedToggle()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = Theme.S(30);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (_items.Length > 0)
            {
                int seg = Math.Max(1, Width / _items.Length);
                SelectedIndex = Math.Max(0, Math.Min(_items.Length - 1, e.X / seg));
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Shape.Round(rect, Theme.S(8)))
            using (var b = new SolidBrush(Theme.SegmentBg))
            using (var p = new Pen(Theme.Border, Math.Max(1f, Theme.Scale)))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }

            if (_items.Length == 0) return;

            int segW = Width / _items.Length;
            for (int i = 0; i < _items.Length; i++)
            {
                var seg = new Rectangle(i * segW, 0, segW, Height);
                if (i == _index)
                {
                    var inner = new Rectangle(seg.X + Theme.S(2), Theme.S(2), seg.Width - Theme.S(4), Height - Theme.S(4));
                    using (var path = Shape.Round(inner, Theme.S(7)))
                    using (var b = new SolidBrush(Color.White))
                    {
                        g.FillPath(b, path);
                    }
                }
                TextRenderer.DrawText(g, _items[i], Font, seg,
                    i == _index ? Theme.Accent : Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }

    // =====================================================================
    //  单选（自绘圆点）
    // =====================================================================
    internal sealed class PillRadio : Control
    {
        private bool _checked;

        public event EventHandler CheckedChanged;
        public string GroupKey { get; set; }
        public object Tag2 { get; set; }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                var h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public PillRadio()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = Theme.Ui(13);
            Cursor = Cursors.Hand;
            Height = Theme.S(22);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!Checked)
            {
                Checked = true;
                var parent = Parent;
                if (parent != null)
                {
                    foreach (Control c in parent.Controls)
                    {
                        var other = c as PillRadio;
                        if (other != null && other != this && other.GroupKey == GroupKey)
                            other.Checked = false;
                    }
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            AutoWidth();
            base.OnTextChanged(e);
        }

        public void AutoWidth()
        {
            var size = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            Width = Theme.S(24) + size.Width + Theme.S(4);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = Theme.S(16);
            int y = (Height - d) / 2;
            var circle = new Rectangle(0, y, d, d);

            using (var b = new SolidBrush(Color.White))
            using (var p = new Pen(Checked ? Theme.Accent : ColorTranslator.FromHtml("#B9C2D0"), Math.Max(1.6f, Theme.Scale * 1.6f)))
            {
                g.FillEllipse(b, circle);
                g.DrawEllipse(p, circle);
            }
            if (Checked)
            {
                var dot = new Rectangle(circle.X + Theme.S(4), circle.Y + Theme.S(4), d - Theme.S(8), d - Theme.S(8));
                using (var b = new SolidBrush(Theme.Accent))
                    g.FillEllipse(b, dot);
            }

            var textRect = new Rectangle(d + Theme.S(8), 0, Math.Max(1, Width - d - Theme.S(8)), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // =====================================================================
    //  状态胶囊（已连接 / 已打开 / 已关闭）
    // =====================================================================
    internal sealed class Chip : Control
    {
        public Color ChipBack { get; set; }
        public Color ChipFore { get; set; }
        public bool ShowDot { get; set; }

        public Chip()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = Theme.Ui(12);
            ChipBack = Theme.GreenBg;
            ChipFore = Theme.GreenText;
            Height = Theme.S(28);
        }

        public void SetState(bool ok, string text, bool error = false)
        {
            Text = text;
            if (ok)
            {
                ChipBack = Theme.GreenBg;
                ChipFore = Theme.GreenText;
            }
            else if (error)
            {
                ChipBack = Theme.DangerBg;
                ChipFore = Theme.Danger;
            }
            else
            {
                ChipBack = ColorTranslator.FromHtml("#F1F3F7");
                ChipFore = ColorTranslator.FromHtml("#6B7280");
            }
            ShowDot = true;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Shape.Round(rect, Height / 2))
            using (var b = new SolidBrush(ChipBack))
                g.FillPath(b, path);

            int textLeft = Theme.S(10);
            if (ShowDot)
            {
                int d = Theme.S(8);
                var dot = new Rectangle(Theme.S(12), (Height - d) / 2, d, d);
                using (var b = new SolidBrush(ChipFore))
                    g.FillEllipse(b, dot);
                textLeft = Theme.S(12) + d + Theme.S(7);
            }

            var textRect = new Rectangle(textLeft, 0, Math.Max(1, Width - textLeft - Theme.S(10)), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, ChipFore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        public void AutoWidth(int padding = 24)
        {
            var size = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            Width = size.Width + Theme.S(padding) + (ShowDot ? Theme.S(16) : 0);
        }
    }

    // =====================================================================
    //  显示屏（深色 LCD）
    // =====================================================================
    internal sealed class LcdPanel : Control
    {
        private string _value = "0";
        private string _unit = "g";
        private string _footer = "";
        private string _spec = "";
        private string _badge = "STABLE";
        private bool _stable;
        private bool _overload;

        public string ValueText { get { return _value; } set { _value = value ?? ""; Invalidate(); } }
        public string UnitText { get { return _unit; } set { _unit = value ?? ""; Invalidate(); } }
        public string Footer { get { return _footer; } set { _footer = value ?? ""; Invalidate(); } }
        public string SpecText { get { return _spec; } set { _spec = value ?? ""; Invalidate(); } }
        public string Badge { get { return _badge; } set { _badge = value ?? ""; Invalidate(); } }
        public bool Stable { get { return _stable; } set { _stable = value; Invalidate(); } }
        public bool Overload { get { return _overload; } set { _overload = value; Invalidate(); } }

        public LcdPanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = Theme.S(210);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Shape.Round(rect, Theme.S(12)))
            using (var b = new SolidBrush(Theme.Lcd))
                g.FillPath(b, path);

            // 状态胶囊
            var badgeFont = Theme.Ui(11);
            var badgeSize = TextRenderer.MeasureText(_badge, badgeFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            int badgeH = Theme.S(24);
            int badgeW = badgeSize.Width + Theme.S(42);
            var badge = new Rectangle(Theme.S(16), Theme.S(16), badgeW, badgeH);
            using (var path = Shape.Round(badge, badgeH / 2))
            using (var b = new SolidBrush(_stable ? ColorTranslator.FromHtml("#15352A") : ColorTranslator.FromHtml("#3A2A2A")))
                g.FillPath(b, path);

            Color dotColor = _stable ? Theme.LcdDigit : ColorTranslator.FromHtml("#E8A33D");
            int dotR = Theme.S(5);
            var dot = new Rectangle(badge.X + Theme.S(12), badge.Y + (badgeH - dotR * 2) / 2, dotR * 2, dotR * 2);
            using (var b = new SolidBrush(dotColor))
                g.FillEllipse(b, dot);

            var badgeText = new Rectangle(dot.Right + Theme.S(7), badge.Y, badge.Right - dot.Right - Theme.S(14), badgeH);
            TextRenderer.DrawText(g, _badge, badgeFont, badgeText, dotColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            // NET / 净重
            TextRenderer.DrawText(g, "NET", Theme.Mono(12, true), new Point(Theme.S(18), Theme.S(62)), Theme.LcdMuted,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "净重", Theme.Ui(12), new Point(Theme.S(18), Theme.S(86)), Theme.LcdMuted,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            // 大数字：从 92px 开始往小试，直到宽度放得下
            Color digitColor = _overload ? Theme.LcdDigitOverload : Theme.LcdDigit;
            int unitW = 0;
            Font unitFont = Theme.Ui(24, true);
            unitW = TextRenderer.MeasureText(_unit, unitFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width;

            int maxWidth = Width - Theme.S(36) - unitW - Theme.S(18);
            Font digitFont = FitFont(_value, maxWidth, Theme.MonoFamily, 92f, 24f);
            var digitSize = TextRenderer.MeasureText(_value, digitFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);

            int baselineY = Theme.S(150);
            int valueRight = Width - Theme.S(18) - unitW - Theme.S(10);
            TextRenderer.DrawText(g, _value, digitFont,
                new Point(valueRight - digitSize.Width, baselineY - digitSize.Height), digitColor,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, _unit, unitFont,
                new Point(Width - Theme.S(18) - unitW, baselineY - unitW / 2 - Theme.S(16)), ColorTranslator.FromHtml("#8FA6BA"),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            // 底部：规格 + 毛重/皮重
            if (!string.IsNullOrEmpty(_spec))
            {
                TextRenderer.DrawText(g, _spec, Theme.Ui(11), new Point(Theme.S(18), Height - Theme.S(26)), Theme.LcdMuted,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            if (!string.IsNullOrEmpty(_footer))
            {
                TextRenderer.DrawText(g, _footer, Theme.Ui(11), new Point(Theme.S(18), Height - Theme.S(46)), Theme.LcdMuted,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        private Font FitFont(string text, int maxWidth, string family, float start, float floor)
        {
            float size = start;
            while (size > floor)
            {
                var f = Theme.Get(family, size, FontStyle.Bold);
                var w = TextRenderer.MeasureText(text ?? "", f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width;
                if (w <= maxWidth) return f;
                size -= 2f;
            }
            return Theme.Get(family, floor, FontStyle.Bold);
        }
    }

    // =====================================================================
    //  通信日志
    // =====================================================================
    internal sealed class LogRow
    {
        public DateTime Time;
        public string Kind;      // TX / RX / ERR / INFO
        public string Text;
        public int Bytes;
    }

    internal sealed class LogView : Control
    {
        private readonly List<LogRow> _rows = new List<LogRow>();
        private int _scroll;          // 首行索引
        private bool _follow = true;  // 是否自动跟随最新一行
        private bool _hex;

        public int MaxRows { get; set; }
        public bool HexMode { get { return _hex; } set { _hex = value; Invalidate(); } }
        public int Count { get { return _rows.Count; } }

        public LogView()
        {
            MaxRows = 500;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Font = Theme.Mono(12);
        }

        public void Add(string kind, string text, int bytes)
        {
            _rows.Add(new LogRow { Time = DateTime.Now, Kind = kind, Text = text ?? "", Bytes = bytes });
            while (_rows.Count > Math.Max(20, MaxRows)) _rows.RemoveAt(0);
            if (_follow) EnsureBottom();
            Invalidate();
        }

        public void ClearAll()
        {
            _rows.Clear();
            _scroll = 0;
            _follow = true;
            Invalidate();
        }

        private void EnsureBottom()
        {
            int visible = Math.Max(1, (Height - Theme.S(6)) / RowHeight);
            _scroll = Math.Max(0, _rows.Count - visible);
        }

        private int RowHeight { get { return Theme.S(21); } }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int visible = Math.Max(1, (Height - Theme.S(6)) / RowHeight);
            int maxScroll = Math.Max(0, _rows.Count - visible);
            _scroll -= Math.Sign(e.Delta) * 3;
            if (_scroll < 0) _scroll = 0;
            if (_scroll > maxScroll) _scroll = maxScroll;
            _follow = (_scroll >= maxScroll);
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Card);

            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, 0, 0, Width, 0);

            int rh = RowHeight;
            int visible = Math.Max(1, (Height - Theme.S(6)) / rh);
            int start = Math.Min(_scroll, Math.Max(0, _rows.Count - visible));
            if (start < 0) start = 0;

            int y = Theme.S(6);
            for (int i = start; i < _rows.Count && i < start + visible + 1; i++)
            {
                var row = _rows[i];
                Color color;
                switch (row.Kind)
                {
                    case "RX": color = Theme.LogRx; break;
                    case "ERR": color = Theme.LogErr; break;
                    case "INFO": color = ColorTranslator.FromHtml("#64748B"); break;
                    default: color = Theme.LogTx; break;
                }

                TextRenderer.DrawText(g, row.Time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture), Theme.Mono(12),
                    new Point(Theme.S(4), y), Theme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, row.Kind, Theme.Mono(12, true), new Point(Theme.S(116), y), color,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                string text = _hex ? ToHex(row.Text) : TemplateEngineEscape(row.Text);
                var textRect = new Rectangle(Theme.S(160), y, Math.Max(1, Width - Theme.S(160) - Theme.S(90)), rh);
                TextRenderer.DrawText(g, text, Theme.Mono(12), textRect, Theme.Text,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

                string size = row.Bytes > 0 ? row.Bytes + " B" : "";
                TextRenderer.DrawText(g, size, Theme.Mono(12), new Rectangle(Width - Theme.S(80), y, Theme.S(70), rh), Theme.Muted,
                    TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                y += rh;
            }

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(g, "还没有收发记录。打开串口后，这里会实时显示每一帧。", Theme.Ui(12),
                    ClientRectangle, Theme.Faint,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        private static string TemplateEngineEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new System.Text.StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append('·');
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        private static string ToHex(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new System.Text.StringBuilder(s.Length * 3);
            foreach (char c in s)
            {
                int v = c;
                if (v > 0xFF) v = '?';
                sb.Append(v.ToString("X2", CultureInfo.InvariantCulture)).Append(' ');
            }
            return sb.ToString().TrimEnd();
        }
    }
}
