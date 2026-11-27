using System;
using System.Globalization;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Ports;
using System.Text;
using System.Threading;
using ScaleSimulator.Core;

// 自检程序：直接编译 Core 层源码，验证规格/模板/编码/仿真/串口 五条链路。
internal static class SelfTest
{
    private static int _failed;
    private static int _passed;

    private static void Check(string name, bool ok, string detail)
    {
        if (ok) { _passed++; Console.WriteLine("  PASS  " + name); }
        else { _failed++; Console.WriteLine("  FAIL  " + name + (string.IsNullOrEmpty(detail) ? "" : "  ->  " + detail)); }
    }

    private static void Eq(string name, string expected, string actual)
    {
        Check(name, expected == actual, "expected [" + expected + "] actual [" + actual + "]");
    }

    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine("== 1. 规格与格式化 ==");
        TestSpec();

        Console.WriteLine("== 2. 模板引擎 ==");
        TestTemplate();

        Console.WriteLine("== 3. 编码 ==");
        TestEncoding();

        Console.WriteLine("== 4. 重量仿真 ==");
        TestSimulator();

        Console.WriteLine("== 5. 设置持久化 ==");
        TestSettings();

        Console.WriteLine("== 6. 串口收发（需要成对虚拟串口）==");
        TestSerial();

        Console.WriteLine("== 7. com0com 集成 ==");
        TestCom0Com();

        Console.WriteLine();
        Console.WriteLine("通过 " + _passed + " 项，失败 " + _failed + " 项");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestSpec()
    {
        var spec = new ScaleSpec { CapacityG = 5000m, DivisionG = 0.01m, Unit = WeightUnit.Gram };
        string error;
        Check("默认 5kg/0.01g 规格合法", spec.Validate(out error), error);
        Eq("g 单位小数位", "2", spec.Decimals.ToString());
        Eq("g 单位格式 2345.67", "2345.67", spec.FormatGrams(2345.67m));
        Eq("g 单位量化 2345.674 -> 2345.67", "2345.67", spec.FormatGrams(2345.674m));

        var kg = new ScaleSpec { CapacityG = 5000m, DivisionG = 0.01m, Unit = WeightUnit.Kilogram };
        Eq("kg 单位小数位", "5", kg.Decimals.ToString());
        Eq("kg 单位格式 2345.67", "2.34567", kg.FormatGrams(2345.67m));

        var bad = new ScaleSpec { CapacityG = 5000m, DivisionG = 0.3m, Unit = WeightUnit.Gram };
        Check("分度值不整除应报错", !bad.Validate(out error), "未报错");

        var heavy = new ScaleSpec { CapacityG = 5000m, DivisionG = 0.01m, Unit = WeightUnit.Gram };
        Eq("超载阈值 = 5000 + 9*0.01", "5000.09", heavy.OverloadG.ToString("0.##"));
    }

    private static void TestTemplate()
    {
        var spec = new ScaleSpec { CapacityG = 5000m, DivisionG = 0.01m, Unit = WeightUnit.Gram };
        var snap = new WeightSnapshot
        {
            Spec = spec,
            NetG = 2345.67m,
            GrossG = 2345.67m,
            TareG = 0m,
            Stable = true,
            Overload = false,
            Time = new DateTime(2026, 11, 27, 20, 30, 1, 113),
            Sequence = 128
        };

        var fmt = new TemplateFormatter();

        var p1 = new OutputProfile { Name = "通用", Template = "ST,GS,{W}{U}\\r\\n", EncodingName = "ASCII", Checksum = ChecksumKind.None };
        Eq("ST,GS 模板", "ST,GS,2345.67g\r\n", fmt.RenderText(snap, p1));

        var p2 = new OutputProfile { Name = "定宽", Template = "{W,10:0.00}|{S}", EncodingName = "ASCII", Checksum = ChecksumKind.None };
        Eq("定宽+格式", "   2345.67|ST", fmt.RenderText(snap, p2));

        var p3 = new OutputProfile { Name = "校验", Template = "\\x02{W}{U}\\x03{CS}", EncodingName = "ASCII", Checksum = ChecksumKind.Xor };
        string withSum = fmt.RenderText(snap, p3);
        Check("XOR 校验和存在", withSum.Length > 10, withSum);

        var p4 = new OutputProfile { Name = "负数", Template = "{W}", EncodingName = "ASCII", Checksum = ChecksumKind.None };
        var negSnap = new WeightSnapshot { Spec = spec, NetG = -12.34m, GrossG = -12.34m, Stable = false };
        Eq("负值输出", "-12.34", fmt.RenderText(negSnap, p4));

        var p5 = new OutputProfile { Name = "皮重", Template = "{W},{TW}", EncodingName = "ASCII", Checksum = ChecksumKind.None };
        var tareSnap = new WeightSnapshot { Spec = spec, NetG = 100m, GrossG = 250m, TareG = 150m, Stable = true };
        Eq("净重/皮重", "100.00,150.00", fmt.RenderText(tareSnap, p5));
    }

