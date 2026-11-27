using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO.Ports;
using System.Windows.Forms;
using ScaleSimulator.Core;

namespace ScaleSimulator.UI
{
    /// <summary>虚拟串口对话框：检测 com0com、创建/删除端口对、引导安装。</summary>
    internal sealed class VirtualPortForm : Form
    {
        private Label _lblTitle, _lblStatus, _lblTip;
        private FlatCombo _combo;
        private FlatButton _btnCreate, _btnRemove, _btnRefresh, _btnSite, _btnClose, _btnDiag;
        private List<Com0ComPair> _pairs = new List<Com0ComPair>();
        private bool _busy;

        public VirtualPortForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = "虚拟串口";
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = Theme.Ui(13);
            ClientSize = new Size(Theme.S(470), Theme.S(330));

            BuildUi();
            Reload(false);
            ActiveControl = _btnRefresh;
        }

        private void BuildUi()
        {
            _lblTitle = new Label
            {
                Text = "虚拟串口（com0com）",
                AutoSize = true,
                Font = Theme.Ui(15, true),
                ForeColor = Theme.Text,
                BackColor = Color.Transparent,
                Location = new Point(Theme.S(18), Theme.S(16))
            };
            Controls.Add(_lblTitle);

            _lblStatus = new Label
            {
                Text = "",
                AutoSize = false,
                Font = Theme.Ui(12),
                ForeColor = Theme.Muted,
                BackColor = Color.Transparent,
                Location = new Point(Theme.S(18), Theme.S(48)),
                Size = new Size(Theme.S(434), Theme.S(22))
            };
            Controls.Add(_lblStatus);

            _combo = new FlatCombo();
            _combo.SetBounds(Theme.S(18), Theme.S(78), Theme.S(434), Theme.S(30));
            Controls.Add(_combo);

            _btnCreate = new FlatButton { Text = "创建一对", Primary = true };
            _btnCreate.SetBounds(Theme.S(18), Theme.S(120), Theme.S(112), Theme.S(30));
            _btnCreate.Click += (s, e) => CreatePair();
            Controls.Add(_btnCreate);

            _btnRemove = new FlatButton { Text = "删除选中" };
            _btnRemove.SetBounds(Theme.S(140), Theme.S(120), Theme.S(112), Theme.S(30));
            _btnRemove.Click += (s, e) => RemoveSelected();
            Controls.Add(_btnRemove);

            _btnRefresh = new FlatButton { Text = "重新检测" };
            _btnRefresh.SetBounds(Theme.S(262), Theme.S(120), Theme.S(112), Theme.S(30));
            _btnRefresh.Click += (s, e) => Reload(true);
            Controls.Add(_btnRefresh);

            _lblTip = new Label
            {
                Text = "",
                AutoSize = false,
                Font = Theme.Ui(11),
                ForeColor = Theme.Muted,
                BackColor = Color.Transparent,
                Location = new Point(Theme.S(18), Theme.S(164)),
                Size = new Size(Theme.S(434), Theme.S(90))
            };
            Controls.Add(_lblTip);

            _btnSite = new FlatButton { Text = "打开官网" };
            _btnSite.SetBounds(Theme.S(18), ClientSize.Height - Theme.S(48), Theme.S(96), Theme.S(32));
            _btnSite.Click += (s, e) => OpenSite();
            Controls.Add(_btnSite);

            _btnDiag = new FlatButton { Text = "诊断" };
            _btnDiag.SetBounds(Theme.S(122), ClientSize.Height - Theme.S(48), Theme.S(76), Theme.S(32));
            _btnDiag.Click += (s, e) => ShowDiagnostics();
            Controls.Add(_btnDiag);

            _btnClose = new FlatButton { Text = "关闭" };
            _btnClose.SetBounds(ClientSize.Width - Theme.S(18) - Theme.S(84), ClientSize.Height - Theme.S(48), Theme.S(84), Theme.S(32));
            _btnClose.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            Controls.Add(_btnClose);
        }

