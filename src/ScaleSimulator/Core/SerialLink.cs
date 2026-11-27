using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Threading;

namespace ScaleSimulator.Core
{
    public sealed class SerialConfig
    {
        public string PortName { get; set; }
        public int BaudRate { get; set; }
        public int DataBits { get; set; }
        public StopBits StopBits { get; set; }
        public Parity Parity { get; set; }
        public Handshake Handshake { get; set; }
        public string EncodingName { get; set; }

        public SerialConfig()
        {
            PortName = "";
            BaudRate = 9600;
            DataBits = 8;
            StopBits = StopBits.One;
            Parity = Parity.None;
            Handshake = Handshake.None;
            EncodingName = "ASCII";
        }

        public SerialConfig Clone()
        {
            return new SerialConfig
            {
                PortName = PortName,
                BaudRate = BaudRate,
                DataBits = DataBits,
                StopBits = StopBits,
                Parity = Parity,
                Handshake = Handshake,
                EncodingName = EncodingName
            };
        }

        public string Summary
        {
            get
            {
                return string.Format("{0} · {1} {2}{3}{4}", PortName, BaudRate, DataBits,
                    ParityShort(Parity), StopBitsShort(StopBits));
            }
        }

        public static string ParityShort(Parity p)
        {
            switch (p)
            {
                case Parity.Odd: return "O";
                case Parity.Even: return "E";
                case Parity.Mark: return "M";
                case Parity.Space: return "S";
                default: return "N";
            }
        }

        public static string StopBitsShort(StopBits s)
        {
            switch (s)
            {
                case StopBits.OnePointFive: return "1.5";
                case StopBits.Two: return "2";
                default: return "1";
            }
        }
    }

    /// <summary>
    /// 串口收发。写操作放在独立线程的队列里执行，界面线程永远不会被 WriteTimeout 卡住。
    /// </summary>
    public sealed class SerialLink : IDisposable
    {
        private readonly object _sync = new object();
        private readonly ConcurrentQueue<byte[]> _queue = new ConcurrentQueue<byte[]>();
        private readonly AutoResetEvent _signal = new AutoResetEvent(false);

        private SerialPort _port;
        private Thread _worker;
        private volatile bool _running;
        private int _pendingCount;

        public event Action<byte[]> FrameSent;
        public event Action<byte[]> FrameReceived;
        public event Action<string> Failed;
        public event Action Closed;

        public bool IsOpen
        {
            get
            {
                var p = _port;
                return p != null && p.IsOpen;
            }
        }

        public string PortName
        {
            get
            {
                var p = _port;
                return p == null ? string.Empty : p.PortName;
            }
        }

        public int PendingCount { get { return _pendingCount; } }

        public bool Open(SerialConfig cfg, out string error)
        {
            error = null;
            Close();

            if (cfg == null || string.IsNullOrEmpty(cfg.PortName))
            {
                error = "请先选择串口";
                return false;
            }

            try
            {
                var p = new SerialPort(cfg.PortName, cfg.BaudRate, cfg.Parity, cfg.DataBits, cfg.StopBits);
                p.Handshake = cfg.Handshake;
                p.ReadTimeout = 200;
                p.WriteTimeout = 500;
                p.ReceivedBytesThreshold = 1;
                p.DataReceived += OnDataReceived;
                p.Open();

                _port = p;
                _running = true;
                _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "serial-writer" };
                _worker.Start();
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                error = "端口 " + cfg.PortName + " 已被其他程序占用，或没有访问权限";
                SafeCleanup();
                return false;
            }
            catch (IOException ex)
            {
                error = "无法打开 " + cfg.PortName + "：" + Humanize(ex.Message);
                SafeCleanup();
                return false;
            }
            catch (ArgumentException ex)
            {
                error = "端口名无效：" + ex.Message;
                SafeCleanup();
                return false;
            }
            catch (InvalidOperationException ex)
            {
                error = "端口状态异常：" + ex.Message;
                SafeCleanup();
                return false;
            }
        }