    private static void TestEncoding()
    {
        foreach (var name in TextEncodings.Names)
        {
            Encoding enc;
            string why;
            bool ok = true;
            try { enc = TextEncodings.Get(name); Check("编码 " + name + " 可用", enc != null && enc.GetByteCount("A") == 1, ""); }
            catch (Exception ex) { ok = false; why = ex.Message; Check("编码 " + name + " 可用", false, why); }
            if (!ok) continue;
        }

        Encoding gbk = TextEncodings.Get("GBK");
        byte[] gbkBytes = gbk.GetBytes("电子秤");
        Eq("GBK 字节数", "6", gbkBytes.Length.ToString());

        Encoding big5 = TextEncodings.Get("Big5");
        byte[] big5Bytes = big5.GetBytes("電子秤");
        Eq("Big5 字节数", "6", big5Bytes.Length.ToString());
        Eq("Big5 往返", "電子秤", big5.GetString(big5Bytes));

        Encoding utf8 = TextEncodings.Get("UTF-8");
        Eq("UTF-8 往返", "电子秤", utf8.GetString(utf8.GetBytes("电子秤")));
    }

    private static void TestSimulator()
    {
        var spec = new ScaleSpec { CapacityG = 5000m, DivisionG = 0.01m, Unit = WeightUnit.Gram };
        var sim = new WeightSimulator(spec) { TauMs = 300, StableWindowMs = 300, NoiseE = 0 };
        sim.SetNetTarget(2345.67m);

        // 推进 3 秒（每 30ms 一次）
        for (int i = 0; i < 100; i++) sim.Advance(30);
        Eq("稳定后读数", "2345.67", spec.FormatGrams(sim.DisplayNetG));
        Check("稳定后 Stable = true", sim.Stable, "Stable=" + sim.Stable);

        sim.SetNetTarget(1000m);
        sim.Advance(30);
        Check("突变后立刻不稳定", !sim.Stable, "Stable=" + sim.Stable);

        sim.Tare();
        Check("去皮后净重归零", Math.Abs(sim.DisplayNetG) < 0.005m, sim.DisplayNetG.ToString());
        sim.ClearTare();

        var over = new ScaleSpec { CapacityG = 5000m, DivisionG = 0.01m, Unit = WeightUnit.Gram };
        var sim2 = new WeightSimulator(over) { TauMs = 100, StableWindowMs = 200, NoiseE = 0 };
        sim2.ForceNetTarget(5200m);
        for (int i = 0; i < 100; i++) sim2.Advance(30);
        Check("超过量程判定超载", sim2.Overload, "Overload=" + sim2.Overload);
    }

