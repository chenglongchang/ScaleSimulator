using System;
using System.Globalization;
using System.Text;

namespace ScaleSimulator.Core
{
    /// <summary>
    /// 输出模板渲染。语法：
    ///   {NAME}   {NAME,width}   {NAME:format}   {NAME,width:format}
    ///   width 为正右对齐、为负左对齐；format 为 .NET 数字格式串。
    ///   转义：\\  \r  \n  \t  \0  \xHH
    /// 未知变量原样保留（写模板时立刻看得见拼错的地方）。
    /// </summary>
    public static class TemplateEngine
    {
        /// <summary>
        /// 渲染模板。
        /// </summary>
        /// <param name="template">模板文本</param>
        /// <param name="resolve">(变量名大写, 格式串) → 文本</param>
        /// <param name="checksum">(已渲染的前缀文本, 格式串) → 校验和文本；可为 null</param>
        public static string Render(
            string template,
            Func<string, string, string> resolve,
            Func<string, string, string> checksum)
        {
            if (string.IsNullOrEmpty(template)) return string.Empty;

            var sb = new StringBuilder(template.Length + 16);
            int i = 0;
            while (i < template.Length)
            {
                char c = template[i];

                if (c == '\\')
                {
                    i = AppendEscape(template, i, sb);
                    continue;
                }

                if (c == '{')
                {
                    int close = template.IndexOf('}', i + 1);
                    if (close > i)
                    {
                        string body = template.Substring(i + 1, close - i - 1);
                        if (body.IndexOf('{') < 0)
                        {
                            AppendToken(body, sb, resolve, checksum);
                            i = close + 1;
                            continue;
                        }
                    }
                }

                sb.Append(c);
                i++;
            }

            return sb.ToString();
        }

        private static void AppendToken(
            string body,
            StringBuilder sb,
            Func<string, string, string> resolve,
            Func<string, string, string> checksum)
        {
            string expr = body;
            string format = null;

            int colon = body.IndexOf(':');
            if (colon >= 0)
            {
                expr = body.Substring(0, colon);
                format = body.Substring(colon + 1);
            }

            string name = expr;
            string widthText = null;
            int comma = expr.IndexOf(',');
            if (comma >= 0)
            {
                name = expr.Substring(0, comma);
                widthText = expr.Substring(comma + 1);
            }

            name = (name ?? string.Empty).Trim().ToUpperInvariant();

            string value;
            if (name == "CS")
            {
                value = checksum == null ? string.Empty : (checksum(sb.ToString(), format) ?? string.Empty);
            }
            else
            {
                value = resolve == null ? null : resolve(name, format);
                if (value == null)
                {
                    // 未知变量：原样输出，方便在预览里看出拼错
                    sb.Append('{').Append(body).Append('}');
                    return;
                }
            }

            sb.Append(Pad(value, widthText));
        }

        public static string Pad(string value, string widthText)
        {
            if (string.IsNullOrEmpty(widthText)) return value;

            int width;
            if (!int.TryParse(widthText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out width) || width == 0)
                return value;

            value = value ?? string.Empty;
            int abs = Math.Abs(width);
            if (value.Length >= abs) return value;
            return width > 0 ? value.PadLeft(abs) : value.PadRight(abs);
        }

        private static int AppendEscape(string t, int i, StringBuilder sb)
        {
            if (i + 1 >= t.Length)
            {
                sb.Append('\\');
                return i + 1;
            }

            char e = t[i + 1];
            switch (e)
            {
                case 'r': sb.Append('\r'); return i + 2;
                case 'n': sb.Append('\n'); return i + 2;
                case 't': sb.Append('\t'); return i + 2;
                case '0': sb.Append('\0'); return i + 2;
                case '\\': sb.Append('\\'); return i + 2;
                case 'x':
                case 'X':
                    {
                        int j = i + 2;
                        int value = 0;
                        int digits = 0;
                        while (j < t.Length && digits < 2 && IsHex(t[j]))
                        {
                            value = value * 16 + HexValue(t[j]);
                            j++;
                            digits++;
                        }
                        if (digits > 0)
                        {
                            sb.Append((char)value);
                            return j;
                        }
                        sb.Append('\\').Append(e);
                        return i + 2;
                    }
                default:
                    sb.Append('\\').Append(e);
                    return i + 2;
            }
        }

        private static bool IsHex(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        }

        private static int HexValue(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            return c - 'A' + 10;
        }

        /// <summary>把转义序列提前展开，用于界面预览里显示成 \r\n 这样的可读形式。</summary>
        public static string EscapeForPreview(string text)
        {
            if (text == null) return string.Empty;
            var sb = new StringBuilder(text.Length + 8);
            foreach (char c in text)
            {
                switch (c)
                {
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\0': sb.Append("\\0"); break;
                    default:
                        if (c < 0x20 || c == 0x7F)
                            sb.Append("\\x").Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
