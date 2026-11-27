using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;

namespace ScaleSimulator.UI
{
    /// <summary>
    /// 颜色、字体与 DPI 缩放。界面里所有尺寸都过一遍 S()，
    /// 这样在 125% / 150% 缩放的机器上布局不会错位。
    /// </summary>
    internal static class Theme
    {
        public static readonly Color Bg = ColorTranslator.FromHtml("#EDF0F5");
        public static readonly Color Card = ColorTranslator.FromHtml("#FFFFFF");
        public static readonly Color Border = ColorTranslator.FromHtml("#E2E6EF");
        public static readonly Color Text = ColorTranslator.FromHtml("#1C2430");
        public static readonly Color Muted = ColorTranslator.FromHtml("#6B7686");
        public static readonly Color Faint = ColorTranslator.FromHtml("#98A2B3");
        public static readonly Color Accent = ColorTranslator.FromHtml("#2F6BFF");
        public static readonly Color AccentHover = ColorTranslator.FromHtml("#2A5FE0");
        public static readonly Color AccentDown = ColorTranslator.FromHtml("#2450C0");
        public static readonly Color Lcd = ColorTranslator.FromHtml("#0D131A");
        public static readonly Color LcdDigit = ColorTranslator.FromHtml("#62E6A8");
        public static readonly Color LcdDigitOverload = ColorTranslator.FromHtml("#FF7B72");
        public static readonly Color LcdMuted = ColorTranslator.FromHtml("#5C7086");
        public static readonly Color LcdLine = ColorTranslator.FromHtml("#22303F");
        public static readonly Color Green = ColorTranslator.FromHtml("#22A06B");
        public static readonly Color GreenText = ColorTranslator.FromHtml("#12784B");
        public static readonly Color GreenBg = ColorTranslator.FromHtml("#EAF7F0");
        public static readonly Color Danger = ColorTranslator.FromHtml("#B4372F");
        public static readonly Color DangerBg = ColorTranslator.FromHtml("#FBEAEA");
        public static readonly Color DangerBorder = ColorTranslator.FromHtml("#F2C9C9");
        public static readonly Color Field = ColorTranslator.FromHtml("#F3F5F9");
        public static readonly Color FieldBorder = ColorTranslator.FromHtml("#DFE4EE");
        public static readonly Color Track = ColorTranslator.FromHtml("#E3E8F1");
        public static readonly Color LogTx = ColorTranslator.FromHtml("#0F766E");
        public static readonly Color LogRx = ColorTranslator.FromHtml("#B45309");
        public static readonly Color LogErr = ColorTranslator.FromHtml("#B4372F");
        public static readonly Color SegmentBg = ColorTranslator.FromHtml("#EEF2F9");

        public static float Scale = 1f;

        public static int S(float value)
        {
            return (int)Math.Round(value * Scale, MidpointRounding.AwayFromZero);
        }

        public static SizeF SF(float w, float h)
        {
            return new SizeF(w * Scale, h * Scale);
        }

        private static string _uiFamily;
        private static string _monoFamily;
        private static readonly Dictionary<string, Font> Cache = new Dictionary<string, Font>();

        public static string UiFamily
        {
            get
            {
                if (_uiFamily == null)
                {
                    _uiFamily = FirstAvailable(
                        "Microsoft YaHei UI", "Microsoft YaHei",
                        "Microsoft JhengHei UI", "Microsoft JhengHei",
                        "SimSun", "Segoe UI", "Arial");
                }
                return _uiFamily;
            }
        }

        /// <summary>等宽字体：日志、模板编辑、LCD 数字。</summary>
        public static string MonoFamily
        {
            get
            {
                if (_monoFamily == null)
                {
                    _monoFamily = FirstAvailable("Consolas", "Courier New", "Lucida Console", "Courier");
                }
                return _monoFamily;
            }
        }

        public static Font Ui(float size, bool bold = false)
        {
            return Get(UiFamily, size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        public static Font Mono(float size, bool bold = false)
        {
            return Get(MonoFamily, size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        public static Font Get(string family, float size, FontStyle style)
        {
            float px = size * Scale;
            string key = family + "|" + px.ToString("0.##") + "|" + (int)style;
            Font f;
            if (!Cache.TryGetValue(key, out f))
            {
                try
                {
                    f = new Font(family, px, style, GraphicsUnit.Pixel);
                }
                catch (ArgumentException)
                {
                    f = new Font(FontFamily.GenericSansSerif, px, style, GraphicsUnit.Pixel);
                }
                Cache[key] = f;
            }
            return f;
        }

        public static void ResetFontCache()
        {
            Cache.Clear();
        }

        private static string FirstAvailable(params string[] candidates)
        {
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var col = new InstalledFontCollection())
                {
                    foreach (var f in col.Families) installed.Add(f.Name);
                }
            }
            catch
            {
                // 拿不到字体列表就直接用第一个候选
                return candidates[0];
            }

            foreach (var c in candidates)
            {
                if (installed.Contains(c)) return c;
            }
            return candidates[candidates.Length - 1];
        }
    }

    /// <summary>圆角矩形路径（所有自绘控件共用）。</summary>
    internal static class Shape
    {
        public static System.Drawing.Drawing2D.GraphicsPath Round(Rectangle r, int radius)
        {
            var path = new System.Drawing.Drawing2D.GraphicsPath();
            if (radius <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            int d = Math.Max(1, radius * 2);
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