    private static void TestSettings()
    {
        var d = new AppSettings();
        Eq("默认量程 5 kg", "5000", d.CapacityG.ToString(CultureInfo.InvariantCulture));
        Eq("默认分度 0.01 g", "0.01", d.DivisionG.ToString(CultureInfo.InvariantCulture));
        Eq("默认单位 g", "g", d.Unit);
        Eq("默认间隔 500", "500", d.IntervalMs.ToString(CultureInfo.InvariantCulture));
        Eq("默认触发方式", "Continuous", d.Trigger.ToString());
        Eq("默认模板", "ST,GS,{W}{U}\\r\\n", d.Template);
        Eq("默认编码", "ASCII", d.OutputEncoding);
        Eq("默认内置格式数", "5", d.Profiles.Count.ToString());

        var spec = d.CreateSpec();
        Eq("规格沿用默认量程", "5000", spec.CapacityG.ToString(CultureInfo.InvariantCulture));

        // Clone 不能共享可变对象
        var c = d.Clone();
        c.Serial.PortName = "COM9";
        c.Profiles.Add(new OutputProfile("额外", "{W}", "GBK", ChecksumKind.None, 200));
        Eq("Clone 后串口互不影响", "", d.Serial.PortName);
        Check("Clone 后格式列表互不影响", d.Profiles.Count == 5, "原始 " + d.Profiles.Count + " 个");

        d.ApplyProfile(new OutputProfile("切换", "{W}\\r\\n", "UTF-8", ChecksumKind.Xor, 250));
        Eq("应用格式后的模板", "{W}\\r\\n", d.Template);
        Eq("应用格式后的编码", "UTF-8", d.OutputEncoding);
        Eq("应用格式后的校验", "Xor", d.Checksum.ToString());
        Eq("应用格式后的间隔", "250", d.IntervalMs.ToString(CultureInfo.InvariantCulture));

        // 默认不记住：Remember 必须是 false，且此时不写任何文件
        Check("默认不记住设置", !d.Remember, "Remember=" + d.Remember);
        Eq("设置文件名", "ScaleSimulator.settings.json", AppSettings.StoreFileName);

        // 往返：存 → 读 → 逐字段一致
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "scalesim-store-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        string file = System.IO.Path.Combine(dir, AppSettings.StoreFileName);
        try
        {
            var s = new AppSettings();
            s.Remember = true;
            s.CapacityG = 3000m;
            s.DivisionG = 0.5m;
            s.Unit = "kg";
            s.TauMs = 1200;
            s.NoisePercent = 55;
            s.StableWindowMs = 800;
            s.Serial.PortName = "COM7";
            s.Serial.BaudRate = 19200;
            s.Serial.DataBits = 7;
            s.Serial.StopBits = System.IO.Ports.StopBits.Two;
            s.Serial.Parity = System.IO.Ports.Parity.Even;
            s.Serial.Handshake = System.IO.Ports.Handshake.XOnXOff;
            s.Serial.EncodingName = "Big5";
            s.AutoReconnect = false;
            s.Trigger = TriggerMode.OnStable;
            s.IntervalMs = 800;
            s.Template = "{W}kg\\r\\n";
            s.OutputEncoding = "GBK";
            s.Checksum = ChecksumKind.Sum;
            s.StableText = "STB";
            s.UnstableText = "UST";
            s.OverloadText = "OVL";
            s.LogMax = 123;
            s.HexLog = true;

            string saveError;
            Check("保存设置文件", s.SaveTo(file, out saveError), saveError ?? "");
            Check("文件已生成", System.IO.File.Exists(file), file);

            var back = AppSettings.LoadFrom(file);
            Eq("往返 量程", "3000", back.CapacityG.ToString(CultureInfo.InvariantCulture));
            Eq("往返 分度", "0.5", back.DivisionG.ToString(CultureInfo.InvariantCulture));
            Eq("往返 单位", "kg", back.Unit);
            Eq("往返 加料速度", "1200", back.TauMs.ToString(CultureInfo.InvariantCulture));
            Eq("往返 噪声", "55", back.NoisePercent.ToString(CultureInfo.InvariantCulture));
            Eq("往返 稳定判定", "800", back.StableWindowMs.ToString(CultureInfo.InvariantCulture));
            Eq("往返 端口", "COM7", back.Serial.PortName);
            Eq("往返 波特率", "19200", back.Serial.BaudRate.ToString(CultureInfo.InvariantCulture));
            Eq("往返 数据位", "7", back.Serial.DataBits.ToString(CultureInfo.InvariantCulture));
            Eq("往返 停止位", "Two", back.Serial.StopBits.ToString());
            Eq("往返 校验", "Even", back.Serial.Parity.ToString());
            Eq("往返 流控", "XOnXOff", back.Serial.Handshake.ToString());
            Eq("往返 串口编码", "Big5", back.Serial.EncodingName);
            Eq("往返 自动重连", "False", back.AutoReconnect.ToString());
            Eq("往返 触发方式", "OnStable", back.Trigger.ToString());
            Eq("往返 间隔", "800", back.IntervalMs.ToString(CultureInfo.InvariantCulture));
            Eq("往返 模板", "{W}kg\\r\\n", back.Template);
            Eq("往返 输出编码", "GBK", back.OutputEncoding);
            Eq("往返 校验和", "Sum", back.Checksum.ToString());
            Eq("往返 稳定标志", "STB", back.StableText);
            Eq("往返 不稳定标志", "UST", back.UnstableText);
            Eq("往返 超载文本", "OVL", back.OverloadText);
            Eq("往返 日志行数", "123", back.LogMax.ToString(CultureInfo.InvariantCulture));
            Eq("往返 HEX", "True", back.HexLog.ToString());
            Eq("往返 记住开关", "True", back.Remember.ToString());

            // 文件损坏 → 回默认值，不抛异常
            System.IO.File.WriteAllText(file, "{ 这不是 json ", new System.Text.UTF8Encoding(false));
            var broken = AppSettings.LoadFrom(file);
            Eq("损坏文件回默认量程", "5000", broken.CapacityG.ToString(CultureInfo.InvariantCulture));
            Eq("损坏文件回默认模板", "ST,GS,{W}{U}\\r\\n", broken.Template);

            // 非法数值 → 逐项纠正，不让坏值进内存
            System.IO.File.WriteAllText(file,
                "{\"capacityG\":\"-5\",\"divisionG\":\"0\",\"intervalMs\":\"999999\",\"logMax\":\"1\",\"tauMs\":\"abc\",\"unit\":\"kg\"}",
                new System.Text.UTF8Encoding(false));
            var fixedUp = AppSettings.LoadFrom(file);
            Eq("坏量程被纠正", "5000", fixedUp.CapacityG.ToString(CultureInfo.InvariantCulture));
            Eq("坏分度被纠正", "0.01", fixedUp.DivisionG.ToString(CultureInfo.InvariantCulture));
            Eq("过大的间隔被夹到上限", "60000", fixedUp.IntervalMs.ToString(CultureInfo.InvariantCulture));
            Eq("过小的日志行数被夹到下限", "50", fixedUp.LogMax.ToString(CultureInfo.InvariantCulture));
            Eq("坏加料速度保留默认", "300", fixedUp.TauMs.ToString(CultureInfo.InvariantCulture));

            // 不存在文件 → 默认值
            var none = AppSettings.LoadFrom(System.IO.Path.Combine(dir, "nope.json"));
            Eq("无文件时用默认值", "5000", none.CapacityG.ToString(CultureInfo.InvariantCulture));
        }
        finally
        {
            try { System.IO.Directory.Delete(dir, true); } catch { }
        }
    }
    private static void TestSerial()
    {
        string[] ports = SerialLink.AvailablePorts().ToArray();
        Console.WriteLine("  可用端口: " + string.Join(", ", ports));
        if (Array.IndexOf(ports, "COM5") < 0 || Array.IndexOf(ports, "COM6") < 0)
        {
            Console.WriteLine("  跳过串口测试（本机没有 COM5/COM6 虚拟串口对）");
            return;
        }

        var received = new List<byte>();
        var lockObj = new object();
        var peer = new SerialPort("COM6", 9600, Parity.None, 8, StopBits.One);
        peer.ReadTimeout = 1500;
        peer.DataReceived += (s, e) =>
        {
            var buf = new byte[peer.BytesToRead];
            int n = peer.Read(buf, 0, buf.Length);
            lock (lockObj) for (int i = 0; i < n; i++) received.Add(buf[i]);
        };
        peer.Open();

        var link = new SerialLink();
        string error;
        var cfg = new SerialConfig
        {
            PortName = "COM5",
            BaudRate = 9600,
            DataBits = 8,
            StopBits = StopBits.One,
            Parity = Parity.None,
            Handshake = Handshake.None,
            EncodingName = "ASCII"
        };

        int sentCount = 0;
        link.FrameSent += b => Interlocked.Increment(ref sentCount);
        string failure = null;
        link.Failed += msg => failure = msg;

        bool opened = link.Open(cfg, out error);
        Check("打开 COM5", opened, error);
        Check("链路状态 IsOpen", link.IsOpen, "");
        if (!opened)
        {
            peer.Close();
            return;
        }

        byte[] frame = Encoding.ASCII.GetBytes("ST,GS,2345.67g\r\n");
        Check("发送一帧", link.Send(frame), "");

        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 2000)
        {
            lock (lockObj) { if (received.Count >= frame.Length) break; }
            Thread.Sleep(20);
        }

