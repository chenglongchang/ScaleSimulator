using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using ScaleSimulator.Core;

namespace ScaleSimulator.UI
{
    internal sealed class SettingsForm : Form
    {
        private readonly AppSettings _settings;

        private CheckBox _chkReconnect, _chkRemember;
        private TextBox _txtStable, _txtUnstable, _txtOverload, _txtLogMax;
        private Label _lblStable, _lblUnstable, _lblOverload, _lblLogMax, _lblTip;
        private FlatButton _btnRestore, _btnOk, _btnCancel, _btnVirtual;

        public bool AutoReconnect { get; private set; }
        public string StableText { get; private set; }
        public string UnstableText { get; private set; }
        public string OverloadText { get; private set; }
        public int LogMax { get; private set; }
        public bool Remember { get; private set; }

        public SettingsForm(AppSettings settings)
        {
            _settings = settings;

            AutoScaleMode = AutoScaleMode.None;
            Text = "设置";
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = Theme.Ui(13);
            ClientSize = new Size(Theme.S(470), Theme.S(324));

            AutoReconnect = settings.AutoReconnect;
            StableText = settings.StableText;
            UnstableText = settings.UnstableText;
            OverloadText = settings.OverloadText;
            LogMax = settings.LogMax;
            Remember = settings.Remember;

            BuildUi();
            LoadFromModel();
        }

        private void BuildUi()
        {
            var card = new CardPanel { Title = "运行设置", Radius = 12 };
            card.SetBounds(Theme.S(16), Theme.S(16), ClientSize.Width - Theme.S(32), Theme.S(240));
            Controls.Add(card);

            _chkReconnect = new CheckBox
            {
                Text = "串口异常断开后自动重连（每 2 秒重试，最多约 2 分钟）",
                AutoSize = true,
                Font = Theme.Ui(13),
                ForeColor = Theme.Text,
                BackColor = Color.Transparent,
                Location = new Point(Theme.S(18), Theme.S(48))
            };
            card.Controls.Add(_chkReconnect);

            _lblStable = NewLabel("稳定标志");
            _lblStable.Location = new Point(Theme.S(18), Theme.S(88));
            card.Controls.Add(_lblStable);
            _txtStable = NewBox();
            _txtStable.SetBounds(Theme.S(96), Theme.S(84), Theme.S(80), Theme.S(28));
            card.Controls.Add(_txtStable);

            _lblUnstable = NewLabel("不稳定标志");
            _lblUnstable.Location = new Point(Theme.S(196), Theme.S(88));
            card.Controls.Add(_lblUnstable);
            _txtUnstable = NewBox();
            _txtUnstable.SetBounds(Theme.S(288), Theme.S(84), Theme.S(80), Theme.S(28));
            card.Controls.Add(_txtUnstable);

            _lblOverload = NewLabel("超载文本");
            _lblOverload.Location = new Point(Theme.S(18), Theme.S(132));
            card.Controls.Add(_lblOverload);
            _txtOverload = NewBox();
            _txtOverload.SetBounds(Theme.S(96), Theme.S(128), Theme.S(80), Theme.S(28));
            card.Controls.Add(_txtOverload);

            _lblLogMax = NewLabel("日志最大行数");
            _lblLogMax.Location = new Point(Theme.S(196), Theme.S(132));
            card.Controls.Add(_lblLogMax);
            _txtLogMax = NewBox();
            _txtLogMax.SetBounds(Theme.S(300), Theme.S(128), Theme.S(68), Theme.S(28));
            card.Controls.Add(_txtLogMax);

            _chkRemember = new CheckBox
            {
                Text = "记住本次设置（关闭时保存，下次打开自动恢复）",
                AutoSize = true,
                Font = Theme.Ui(13),
                ForeColor = Theme.Text,
                BackColor = Color.Transparent,
                Location = new Point(Theme.S(18), Theme.S(172))
            };
            _chkRemember.CheckedChanged += (s, e) => UpdateStoreTip();
            card.Controls.Add(_chkRemember);

            _lblTip = NewLabel("", 11, Theme.Muted);
            _lblTip.Location = new Point(Theme.S(38), Theme.S(200));
            card.Controls.Add(_lblTip);
            UpdateStoreTip();

            _btnRestore = new FlatButton { Text = "恢复默认设置" };
            _btnRestore.SetBounds(Theme.S(16), ClientSize.Height - Theme.S(56), Theme.S(120), Theme.S(32));
            _btnRestore.Click += (s, e) => RestoreDefaults();
            Controls.Add(_btnRestore);

            _btnVirtual = new FlatButton { Text = "虚拟串口…" };
            _btnVirtual.SetBounds(Theme.S(144), ClientSize.Height - Theme.S(56), Theme.S(110), Theme.S(32));
            _btnVirtual.Click += (s, e) => OpenVirtualPorts();
            Controls.Add(_btnVirtual);

            _btnCancel = new FlatButton { Text = "取消" };
            _btnCancel.SetBounds(ClientSize.Width - Theme.S(16) - Theme.S(84), ClientSize.Height - Theme.S(56), Theme.S(84), Theme.S(32));
            _btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_btnCancel);

