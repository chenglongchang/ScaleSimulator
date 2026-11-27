using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace ScaleSimulator.Core
{
    /// <summary>com0com 端口对。</summary>
    internal sealed class Com0ComPair
    {
        public int Index;
        public string PortA;
        public string PortB;

        public override string ToString()
        {
            return (PortA ?? "?") + "  ↔  " + (PortB ?? "?");
        }
    }

    /// <summary>
    /// com0com（null-modem emulator）的命令行封装。
    /// 程序本身不创建串口——Windows 的 COM 口只能由内核态驱动产生，
    /// 这里只负责检测系统里是否装了 com0com，并调用它的 setupc.exe 建/删端口对。
    /// </summary>
    internal static class Com0Com
    {
        public const string DownloadUrl = "https://sourceforge.net/projects/com0com/";

        private static readonly string[] CandidatePaths =
        {
            @"C:\Program Files (x86)\com0com\setupc.exe",
            @"C:\Program Files\com0com\setupc.exe"
        };

        private static string _setupc;
        private static bool _probed;

        /// <summary>每成功建/删一次端口对就 +1，界面据此判断要不要刷新端口列表。</summary>
        public static int ChangeCounter { get; private set; }

        /// <summary>最近一次成功创建的那一端（供主界面自动选中）。</summary>
        public static string LastCreatedPort { get; set; }

        /// <summary>最近一次 setupc list 的原始输出（排查用）。</summary>
        public static string LastRawList { get; private set; }

        public static string SetupcPath
        {
            get { Probe(); return _setupc; }
        }

        public static bool IsInstalled
        {
            get { return !string.IsNullOrEmpty(SetupcPath); }
        }

        public static string Version
        {
            get
            {
                if (!IsInstalled) return null;
                try { return FileVersionInfo.GetVersionInfo(_setupc).FileVersion; }
                catch { return null; }
            }
        }

        /// <summary>
        /// com0com 驱动服务的状态（RUNNING / STOPPED / 空字符串表示查不到）。
        /// 端口对"建了但打不开"最常见的原因就是这个驱动没加载成功。
        /// </summary>
        public static string DriverState
        {
            get
            {
                try
                {
                    var psi = new ProcessStartInfo("sc.exe", "query com0com")
                    {
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };
                    using (Process p = Process.Start(psi))
                    {
                        if (p == null) return null;
                        string text = p.StandardOutput.ReadToEnd();
                        p.WaitForExit(5000);
                        Match m = Regex.Match(text, @"STATE\s*:\s*\d+\s+([A-Za-z_]+)", RegexOptions.IgnoreCase);
                        return m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
                    }
                }
                catch
                {
                    return null;
                }
            }
        }

        /// <summary>驱动没跑起来时，给用户一句可操作的解释。</summary>
        public static string DriverHint
        {
            get
            {
                string state = DriverState;
                if (string.IsNullOrEmpty(state) || state == "RUNNING") return null;
                return "com0com 驱动当前是 " + state + "（没加载成功）。"
                     + "在 Windows 10/11 上最常见的原因是【安全启动（Secure Boot）】拦住了它的驱动签名"
                     + "（系统日志里会出现 0xC0000428 无效映像哈希）。可以："
                     + "① 进 BIOS 关掉 Secure Boot 后重启；② 换 com0com 2.2.2.0 的签名版；"
                     + "③ 用两个 USB 转串口模块交叉连接（最稳，不依赖任何驱动）。";
            }
        }

        /// <summary>清掉探测缓存，下次重新找。</summary>
        public static void Refresh()
        {
            _probed = false;
            _setupc = null;
        }

        private static void Probe()
        {
            if (_probed) return;
            _probed = true;

            // 1) 环境变量可指定（便携部署或自定义安装路径）
            string env = Environment.GetEnvironmentVariable("SCALESIM_COM0COM");
            if (!string.IsNullOrEmpty(env))
            {
                try
                {
                    string full = Directory.Exists(env) ? Path.Combine(env, "setupc.exe") : env;
                    if (File.Exists(full)) { _setupc = full; return; }
                }
                catch { }
            }

            // 2) 默认安装位置
            foreach (string p in CandidatePaths)
            {
                try
                {
                    if (File.Exists(p)) { _setupc = p; return; }
                }
                catch { }
            }

            // 3) PATH 里找
            try
            {
                string path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                foreach (string dir in path.Split(';'))
                {
                    string d = dir.Trim();
                    if (d.Length == 0) continue;
                    string full;
                    try { full = Path.Combine(d, "setupc.exe"); }
                    catch { continue; }
                    if (File.Exists(full)) { _setupc = full; return; }
                }
            }
            catch { }
        }

        /// <summary>列出系统里已有的端口对。</summary>
        public static List<Com0ComPair> ListPairs(out string error)
        {
            error = null;
            var empty = new List<Com0ComPair>();
            if (!IsInstalled)
            {
                error = "未检测到 com0com";
                return empty;
            }

            // setupc.exe 的清单要求管理员权限（连 list 都要 UAC），
            // 所以优先直接读注册表：Root\com0com\<实例> 的 Device Parameters\PortNum 是端口对序号，
            // 建过/改过名的端口对在 FriendlyName 里带着 "(COM3 <-> COM4)"。
            List<Com0ComPair> fromRegistry = ListFromRegistry();
            if (fromRegistry.Count > 0)
            {
                LastRawList = "(从注册表读取，共 " + fromRegistry.Count.ToString(CultureInfo.InvariantCulture) + " 对)";
                return fromRegistry;
            }

            string output;
            int code;
            try
            {
                output = Run("list", false, out code);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return empty;
            }

            LastRawList = output;
            return ParseList(output);
        }

        /// <summary>直接从注册表枚举 com0com 的端口对（不需要管理员权限）。</summary>
        internal static List<Com0ComPair> ListFromRegistry()
        {
            var list = new List<Com0ComPair>();
            try
            {
                using (Microsoft.Win32.RegistryKey root =
                    Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\Root\com0com"))
                {
                    if (root == null) return list;

                    string[] names = root.GetSubKeyNames();
                    Array.Sort(names, StringComparer.OrdinalIgnoreCase);

                    foreach (string name in names)
                    {
                        using (Microsoft.Win32.RegistryKey key = root.OpenSubKey(name))
                        {
                            if (key == null) continue;

                            int index;
                            object portNum = null;
                            using (Microsoft.Win32.RegistryKey dp = key.OpenSubKey("Device Parameters"))
                            {
                                if (dp != null) portNum = dp.GetValue("PortNum");
                            }

                            string portText = Convert.ToString(portNum, CultureInfo.InvariantCulture);
                            if (portNum == null ||
                                !int.TryParse(portText, NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
                            {
                                if (!int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) continue;
                            }

                            string friendly = key.GetValue("FriendlyName") as string;
                            var pair = new Com0ComPair { Index = index };
                            string a, b;
                            if (ParsePortsFromName(friendly, out a, out b))
                            {
                                pair.PortA = a;
                                pair.PortB = b;
                            }
                            else
                            {
                                // 没改过名的一对，系统里就叫 CNCA<n> / CNCB<n>
                                pair.PortA = "CNCA" + index.ToString(CultureInfo.InvariantCulture);
                                pair.PortB = "CNCB" + index.ToString(CultureInfo.InvariantCulture);
                            }

                            list.Add(pair);
                        }
                    }
                }
            }
            catch
            {
                // 读注册表失败就返回空，由调用方退回 setupc list
            }

            list.Sort(delegate (Com0ComPair x, Com0ComPair y) { return x.Index.CompareTo(y.Index); });
            return list;
        }

        /// <summary>从设备 FriendlyName 里抠端口名，如 "(COM3 &lt;-&gt; COM4)"。</summary>
        internal static bool ParsePortsFromName(string friendlyName, out string portA, out string portB)
        {
            portA = null;
            portB = null;
            if (string.IsNullOrEmpty(friendlyName)) return false;

            Match m = Regex.Match(friendlyName, @"\(\s*(COM\d+)\s*<->\s*(COM\d+)\s*\)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                portA = m.Groups[1].Value.ToUpperInvariant();
                portB = m.Groups[2].Value.ToUpperInvariant();
                return true;
            }

            // 也有写成 "(CNCA0 <-> CNCB0)" 的
            m = Regex.Match(friendlyName, @"\(\s*(CNC[AB]\d+)\s*<->\s*(CNC[AB]\d+)\s*\)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                portA = m.Groups[1].Value;
                portB = m.Groups[2].Value;
                return true;
            }

            return false;
        }

        /// <summary>解析 setupc list 的输出（形如 "CNCA0 PortName=COM5"）。</summary>
        internal static List<Com0ComPair> ParseList(string output)
        {
            var strict = ParseStrict(output);
            if (strict.Count > 0) return strict;
            return ParseLoose(output);
        }

        private static List<Com0ComPair> ParseStrict(string output)
        {
            var result = new List<Com0ComPair>();
            if (string.IsNullOrEmpty(output)) return result;

            var byIndex = new Dictionary<int, Com0ComPair>();
            foreach (string raw in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Match m = Regex.Match(raw.Trim(), @"^CNC([AB])(\d+)\s+(.*)$", RegexOptions.IgnoreCase);
                if (!m.Success) continue;

                string side = m.Groups[1].Value.ToUpperInvariant();
                int index;
                if (!int.TryParse(m.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) continue;

                Com0ComPair pair;
                if (!byIndex.TryGetValue(index, out pair))
                {
                    pair = new Com0ComPair { Index = index };
                    byIndex[index] = pair;
                }

                string port = MatchValue(m.Groups[3].Value, "PortName");
                if (side == "A") pair.PortA = port;
                else pair.PortB = port;
            }

            var keys = new List<int>(byIndex.Keys);
            keys.Sort();
            foreach (int k in keys) result.Add(byIndex[k]);
            return result;
        }

        /// <summary>
        /// 兜底解析：某些版本/语言环境下 setupc list 不带 CNCA0 前缀，
        /// 只输出一串 "PortName=COM5"。这时按出现顺序两两配对。
        /// </summary>
        private static List<Com0ComPair> ParseLoose(string output)
        {
            var result = new List<Com0ComPair>();
            if (string.IsNullOrEmpty(output)) return result;

            var ports = new List<string>();
            foreach (string raw in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string port = MatchValue(raw, "PortName");
                if (!string.IsNullOrEmpty(port) && port != "COM#") ports.Add(port);
            }

            for (int i = 0; i < ports.Count; i += 2)
            {
                var pair = new Com0ComPair { Index = i / 2, PortA = ports[i] };
                if (i + 1 < ports.Count) pair.PortB = ports[i + 1];
                result.Add(pair);
            }
            return result;
        }

        /// <summary>创建一对端口（需要管理员权限，会弹 UAC）。</summary>
        public static bool CreatePair(string portA, string portB, out string error)
        {
            error = null;
            if (!IsInstalled)
            {
                error = "未检测到 com0com，请先安装。";
                return false;
            }

            int code;
            try
            {
                Run("install PortName=" + portA + " PortName=" + portB, true, out code);
            }
            catch (Win32Exception ex)
            {
                // 1223 = 用户在 UAC 里点了取消
                error = ex.NativeErrorCode == 1223
                    ? "已取消管理员授权，未做任何更改。"
                    : ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }

            if (code != 0)
            {
                error = "com0com 返回代码 " + code.ToString(CultureInfo.InvariantCulture) + "，创建失败。";
                return false;
            }

            ChangeCounter++;
            LastCreatedPort = portA;
            return true;
        }

        /// <summary>删除第 index 号端口对（需要管理员权限，会弹 UAC）。</summary>
        public static bool RemovePair(int index, out string error)
        {
            error = null;
            if (!IsInstalled)
            {
                error = "未检测到 com0com，请先安装。";
                return false;
            }

            int code;
            try
            {
                Run("remove " + index.ToString(CultureInfo.InvariantCulture), true, out code);
            }
            catch (Win32Exception ex)
            {
                error = ex.NativeErrorCode == 1223
                    ? "已取消管理员授权，未做任何更改。"
                    : ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }

            if (code != 0)
            {
                error = "com0com 返回代码 " + code.ToString(CultureInfo.InvariantCulture) + "，删除失败。";
                return false;
            }

            ChangeCounter++;
            return true;
        }

        /// <summary>挑两个没被占用的端口名。</summary>
        public static void SuggestPorts(ICollection<string> used, out string portA, out string portB)
        {
            var busy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (used != null)
            {
                foreach (string u in used)
                    if (!string.IsNullOrEmpty(u)) busy.Add(u);
            }

            var free = new List<string>(2);
            for (int n = 3; n <= 99 && free.Count < 2; n++)
            {
                string name = "COM" + n.ToString(CultureInfo.InvariantCulture);
                if (!busy.Contains(name)) free.Add(name);
            }

            if (free.Count < 2)
            {
                portA = "COM40";
                portB = "COM41";
                return;
            }
            portA = free[0];
            portB = free[1];
        }

        private static string Run(string args, bool elevated, out int exitCode)
        {
            exitCode = -1;
            string exe = SetupcPath;
            if (string.IsNullOrEmpty(exe)) return string.Empty;

            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = elevated,
                CreateNoWindow = !elevated,
                RedirectStandardOutput = !elevated,
                RedirectStandardError = !elevated
            };
            if (elevated) psi.Verb = "runas";

            try
            {
                psi.WorkingDirectory = Path.GetDirectoryName(exe) ?? string.Empty;
            }
            catch { }

            using (var p = Process.Start(psi))
            {
                if (p == null) return string.Empty;

                string output = string.Empty;
                if (!elevated)
                {
                    output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                }

                p.WaitForExit(120000);
                exitCode = p.HasExited ? p.ExitCode : -1;
                return output;
            }
        }

        private static string MatchValue(string text, string key)
        {
            Match m = Regex.Match(text, key + @"\s*=\s*([^,\s]+)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }
    }
}