        byte[] got;
        lock (lockObj) got = received.ToArray();
        Eq("COM6 收到字节数", frame.Length.ToString(), got.Length.ToString());
        Eq("COM6 收到内容", "ST,GS,2345.67g\r\n", Encoding.ASCII.GetString(got));
        Eq("FrameSent 事件次数", "1", sentCount.ToString());

        // 连续 5 帧
        lock (lockObj) received.Clear();
        var sw2 = Stopwatch.StartNew();
        for (int i = 1; i <= 5; i++)
        {
            byte[] f = Encoding.ASCII.GetBytes("ST,GS," + (2300 + i) + ".00g\r\n");
            Check("连续帧 " + i + " 入队", link.Send(f), "");
            Thread.Sleep(100);
        }

        sw2.Restart();
        while (sw2.ElapsedMilliseconds < 3000)
        {
            lock (lockObj) { if (received.Count >= 5 * 17) break; }
            Thread.Sleep(30);
        }

        int total;
        lock (lockObj) total = received.Count;
        Eq("连续 5 帧总字节", (16 * 5).ToString(), total.ToString());

        // 占用冲突：再打开一次应失败并给出中文原因
        var link2 = new SerialLink();
        string error2;
        bool opened2 = link2.Open(cfg, out error2);
        Check("重复打开同一端口被拒绝", !opened2, "err=" + error2);
        Check("拒绝原因可读", !string.IsNullOrEmpty(error2), error2);