        public void Close()
        {
            _running = false;
            try { _signal.Set(); } catch { }

            var p = _port;
            _port = null;

            if (p != null)
            {
                try
                {
                    p.DataReceived -= OnDataReceived;
                    if (p.IsOpen) p.Close();
                }
                catch { }
                try { p.Dispose(); } catch { }
            }

            var t = _worker;
            _worker = null;
            if (t != null && t.IsAlive && t != Thread.CurrentThread)
            {
                try { t.Join(400); } catch { }
            }

            byte[] drop;
            while (_queue.TryDequeue(out drop)) { }
            _pendingCount = 0;

            var handler = Closed;
            if (handler != null) handler();
        }

        private void SafeCleanup()
        {
            try { if (_port != null && _port.IsOpen) _port.Close(); } catch { }
            try { if (_port != null) _port.Dispose(); } catch { }
            _port = null;
        }

        /// <summary>把一帧放进发送队列。队列积压过多时丢弃，避免内存涨。</summary>
        public bool Send(byte[] data)
        {
            if (data == null || data.Length == 0) return false;
            if (!IsOpen) return false;
            if (_pendingCount > 200) return false;

            _queue.Enqueue(data);
            Interlocked.Increment(ref _pendingCount);
            try { _signal.Set(); } catch { }
            return true;
        }

        private void WorkerLoop()
        {
            while (_running)
            {
                try
                {
                    _signal.WaitOne(120);
                }
                catch
                {
                    return;
                }

                byte[] frame;
                while (_running && _queue.TryDequeue(out frame))
                {
                    Interlocked.Decrement(ref _pendingCount);
                    var p = _port;
                    if (p == null || !p.IsOpen) return;

                    try
                    {
                        p.Write(frame, 0, frame.Length);
                        var sent = FrameSent;
                        if (sent != null) sent(frame);
                    }
                    catch (TimeoutException)
                    {
                        RaiseFailed("串口写超时（500 ms），对端可能没有接收");
                    }
                    catch (InvalidOperationException)
                    {
                        RaiseFailed("串口已关闭，发送中断");
                        return;
                    }
                    catch (IOException ex)
                    {
                        RaiseFailed("串口写失败：" + ex.Message);
                        return;
                    }
                    catch (Exception ex)
                    {
                        RaiseFailed("串口写失败：" + ex.Message);
                        return;
                    }
                }
            }
        }

        private void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            var p = _port;
            if (p == null) return;

            try
            {
                int n = p.BytesToRead;
                if (n <= 0) return;
                var buf = new byte[n];
                int read = p.Read(buf, 0, n);
                if (read <= 0) return;
                if (read != buf.Length) Array.Resize(ref buf, read);

                var handler = FrameReceived;
                if (handler != null) handler(buf);
            }
            catch (InvalidOperationException) { }
            catch (IOException) { }
            catch (TimeoutException) { }
        }

        // .NET 串口抛出的异常是英文的，这里把最常见的几种换成中文，方便在客户机器上排查
        private static string Humanize(string message)
        {
            if (string.IsNullOrEmpty(message)) return "";
            string m = message;

            if (m.IndexOf("does not exist", StringComparison.OrdinalIgnoreCase) >= 0)
                return "系统里没有这个端口（可能是设备已经拔掉，或被改成了别的端口号）";
            if (m.IndexOf("Access to the port", StringComparison.OrdinalIgnoreCase) >= 0
                || m.IndexOf("denied", StringComparison.OrdinalIgnoreCase) >= 0)
                return "端口被其他程序占用，或没有访问权限";
            if (m.IndexOf("not supported", StringComparison.OrdinalIgnoreCase) >= 0)
                return "该端口不支持当前参数";
            if (m.IndexOf("device not functioning", StringComparison.OrdinalIgnoreCase) >= 0
                || m.IndexOf("device attached", StringComparison.OrdinalIgnoreCase) >= 0)
                return "设备不可用（可能是 USB 转串口被拔出或驱动异常）";
            return m;
        }
        private void RaiseFailed(string message)
        {
            var handler = Failed;
            if (handler != null) handler(message);
        }

        public static List<string> AvailablePorts()
        {
            try
            {
                var names = SerialPort.GetPortNames();
                return names.OrderBy(NaturalOrder).ToList();
            }
            catch
            {
                return new List<string>();
            }
        }

        private static int NaturalOrder(string name)
        {
            int n = 0;
            var digits = new string((name ?? string.Empty).Where(char.IsDigit).ToArray());
            int.TryParse(digits, out n);
            return n;
        }

        public void Dispose()
        {
            Close();
            try { _signal.Dispose(); } catch { }
        }
    }
}