            _btnOk = new FlatButton { Text = "确定", Primary = true };
            _btnOk.SetBounds(ClientSize.Width - Theme.S(16) - Theme.S(84) - Theme.S(8) - Theme.S(84), ClientSize.Height - Theme.S(56), Theme.S(84), Theme.S(32));
            _btnOk.Click += (s, e) => Accept();
            Controls.Add(_btnOk);

            AcceptButton = null;
            CancelButton = null;
        }

        private Label NewLabel(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = Theme.Ui(13),
                ForeColor = Theme.Muted,
                BackColor = Color.Transparent
            };
        }

        private static Label NewLabel(string text, float size, Color color)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = Theme.Ui(size),
                ForeColor = color,
                BackColor = Color.Transparent
            };
        }

        private TextBox NewBox()
        {
            return new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Ui(13),
                BackColor = Color.White,
                ForeColor = Theme.Text
            };
        }

        private void UpdateStoreTip()
        {
            if (_lblTip == null || _chkRemember == null) return;
            if (!_chkRemember.Checked)
            {
                _lblTip.ForeColor = Theme.Muted;
                _lblTip.Text = "不写任何文件，关闭后回到默认值。";
                return;
            }

            if (AppSettings.StoreFolderWritable())
            {
                _lblTip.ForeColor = Theme.Muted;
                _lblTip.Text = "保存到 " + AppSettings.StorePath;
            }
            else
            {
                _lblTip.ForeColor = Theme.Danger;
                _lblTip.Text = "exe 所在目录不可写，无法记住设置（把 exe 放到桌面或 D 盘再试）";
            }
        }

        private void LoadFromModel()
        {
            _chkReconnect.Checked = _settings.AutoReconnect;
            _chkRemember.Checked = _settings.Remember;
            _txtStable.Text = _settings.StableText;
            _txtUnstable.Text = _settings.UnstableText;
            _txtOverload.Text = _settings.OverloadText;
            _txtLogMax.Text = _settings.LogMax.ToString(CultureInfo.InvariantCulture);
        }

        private void RestoreDefaults()
        {
            var defaults = new AppSettings();
            _chkReconnect.Checked = defaults.AutoReconnect;
            _txtStable.Text = defaults.StableText;
            _txtUnstable.Text = defaults.UnstableText;
            _txtOverload.Text = defaults.OverloadText;
            _txtLogMax.Text = defaults.LogMax.ToString(CultureInfo.InvariantCulture);
            _chkRemember.Checked = defaults.Remember;
            UpdateStoreTip();
        }


        private void Accept()
        {
            string stable = (_txtStable.Text ?? string.Empty).Trim();
            string unstable = (_txtUnstable.Text ?? string.Empty).Trim();
            string overload = (_txtOverload.Text ?? string.Empty).Trim();

            if (stable.Length == 0) { Warn("稳定标志不能为空"); _txtStable.Focus(); return; }
            if (unstable.Length == 0) { Warn("不稳定标志不能为空"); _txtUnstable.Focus(); return; }
            if (overload.Length == 0) { Warn("超载文本不能为空"); _txtOverload.Focus(); return; }
            if (stable.Length > 8 || unstable.Length > 8 || overload.Length > 8)
            {
                Warn("这三个文本请控制在 8 个字符以内");
                return;
            }

            int logMax;
            if (!int.TryParse((_txtLogMax.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out logMax)
                || logMax < 50 || logMax > 5000)
            {
                Warn("日志行数取 50–5000");
                _txtLogMax.Focus();
                return;
            }

            if (_chkRemember.Checked && !AppSettings.StoreFolderWritable())
            {
                Warn("exe 所在目录不可写，无法记住设置。\r\n\r\n把 ScaleSimulator.exe 放到自己有写权限的目录（桌面、D 盘等）后再勾选。");
                return;
            }

            AutoReconnect = _chkReconnect.Checked;
            Remember = _chkRemember.Checked;
            StableText = stable;
            UnstableText = unstable;
            OverloadText = overload;
            LogMax = logMax;

            DialogResult = DialogResult.OK;
            Close();
        }

        private void OpenVirtualPorts()
        {
            using (var form = new VirtualPortForm())
            {
                form.ShowDialog(this);
            }
        }

        private void Warn(string message)
        {
            MessageBox.Show(this, message, "设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
