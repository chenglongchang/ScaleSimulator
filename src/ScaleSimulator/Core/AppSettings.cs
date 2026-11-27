using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace ScaleSimulator.Core
{
    public enum TriggerMode
    {
        Button = 0,
        Continuous = 1,
        OnStable = 2
    }

    /// <summary>
    /// 运行期配置。默认**没有任何持久化**：除非用户在「设置」里勾选"记住本次设置"，
    /// 否则所有参数只存在内存里，关闭程序即恢复默认，exe 零副作用。
    /// 勾选后写入 exe 同目录的 ScaleSimulator.settings.json（不写注册表、不写用户目录）。
    /// </summary>
    public sealed class AppSettings
    {
        public const string StoreFileName = "ScaleSimulator.settings.json";

        /// <summary>设置文件完整路径：exe 所在目录。</summary>
        public static string StorePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, StoreFileName); }
        }

        /// <summary>是否记住设置（写 exe 同目录的 json）。默认关。</summary>
        public bool Remember = false;

        // 规格
        public decimal CapacityG = ScaleSpec.DefaultCapacityG;
        public decimal DivisionG = ScaleSpec.DefaultDivisionG;
        public string Unit = "g";

        // 仿真
        public double TauMs = 300;
        public double NoisePercent = 30;
        public double StableWindowMs = 300;

        // 串口
        public SerialConfig Serial = new SerialConfig();
        public bool AutoReconnect = true;

        // 输出
        public TriggerMode Trigger = TriggerMode.Continuous;
        public int IntervalMs = 500;
        public string Template = "ST,GS,{W}{U}\\r\\n";
        public string OutputEncoding = "ASCII";
        public ChecksumKind Checksum = ChecksumKind.None;
        public string StableText = "ST";
        public string UnstableText = "US";
        public string OverloadText = "OL";

        // 界面
        public int LogMax = 500;
        public bool HexLog = false;

        public List<OutputProfile> Profiles = OutputProfile.BuiltinProfiles();

        public ScaleSpec CreateSpec()
        {
            return new ScaleSpec(CapacityG, DivisionG,
                string.Equals(Unit, "kg", StringComparison.OrdinalIgnoreCase) ? WeightUnit.Kilogram : WeightUnit.Gram);
        }

        public OutputProfile CreateProfile()
        {
            return new OutputProfile("当前配置", Template, OutputEncoding, Checksum, IntervalMs);
        }

        public void ApplyProfile(OutputProfile p)
        {
            if (p == null) return;
            Template = p.Template;
            OutputEncoding = p.EncodingName;
            Checksum = p.Checksum;
            IntervalMs = p.IntervalMs;
        }

        public AppSettings Clone()
        {
            var c = (AppSettings)MemberwiseClone();
            c.Serial = Serial.Clone();
            c.Profiles = new List<OutputProfile>();
            foreach (var p in Profiles) c.Profiles.Add(p.Clone());
            return c;
        }

        // =================================================================
        //  读写（只在用户勾选"记住本次设置"时才用）
        // =================================================================

        /// <summary>exe 所在目录是否可写（用于勾选时提前提示）。</summary>
        public static bool StoreFolderWritable()
        {
            try
            {
                string dir = Path.GetDirectoryName(StorePath);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
                string probe = Path.Combine(dir, ".scalesim-probe");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool Save(out string error)
        {
            return SaveTo(StorePath, out error);
        }

        public bool SaveTo(string path, out string error)
        {
            error = null;
            try
            {
                var serializer = new DataContractJsonSerializer(typeof(SettingsDto));
                using (var ms = new MemoryStream())
                {
                    serializer.WriteObject(ms, ToDto());
                    File.WriteAllText(path, Encoding.UTF8.GetString(ms.ToArray()), new UTF8Encoding(false));
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "无法写入 " + path + "\r\n（" + ex.GetType().Name + "：" + ex.Message + "）";
                return false;
            }
        }

        public static AppSettings Load()
        {
            return LoadFrom(StorePath);
        }

        public static AppSettings LoadFrom(string path)
        {
            var settings = new AppSettings();
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return settings;
                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return settings;

                var serializer = new DataContractJsonSerializer(typeof(SettingsDto));
                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    var dto = serializer.ReadObject(ms) as SettingsDto;
                    if (dto != null) settings.FromDto(dto);
                }
            }
            catch
            {
                // 文件损坏/格式不认识：直接回到默认值，不报错、不拦启动
            }
            return settings;
        }

        /// <summary>删除设置文件（取消勾选"记住本次设置"时调用）。</summary>
        public static void DeleteStore()
        {
            try
            {
                if (File.Exists(StorePath)) File.Delete(StorePath);
            }
            catch
            {
            }
        }

        // =================================================================
        //  DTO：数字一律按字符串存，避免不同区域设置下小数分隔符不一致
        // =================================================================
        [DataContract]
        private sealed class SettingsDto
        {
            [DataMember(Name = "remember")] public bool Remember;
            [DataMember(Name = "capacityG")] public string CapacityG;
            [DataMember(Name = "divisionG")] public string DivisionG;
            [DataMember(Name = "unit")] public string Unit;
            [DataMember(Name = "tauMs")] public string TauMs;
            [DataMember(Name = "noisePercent")] public string NoisePercent;
            [DataMember(Name = "stableWindowMs")] public string StableWindowMs;
            [DataMember(Name = "port")] public string Port;
            [DataMember(Name = "baud")] public string Baud;
            [DataMember(Name = "dataBits")] public string DataBits;
            [DataMember(Name = "stopBits")] public string StopBits;
            [DataMember(Name = "parity")] public string Parity;
            [DataMember(Name = "handshake")] public string Handshake;
            [DataMember(Name = "serialEncoding")] public string SerialEncoding;
            [DataMember(Name = "autoReconnect")] public bool AutoReconnect;
            [DataMember(Name = "trigger")] public string Trigger;
            [DataMember(Name = "intervalMs")] public string IntervalMs;
            [DataMember(Name = "template")] public string Template;
            [DataMember(Name = "outputEncoding")] public string OutputEncoding;
            [DataMember(Name = "checksum")] public string Checksum;
            [DataMember(Name = "stableText")] public string StableText;
            [DataMember(Name = "unstableText")] public string UnstableText;
            [DataMember(Name = "overloadText")] public string OverloadText;
            [DataMember(Name = "logMax")] public string LogMax;
            [DataMember(Name = "hexLog")] public bool HexLog;
        }

        private SettingsDto ToDto()
        {
            return new SettingsDto
            {
                Remember = Remember,
                CapacityG = S(CapacityG),
                DivisionG = S(DivisionG),
                Unit = Unit,
                TauMs = D(TauMs),
                NoisePercent = D(NoisePercent),
                StableWindowMs = D(StableWindowMs),
                Port = Serial.PortName,
                Baud = Serial.BaudRate.ToString(CultureInfo.InvariantCulture),
                DataBits = Serial.DataBits.ToString(CultureInfo.InvariantCulture),
                StopBits = D((int)Serial.StopBits),
                Parity = Serial.Parity.ToString(),
                Handshake = Serial.Handshake.ToString(),
                SerialEncoding = Serial.EncodingName,
                AutoReconnect = AutoReconnect,
                Trigger = Trigger.ToString(),
                IntervalMs = IntervalMs.ToString(CultureInfo.InvariantCulture),
                Template = Template,
                OutputEncoding = OutputEncoding,
                Checksum = Checksum.ToString(),
                StableText = StableText,
                UnstableText = UnstableText,
                OverloadText = OverloadText,
                LogMax = LogMax.ToString(CultureInfo.InvariantCulture),
                HexLog = HexLog
            };
        }

        private void FromDto(SettingsDto dto)
        {
            Remember = dto.Remember;

            decimal capacity, division;
            if (Dec(dto.CapacityG, out capacity) && capacity > 0) CapacityG = capacity;
            if (Dec(dto.DivisionG, out division) && division > 0) DivisionG = division;
            if (!string.IsNullOrEmpty(dto.Unit)) Unit = dto.Unit;

            double tau, noise, stableWindow;
            if (Dbl(dto.TauMs, out tau) && tau >= 0) TauMs = Clamp(tau, 0, 10000);
            if (Dbl(dto.NoisePercent, out noise)) NoisePercent = Clamp(noise, 0, 100);
            if (Dbl(dto.StableWindowMs, out stableWindow)) StableWindowMs = Clamp(stableWindow, 0, 10000);

            if (dto.Port != null) Serial.PortName = dto.Port;
            int baud;
            if (int.TryParse(dto.Baud, NumberStyles.Integer, CultureInfo.InvariantCulture, out baud) && baud > 0) Serial.BaudRate = baud;
            int bits;
            if (int.TryParse(dto.DataBits, NumberStyles.Integer, CultureInfo.InvariantCulture, out bits) && bits >= 5 && bits <= 8) Serial.DataBits = bits;
            int stopBits;
            if (int.TryParse(dto.StopBits, NumberStyles.Integer, CultureInfo.InvariantCulture, out stopBits))
                Serial.StopBits = stopBits == 2 ? System.IO.Ports.StopBits.Two
                    : stopBits == 3 ? System.IO.Ports.StopBits.OnePointFive
                    : System.IO.Ports.StopBits.One;
            System.IO.Ports.Parity parity;
            if (!string.IsNullOrEmpty(dto.Parity) && Enum.TryParse(dto.Parity, true, out parity)) Serial.Parity = parity;
            System.IO.Ports.Handshake handshake;
            if (!string.IsNullOrEmpty(dto.Handshake) && Enum.TryParse(dto.Handshake, true, out handshake)) Serial.Handshake = handshake;
            if (!string.IsNullOrEmpty(dto.SerialEncoding)) Serial.EncodingName = dto.SerialEncoding;
            AutoReconnect = dto.AutoReconnect;

            TriggerMode trigger;
            if (!string.IsNullOrEmpty(dto.Trigger) && Enum.TryParse(dto.Trigger, true, out trigger)) Trigger = trigger;
            int interval;
            if (int.TryParse(dto.IntervalMs, NumberStyles.Integer, CultureInfo.InvariantCulture, out interval))
                IntervalMs = (int)Clamp(interval, 10, 60000);
            if (dto.Template != null) Template = dto.Template;
            if (!string.IsNullOrEmpty(dto.OutputEncoding)) OutputEncoding = dto.OutputEncoding;
            ChecksumKind checksum;
            if (!string.IsNullOrEmpty(dto.Checksum) && Enum.TryParse(dto.Checksum, true, out checksum)) Checksum = checksum;
            if (dto.StableText != null) StableText = dto.StableText;
            if (dto.UnstableText != null) UnstableText = dto.UnstableText;
            if (dto.OverloadText != null) OverloadText = dto.OverloadText;
            int logMax;
            if (int.TryParse(dto.LogMax, NumberStyles.Integer, CultureInfo.InvariantCulture, out logMax))
                LogMax = (int)Clamp(logMax, 50, 5000);
            HexLog = dto.HexLog;

            // 规格可能被改坏（不能整除等），校验不过就回默认
            string error;
            if (!CreateSpec().Validate(out error))
            {
                CapacityG = ScaleSpec.DefaultCapacityG;
                DivisionG = ScaleSpec.DefaultDivisionG;
                Unit = "g";
            }
            if (!TextEncodings.IsAvailable(Serial.EncodingName)) Serial.EncodingName = TextEncodings.Ascii;
            if (!TextEncodings.IsAvailable(OutputEncoding)) OutputEncoding = TextEncodings.Ascii;
        }

        private static string S(decimal value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static string D(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string D(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static bool Dec(string text, out decimal value)
        {
            return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool Dbl(string text, out double value)
        {
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static double Clamp(double value, double min, double max)
        {
            return value < min ? min : (value > max ? max : value);
        }
    }
}
