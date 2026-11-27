using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ScaleSimulator.Core
{
    public enum ChecksumKind
    {
        None = 0,
        Xor = 1,
        Sum = 2
    }

    /// <summary>一次发送时看到的所有数据，模板从这里取值。</summary>
    public sealed class WeightSnapshot
    {
        public ScaleSpec Spec;
        public decimal NetG;
        public decimal GrossG;
        public decimal TareG;
        public bool Stable;
        public bool Overload;
        public DateTime Time = DateTime.Now;
        public long Sequence;

        public string StableText = "ST";
        public string UnstableText = "US";
        public string OverloadText = "OL";
    }

    /// <summary>
    /// 一条输出配置（= 一个"协议档位"）。模板 + 编码 + 校验 + 默认间隔。
    /// 内置预设和用户自定义走同一套结构，可增删、可导入导出。
    /// </summary>
    public sealed class OutputProfile
    {
        public string Name { get; set; }
        public string Template { get; set; }
        public string EncodingName { get; set; }
        public ChecksumKind Checksum { get; set; }
        public int IntervalMs { get; set; }

        public OutputProfile()
        {
            Name = "通用 ST,GS";
            Template = "ST,GS,{W}{U}\\r\\n";
            EncodingName = "ASCII";
            Checksum = ChecksumKind.None;
            IntervalMs = 500;
        }

        public OutputProfile(string name, string template, string encodingName, ChecksumKind checksum, int intervalMs)
        {
            Name = name;
            Template = template;
            EncodingName = encodingName;
            Checksum = checksum;
            IntervalMs = intervalMs;
        }

        public OutputProfile Clone()
        {
            return new OutputProfile(Name, Template, EncodingName, Checksum, IntervalMs);
        }

        public static List<OutputProfile> BuiltinProfiles()
        {
            return new List<OutputProfile>
            {
                new OutputProfile("通用 ST,GS", "ST,GS,{W}{U}\\r\\n", "ASCII", ChecksumKind.None, 500),
                new OutputProfile("纯数值", "{W}\\r\\n", "ASCII", ChecksumKind.None, 500),
                new OutputProfile("带单位文本", "重量: {W} {U}\\r\\n", "UTF-8", ChecksumKind.None, 500),
                new OutputProfile("简易 JSON", "{\"w\":{W},\"u\":\"{U}\",\"stable\":{STABLE}}\\r\\n", "UTF-8", ChecksumKind.None, 500),
                new OutputProfile("带校验和", "\\x02{W}\\x03{CS}\\r\\n", "ASCII", ChecksumKind.Xor, 500)
            };
        }
    }

    public interface IProtocolFormatter
    {
        byte[] Format(WeightSnapshot snapshot, OutputProfile profile);
        string RenderText(WeightSnapshot snapshot, OutputProfile profile);
    }

    /// <summary>
    /// v1 唯一的实现：变量模板。将来要对接某个品牌秤的二进制帧/固定长度帧时，
    /// 加一个实现类即可，界面和串口层都不用动。
    /// </summary>
    public sealed class TemplateFormatter : IProtocolFormatter
    {
        public string RenderText(WeightSnapshot s, OutputProfile p)
        {
            if (s == null || p == null) return string.Empty;

            return TemplateEngine.Render(
                p.Template,
                (name, format) => Resolve(name, format, s),
                (prefix, format) => ChecksumText(prefix, p, format));
        }

        public byte[] Format(WeightSnapshot s, OutputProfile p)
        {
            string text = RenderText(s, p);
            return Encode(text, p.EncodingName);
        }

        private static string Resolve(string name, string format, WeightSnapshot s)
        {
            switch (name)
            {
                case "W":
                    return s.Overload ? s.OverloadText : s.Spec.FormatGrams(s.NetG, format);
                case "GW":
                    return s.Overload ? s.OverloadText : s.Spec.FormatGrams(s.GrossG, format);
                case "TW":
                    return s.Spec.FormatGrams(s.TareG, format);
                case "S":
                    return s.Stable ? s.StableText : s.UnstableText;
                case "STABLE":
                    return s.Stable ? "1" : "0";
                case "U":
                    return s.Spec.UnitText;
                case "T":
                    return s.Time.ToString(string.IsNullOrEmpty(format) ? "HH:mm:ss.fff" : format, CultureInfo.InvariantCulture);
                case "D":
                    return s.Time.ToString(string.IsNullOrEmpty(format) ? "yyyy-MM-dd" : format, CultureInfo.InvariantCulture);
                case "N":
                    return s.Sequence.ToString(string.IsNullOrEmpty(format) ? "D6" : format, CultureInfo.InvariantCulture);
                case "MAX":
                    return s.Spec.FormatGrams(s.Spec.CapacityG, format);
                case "DIV":
                    return s.Spec.DivisionG.ToString("0.####", CultureInfo.InvariantCulture);
                default:
                    return null; // 未知变量 → 原样保留
            }
        }

        private static string ChecksumText(string prefix, OutputProfile p, string format)
        {
            if (p.Checksum == ChecksumKind.None) return string.Empty;

            byte[] bytes = Encode(prefix ?? string.Empty, p.EncodingName);
            int acc = 0;
            foreach (byte b in bytes)
                acc = p.Checksum == ChecksumKind.Xor ? acc ^ b : (acc + b) & 0xFF;

            string fmt = string.IsNullOrEmpty(format) ? "X2" : format;
            try
            {
                return acc.ToString(fmt, CultureInfo.InvariantCulture);
            }
            catch (FormatException)
            {
                return acc.ToString("X2", CultureInfo.InvariantCulture);
            }
        }

        public static byte[] Encode(string text, string encodingName)
        {
            return TextEncodings.Get(encodingName).GetBytes(text ?? string.Empty);
        }
    }

    /// <summary>串口/输出用到的编码。GBK 与 Big5 在 .NET Framework 里是系统自带代码页。</summary>
    public static class TextEncodings
    {
        public const string Ascii = "ASCII";
        public const string Utf8 = "UTF-8";
        public const string Gbk = "GBK";
        public const string Big5 = "Big5";
        public const string Ansi = "ANSI";

        public static readonly string[] Names = { Ascii, Utf8, Gbk, Big5, Ansi };

        private static Encoding _gbk;
        private static Encoding _big5;

        public static Encoding Get(string name)
        {
            switch ((name ?? Ascii).Trim().ToUpperInvariant())
            {
                case "UTF-8":
                case "UTF8":
                    return new UTF8Encoding(false);
                case "GBK":
                case "GB2312":
                case "GB18030":
                case "936":
                    return _gbk ?? (_gbk = SafeEncoding(936, "GBK"));
                case "BIG5":
                case "950":
                    return _big5 ?? (_big5 = SafeEncoding(950, "Big5"));
                case "ANSI":
                case "DEFAULT":
                    return Encoding.Default;
                default:
                    return Encoding.ASCII;
            }
        }

        private static Encoding SafeEncoding(int codePage, string fallbackName)
        {
            try
            {
                return Encoding.GetEncoding(codePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
            }
            catch (ArgumentException)
            {
                return Encoding.ASCII;
            }
            catch (NotSupportedException)
            {
                return Encoding.ASCII;
            }
        }

        /// <summary>说明某个编码是否可用（界面里灰掉不可用的选项）。</summary>
        public static bool IsAvailable(string name)
        {
            try
            {
                var e = Get(name);
                return e != null;
            }
            catch
            {
                return false;
            }
        }

        public static string GetDisplayName(string name)
        {
            switch ((name ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "UTF-8":
                case "UTF8":
                    return "UTF-8";
                case "GBK":
                    return "GBK";
                case "BIG5":
                    return "Big5";
                case "ANSI":
                    return "ANSI";
                default:
                    return "ASCII";
            }
        }
    }
}