        private void Reload(bool announce)
        {
            Com0Com.Refresh();
            bool installed = Com0Com.IsInstalled;

            string error;
            _pairs = installed ? Com0Com.ListPairs(out error) : new List<Com0ComPair>();

            // 有 COMx 名字的排前面（这种才可以直接给上位机用），CNCX 的排后面
            _pairs.Sort(delegate (Com0ComPair x, Com0ComPair y)
            {
                bool xCom = x.PortA != null && x.PortA.StartsWith("COM", StringComparison.OrdinalIgnoreCase);
                bool yCom = y.PortA != null && y.PortA.StartsWith("COM", StringComparison.OrdinalIgnoreCase);
                if (xCom != yCom) return xCom ? -1 : 1;
                return x.Index.CompareTo(y.Index);
            });

            _combo.Items.Clear();
            if (_pairs.Count == 0)
            {
                _combo.Items.Add(installed ? "（还没有端口对）" : "（com0com 未安装）");
                _combo.SelectedIndex = 0;
            }
            else
            {
                foreach (Com0ComPair p in _pairs) _combo.Items.Add(Describe(p));
                _combo.SelectedIndex = 0;
            }

            if (installed)
            {
                string version = Com0Com.Version;
                string driverState = Com0Com.DriverState;
                bool driverOk = string.IsNullOrEmpty(driverState) || driverState == "RUNNING";
                _lblStatus.ForeColor = driverOk ? Theme.Green : Theme.Danger;
                _lblStatus.Text = driverOk
                    ? "已检测到 com0com" + (string.IsNullOrEmpty(version) ? "" : " " + version) + " —— 可以创建虚拟串口对。"
                    : "com0com 已安装，但驱动没加载成功（" + driverState + "）：端口建了也打不开。";
                _lblTip.Text = "创建/删除端口对需要管理员权限，会弹出 UAC 确认；端口号自动挑选未被占用的。\r\n"
                             + "创建后关闭「设置」，主界面端口列表会自动刷新。\r\n"
                             + "setupc.exe：" + Com0Com.SetupcPath;
            }
            else
            {
                _lblStatus.ForeColor = Theme.Danger;
                _lblStatus.Text = "未检测到 com0com —— 需要先在目标电脑上安装一次（免费、开源）。";
                _lblTip.Text = "点「打开官网」下载 com0com 安装包（选 setup_com0com_W7_x64_signed.exe 这类已签名版本），\r\n"
                             + "安装保持默认选项，装完点「重新检测」。\r\n"
                             + "创建出一对端口后：本模拟器用一端，你要调试的上位软件用另一端。";
            }

            _btnCreate.Enabled = installed;
            _btnRemove.Enabled = installed && _pairs.Count > 0;

            if (announce)
            {
                MessageBox.Show(this,
                    installed ? "检测完成：com0com 已安装，共 " + _pairs.Count.ToString(CultureInfo.InvariantCulture) + " 对端口。"
                              : "未检测到 com0com。\r\n\r\n安装后如果仍提示未检测到，请确认 setupc.exe 在 C:\\Program Files (x86)\\com0com 下，\r\n或用环境变量 SCALESIM_COM0COM 指向它。",
                    "虚拟串口", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private static string Describe(Com0ComPair pair)
        {
            string text = pair.ToString();
            if (pair.PortA != null && pair.PortA.StartsWith("CNC", StringComparison.OrdinalIgnoreCase))
            {
                text += "   （未命名，需在 com0com 设置工具里改成 COMx 才能给上位机用）";
                return text;
            }

            // 设备里配好了，不等于端口真的能用（驱动没加载时打不开）
            bool live = IsLivePort(pair.PortA) || IsLivePort(pair.PortB);
            if (!live) text += "   （未生效：两个端口现在都打不开）";
            return text;
        }

        private static bool IsLivePort(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (string p in SerialPort.GetPortNames())
                if (string.Equals(p, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private void CreatePair()
        {
            if (_busy) return;
            if (!Com0Com.IsInstalled) { Warn("未检测到 com0com，请先安装。"); return; }

            var used = new List<string>(SerialPort.GetPortNames());
            foreach (Com0ComPair p in _pairs)
            {
                if (!string.IsNullOrEmpty(p.PortA)) used.Add(p.PortA);
                if (!string.IsNullOrEmpty(p.PortB)) used.Add(p.PortB);
            }

            string a, b;
            Com0Com.SuggestPorts(used, out a, out b);

            DialogResult ok = MessageBox.Show(this,
                "将创建一对虚拟串口：\r\n\r\n    " + a + "  ↔  " + b + "\r\n\r\n"
                + "接下来会弹出管理员权限确认（UAC），请点「是」。\r\n"
                + "创建完成后，本模拟器用 " + a + "，你要调试的软件用 " + b + "。",
                "创建虚拟串口", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (ok != DialogResult.OK) return;

            _busy = true;
            Cursor = Cursors.WaitCursor;
            try
            {
                string error;
                bool success = Com0Com.CreatePair(a, b, out error);

                // 驱动注册有几百毫秒延迟，这里等端口真的出现在系统里，再刷新列表
                bool appeared = success && WaitForPort(a, 4000);
                Com0Com.Refresh();
                _busy = false;
                Reload(false);

                if (success && appeared)
                {
                    MessageBox.Show(this,
                        "已创建：\r\n\r\n    " + a + "  ↔  " + b + "\r\n\r\n"
                        + "关闭「设置」后，主界面的端口列表会自动刷新并选中 " + a + "；\r\n"
                        + "你要调试的上位软件请用 " + b + "。",
                        "虚拟串口", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else if (success)
                {
                    string driver = Com0Com.DriverHint;
                    MessageBox.Show(this,
                        "com0com 报告创建成功，但 " + a + " 还没有真正出现（现在打不开它）。\r\n\r\n"
                        + (driver == null
                            ? "驱动状态正常，可能是系统还在注册端口：等 1–2 秒点「重新检测」。"
                            : driver)
                        + "\r\n\r\n" + RawListHint(),
                        "虚拟串口", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    Warn("创建失败：" + (error ?? "未知原因")
                        + "\r\n\r\n如果刚才没有点 UAC 的「是」，重新点一次「创建一对」即可。");
                }
            }
            finally
            {
                _busy = false;
                Cursor = Cursors.Default;
            }
        }

        private void RemoveSelected()
        {
            if (_busy) return;
            int index = _combo.SelectedIndex;
            if (index < 0 || index >= _pairs.Count)
            {
                Warn("请先在列表中选中要删除的端口对。");
                return;
            }

            Com0ComPair pair = _pairs[index];
            DialogResult ok = MessageBox.Show(this,
                "确认删除这一对虚拟串口？\r\n\r\n    " + pair.ToString() + "\r\n\r\n"
                + "删除后如果还有程序占着这些端口，需要先关掉那个程序。",
                "删除虚拟串口", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
            if (ok != DialogResult.OK) return;

            _busy = true;
            Cursor = Cursors.WaitCursor;
            try
            {
                string error;
                bool success = Com0Com.RemovePair(pair.Index, out error);

                if (success)
                {
                    WaitForPortGone(pair.PortA, 3000);
                    Com0Com.Refresh();
                    List<Com0ComPair> after = Com0Com.ListPairs(out error);
                    foreach (Com0ComPair left in after)
                    {
                        if (left.Index == pair.Index && left.ToString() == pair.ToString())
                        {
                            success = false;
                            error = "com0com 返回成功，但这一对还在系统里。\r\n请用开始菜单里的 com0com 设置工具删除，或重启后再试。";
                            break;
                        }
                    }
                }

                Com0Com.Refresh();
                Reload(false);

                if (!success) Warn("删除失败：" + (error ?? "未知原因"));
            }
            finally
            {
                _busy = false;
                Cursor = Cursors.Default;
            }
        }

        /// <summary>等端口出现在系统里（驱动注册有延迟）。</summary>
        private static bool WaitForPort(string portName, int timeoutMs)
        {
            if (string.IsNullOrEmpty(portName)) return false;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                foreach (string p in SerialPort.GetPortNames())
                    if (string.Equals(p, portName, StringComparison.OrdinalIgnoreCase)) return true;
                System.Threading.Thread.Sleep(200);
            }
            return false;
        }

        private static void WaitForPortGone(string portName, int timeoutMs)
        {
            if (string.IsNullOrEmpty(portName)) return;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                bool found = false;
                foreach (string p in SerialPort.GetPortNames())
                    if (string.Equals(p, portName, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
                if (!found) return;
                System.Threading.Thread.Sleep(200);
            }
        }

        private static string RawListHint()
        {
            string raw = Com0Com.LastRawList;
            if (string.IsNullOrEmpty(raw)) return "（setupc list 没有输出，可用「诊断」按钮查看）";
            raw = raw.Replace("\r", " ").Replace("\n", " ");
            if (raw.Length > 300) raw = raw.Substring(0, 300) + "…";
            return "setupc list 输出：" + raw;
        }

        private void ShowDiagnostics()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("com0com 已安装：" + (Com0Com.IsInstalled ? "是" : "否"));
            string driverState = Com0Com.DriverState;
            sb.AppendLine("驱动服务状态：" + (string.IsNullOrEmpty(driverState) ? "（查不到）" : driverState));
            if (!string.IsNullOrEmpty(driverState) && driverState != "RUNNING")
                sb.AppendLine("  注意：驱动没加载成功时，端口对会显示「未生效」，打不开。");
            sb.AppendLine("setupc.exe：" + (Com0Com.SetupcPath ?? "（未找到）"));
            sb.AppendLine("版本：" + (Com0Com.Version ?? "未知"));
            sb.AppendLine("解析到的端口对：" + _pairs.Count.ToString(CultureInfo.InvariantCulture));
            foreach (Com0ComPair p in _pairs) sb.AppendLine("  #" + p.Index + "  " + p.ToString());
            sb.AppendLine();
            sb.AppendLine("setupc list 原始输出：");
            sb.AppendLine(string.IsNullOrEmpty(Com0Com.LastRawList) ? "（空）" : Com0Com.LastRawList.Trim());
            sb.AppendLine();
            sb.AppendLine("系统端口：" + string.Join(", ", SerialPort.GetPortNames()));

            MessageBox.Show(this, sb.ToString(), "虚拟串口 · 诊断信息", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OpenSite()
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Com0Com.DownloadUrl)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打不开浏览器，请手动访问：\r\n" + Com0Com.DownloadUrl + "\r\n\r\n(" + ex.Message + ")",
                    "虚拟串口", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void Warn(string message)
        {
            MessageBox.Show(this, message, "虚拟串口", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