        link.Close();
        Check("关闭后 IsOpen = false", !link.IsOpen, "");
        peer.Close();

        // 「电脑上没有这个串口」时的行为：不能崩，要给出可读的中文原因
        var ghost = new SerialLink();
        string ghostError;
        var ghostCfg = cfg.Clone();
        ghostCfg.PortName = "COM99";
        bool ghostOpened = ghost.Open(ghostCfg, out ghostError);
        Check("打开不存在的串口被拒绝", !ghostOpened, "err=" + ghostError);
        Check("不存在端口的原因可读", !string.IsNullOrEmpty(ghostError)
            && (ghostError.Contains("无法打开") || ghostError.Contains("不存在") || ghostError.Contains("无效")),
            ghostError);
        Check("不存在端口的提示是中文且不夹生英文", ghostError != null && ghostError.Contains("不存在") && !ghostError.Contains("does not exist"), ghostError);

        // 端口名为空（界面上没有任何串口时的占位状态）也必须被拦住
        var empty = new SerialLink();
        string emptyError;
        var emptyCfg = cfg.Clone();
        emptyCfg.PortName = "";
        Check("空端口名被拦住", !empty.Open(emptyCfg, out emptyError), "err=" + emptyError);
        Check("空端口名提示可读", emptyError != null && emptyError.Contains("请先选择串口"), emptyError);
    }

    private static void TestCom0Com()
    {
        // 解析 setupc list 的输出（真机输出形如 "CNCA0 PortName=COM5"）
        var one = Com0Com.ParseList("CNCA0 PortName=COM5\r\nCNCB0 PortName=COM6\r\n");
        Check("解析一对端口", one.Count == 1, "count=" + one.Count);
        if (one.Count == 1)
        {
            Eq("端口对 A 端", "COM5", one[0].PortA);
            Eq("端口对 B 端", "COM6", one[0].PortB);
            Check("端口对序号", one[0].Index == 0, "index=" + one[0].Index);
            Eq("端口对显示文本", "COM5  ↔  COM6", one[0].ToString());
        }

        // 多对 + 杂行 + RealPortName 附加参数
        var many = Com0Com.ParseList(
            "COM>list\r\n" +
            "CNCA1 PortName=COM20,RealPortName=COM5\r\n" +
            "CNCB1 PortName=COM21\r\n" +
            "\r\n" +
            "CNCA0 PortName=COM#\r\n" +
            "CNCB0 PortName=COM#\r\n");
        Check("解析多对端口", many.Count == 2, "count=" + many.Count);
        if (many.Count == 2)
        {
            Check("按序号排序：0 在前", many[0].Index == 0, "first=" + many[0].Index);
            Eq("序号 1 的 A 端", "COM20", many[1].PortA);
            Eq("序号 1 的 B 端", "COM21", many[1].PortB);
            Eq("未分配时为 COM#", "COM#", many[0].PortA);
        }

        Check("空输出解析为 0 对", Com0Com.ParseList("").Count == 0, "");
        Check("无关键字行被忽略", Com0Com.ParseList("hello\r\nworld\r\n").Count == 0, "");

        // 端口号建议：跳过已占用的，且两两不同
        string a, b;
        Com0Com.SuggestPorts(new[] { "COM3", "COM4", "COM5" }, out a, out b);
        Eq("跳过已占用端口（A）", "COM6", a);
        Eq("跳过已占用端口（B）", "COM7", b);
        Check("建议的两个端口不相同", !string.Equals(a, b, StringComparison.OrdinalIgnoreCase), a + "/" + b);

        // 注册表枚举路径（setupc 连 list 都要管理员权限，所以界面主要靠这条路）
        string pa, pb;
        Check("FriendlyName 解析（标准写法）", Com0Com.ParsePortsFromName("com0com - bus for serial port pair emulator 2 (COM3 <-> COM4)", out pa, out pb), "");
        Eq("  解析出的 A 端", "COM3", pa);
        Eq("  解析出的 B 端", "COM4", pb);
        Check("FriendlyName 解析（带空格）", Com0Com.ParsePortsFromName("xxx ( COM10  <->  COM11 )", out pa, out pb), "");
        Eq("  解析出的 A 端（带空格）", "COM10", pa);
        Check("FriendlyName 解析（CNC 写法）", Com0Com.ParsePortsFromName("com0com - bus (CNCA0 <-> CNCB0)", out pa, out pb), "");
        Eq("  CNC 的 A 端", "CNCA0", pa);
        Check("FriendlyName 为空时解析失败", !Com0Com.ParsePortsFromName(null, out pa, out pb), "");
        Check("FriendlyName 无端口时解析失败", !Com0Com.ParsePortsFromName("com0com - serial port emulator", out pa, out pb), "");

        if (Com0Com.IsInstalled)
        {
            string driverState = Com0Com.DriverState;
            Check("能读到 com0com 驱动服务状态", !string.IsNullOrEmpty(driverState), "state=" + driverState);

            var fromRegistry = Com0Com.ListFromRegistry();
            Check("注册表能枚举出端口对", fromRegistry.Count > 0, "count=" + fromRegistry.Count);
            bool foundCom3 = false;
            foreach (Com0ComPair p in fromRegistry)
                if (string.Equals(p.PortA, "COM3", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(p.PortB, "COM4", StringComparison.OrdinalIgnoreCase)) foundCom3 = true;
            Check("注册表枚举到本机 COM3/COM4", foundCom3, fromRegistry.Count + " 对");
        }

        // 未安装时不能假装成功
        string error;
        if (Com0Com.IsInstalled)
        {
            Check("检测到 com0com（本机已安装）", true, Com0Com.SetupcPath);
        }
        else
        {
            Check("未安装时创建端口被拒绝", !Com0Com.CreatePair("COM40", "COM41", out error), "");
            Check("未安装的拒绝原因可读", error != null && error.Contains("com0com"), error);
            Check("未安装时删除端口被拒绝", !Com0Com.RemovePair(0, out error), "");
        }
    }
}
