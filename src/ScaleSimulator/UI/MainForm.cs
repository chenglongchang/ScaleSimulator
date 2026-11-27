using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO.Ports;
using System.Linq;
using System.Windows.Forms;
using ScaleSimulator.Core;

namespace ScaleSimulator.UI
{
    internal sealed class MainForm : Form
    {
        // ---------- 设计尺寸（未缩放，单位 px @96dpi） ----------
        private const int HeaderH = 64;
        private const int Edge = 24;
        private const int Gap = 24;
        private const int RightW = 372;
        private const int WeightH = 312;
        private const int SerialH = 236;
        private const int LogH = 136;

        private readonly AppSettings _settings;
        private ScaleSpec _spec;
        private readonly WeightSimulator _sim;
        private readonly SerialLink _serial = new SerialLink();
        private readonly TemplateFormatter _formatter = new TemplateFormatter();
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        private readonly System.Windows.Forms.Timer _tick = new System.Windows.Forms.Timer();
        private double _lastTickMs;
        private double _sendAccumMs;
        private long _seq;
        private long _sentFrames;
        private long _rxFrames;
        private long _errorFrames;
        private bool _wasStable;
        private int _reconnectAttempt;
        private double _reconnectAccumMs;
        private string _lastHint;

        private bool _suppressUi;
        private bool _closing;

        // ---------- 控件 ----------
        private Panel _header;
        private Chip _headerChip;
        private FlatButton _btnRefreshPorts;
        private FlatButton _btnSettings;

        private CardPanel _weightCard;
        private LcdPanel _lcd;
        private ThinSlider _slider;
        private Label _tickMin, _tickMid, _tickMax;
        private Label _lblTarget;
        private FlatButton _btnMinus, _btnPlus, _btnTare, _btnZero;
        private Field _targetField;
        private Label _lblStep;
        private FlatCombo _stepCombo;

        private CardPanel _simCard;
        private Label _lblRate, _lblNoise, _lblStable, _lblMs, _lblCapacity, _lblDivision, _lblUnit, _hint;
        private ThinSlider _rateSlider, _noiseSlider;
        private Field _stableField;
        private FlatCombo _capacityCombo, _divisionCombo;
        private SegmentedToggle _unitToggle;
        private FlatButton _btnOverload, _btnCurve;

        private CardPanel _serialCard;
        private Label _lblPort, _lblBaud, _lblDataBits, _lblStopBits, _lblParity, _lblFlow, _lblEncoding, _sentLabel, _serialTip;
        private FlatCombo _portCombo, _baudCombo, _dataBitsCombo, _stopBitsCombo, _parityCombo, _flowCombo, _encodingCombo;
        private FlatButton _btnFindPort, _btnOpenClose;
        private Chip _serialChip;

        private CardPanel _outputCard;
        private PillRadio _rbButton, _rbContinuous, _rbStable;
        private Label _lblInterval, _lblMs2, _lblFormat, _lblVars, _lblPreviewCaption, _lblPreview, _outputTip;
        private Field _intervalField;
        private FlatButton _btnSendNow;
        private FlatCombo _profileCombo;
        private Field _templateField;

        private CardPanel _logCard;
        private LogView _log;
        private FlatButton _btnHex, _btnClear;
        private Label _logCounts;

        public MainForm()
        {
            _settings = AppSettings.Load();
            _spec = _settings.CreateSpec();
            string specError;
            if (!_spec.Validate(out specError))
            {
                _spec = new ScaleSpec();
                _settings.CapacityG = _spec.CapacityG;
                _settings.DivisionG = _spec.DivisionG;
            }

            _sim = new WeightSimulator(_spec);
            _sim.TauMs = _settings.TauMs;
            _sim.NoiseE = _settings.NoisePercent / 100.0 * 2.0;
            _sim.StableWindowMs = _settings.StableWindowMs;
            _sim.TargetG = 0m;

            AutoScaleMode = AutoScaleMode.None;
            Text = "电子秤模拟器";
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            KeyPreview = true;

            BuildUi();
            ApplySettingsToUi();

            _tick.Interval = 30;
            _tick.Tick += OnTick;
        }

        // =====================================================================
        //  DPI / 尺寸
        // =====================================================================
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            using (var g = CreateGraphics())
            {
                float scale = g.DpiX / 96f;
                if (Math.Abs(scale - Theme.Scale) > 0.01f)
                {
                    Theme.Scale = scale;
                    Theme.ResetFontCache();
                    RebuildFonts();
                }
            }

            ClientSize = new Size(Theme.S(1080), Theme.S(760));
            MinimumSize = new Size(Theme.S(1080) + Theme.S(16), Theme.S(760) + Theme.S(39));
            LayoutAll();
        }

        private void RebuildFonts()
        {
            Font = Theme.Ui(13);
            if (_log != null) _log.Font = Theme.Mono(12);
            if (_headerChip != null) _headerChip.Font = Theme.Ui(12);
            foreach (Control c in AllChildren(this))
            {
                var btn = c as FlatButton;
                if (btn != null) btn.Font = Theme.Ui(13);
                var radio = c as PillRadio;
                if (radio != null) radio.Font = Theme.Ui(13);
                var combo = c as FlatCombo;
                if (combo != null) { combo.Font = Theme.Ui(13); combo.ItemHeight = Theme.S(22); }
                var ch = c as Chip;
                if (ch != null) ch.Font = Theme.Ui(12);
                var fld = c as Field;
                if (fld != null) fld.Inner.Font = Theme.Ui(14, true);
                var seg = c as SegmentedToggle;
                if (seg != null) seg.Font = Theme.Ui(13);
                var lbl = c as Label;
                if (lbl != null && lbl.Tag is float) lbl.Font = Theme.Ui((float)lbl.Tag);
            }
        }

        private static IEnumerable<Control> AllChildren(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (var cc in AllChildren(c)) yield return cc;
            }
        }

        // =====================================================================
        //  构建界面
        // =====================================================================
        private void BuildUi()
        {
            _header = new Panel { Dock = DockStyle.None, BackColor = Color.White };
            _header.Paint += PaintHeader;
            Controls.Add(_header);

            _headerChip = new Chip { Height = Theme.S(28), ShowDot = true };
            _headerChip.SetState(false, "未连接");
            _header.Controls.Add(_headerChip);

            _btnRefreshPorts = new FlatButton { Text = "刷新" };
            _btnRefreshPorts.Click += (s, e) => RefreshPorts(true);
            _header.Controls.Add(_btnRefreshPorts);

            _btnSettings = new FlatButton { Text = "设置" };
            _btnSettings.Click += (s, e) => OpenSettings();
            _header.Controls.Add(_btnSettings);

            BuildWeightCard();
            BuildSimCard();
            BuildSerialCard();
            BuildOutputCard();
            BuildLogCard();
        }

        private Label NewLabel(string text, float size, Color color, bool bold = false)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = Theme.Ui(size, bold),
                ForeColor = color,
                BackColor = Color.Transparent,
                Tag = size,
                Margin = new Padding(0)
            };
        }

        private Label NewMonoLabel(string text, float size, Color color, bool bold = false)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = Theme.Mono(size, bold),
                ForeColor = color,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };
        }

        // ---------- 重量卡 ----------
        private void BuildWeightCard()
        {
            _weightCard = new CardPanel { Radius = 12 };
            _weightCard.SizeChanged += (s, e) => LayoutWeightCard();
            Controls.Add(_weightCard);

            _lcd = new LcdPanel();
            _weightCard.Controls.Add(_lcd);

            _slider = new ThinSlider();
            _slider.ValueChanged += (s, e) => slider_ValueChanged();
            _weightCard.Controls.Add(_slider);

            _tickMin = NewLabel("0", 11, Theme.Muted);
            _tickMid = NewLabel("0", 11, Theme.Muted);
            _tickMax = NewLabel("0", 11, Theme.Muted);
            _tickMin.AutoSize = _tickMid.AutoSize = _tickMax.AutoSize = false;
            _tickMid.TextAlign = ContentAlignment.TopCenter;
            _tickMax.TextAlign = ContentAlignment.TopRight;
            _weightCard.Controls.Add(_tickMin);
            _weightCard.Controls.Add(_tickMid);
            _weightCard.Controls.Add(_tickMax);

            _lblTarget = NewLabel("目标重量", 13, Theme.Muted);
            _weightCard.Controls.Add(_lblTarget);

            _btnMinus = new FlatButton { Text = "−" };
            _btnMinus.Click += (s, e) => Nudge(-1);
            _weightCard.Controls.Add(_btnMinus);

            _btnPlus = new FlatButton { Text = "+" };
            _btnPlus.Click += (s, e) => Nudge(1);
            _weightCard.Controls.Add(_btnPlus);

            _targetField = new Field();
            _targetField.Inner.TextAlign = HorizontalAlignment.Center;
            _targetField.Inner.KeyDown += target_KeyDown;
            _targetField.Inner.Leave += (s, e) => CommitTargetField();
            _weightCard.Controls.Add(_targetField);

            _lblStep = NewLabel("步进", 13, Theme.Muted);
            _weightCard.Controls.Add(_lblStep);

            _stepCombo = new FlatCombo();
            _stepCombo.SelectedIndexChanged += (s, e) => { };
            _weightCard.Controls.Add(_stepCombo);

            _btnTare = new FlatButton { Text = "去皮" };
            _btnTare.Click += (s, e) =>
            {
                _sim.Tare();
                UpdateTargetFieldFromModel();
                LogInfo("已去皮，皮重 " + _spec.FormatGrams(_sim.TareG) + " " + _spec.UnitText);
            };
            _weightCard.Controls.Add(_btnTare);

            _btnZero = new FlatButton { Text = "清零" };
            _btnZero.Click += (s, e) =>
            {
                _sim.Zero();
                UpdateTargetFieldFromModel();
                LogInfo("已清零");
            };
            _weightCard.Controls.Add(_btnZero);
        }

        private void LayoutWeightCard()
        {
            int w = _weightCard.ClientSize.Width;
            int h = _weightCard.ClientSize.Height;

            _lcd.SetBounds(Theme.S(18), Theme.S(18), w - Theme.S(36), h - Theme.S(120));

            int sliderY = _lcd.Bottom + Theme.S(12);
            _slider.SetBounds(Theme.S(20), sliderY, w - Theme.S(40), Theme.S(24));

            int tickY = sliderY + Theme.S(25);
            _tickMin.SetBounds(Theme.S(20), tickY, Theme.S(70), Theme.S(16));
            _tickMid.SetBounds(w / 2 - Theme.S(40), tickY, Theme.S(80), Theme.S(16));
            _tickMax.SetBounds(w - Theme.S(24) - Theme.S(90), tickY, Theme.S(90), Theme.S(16));

            int rowY = sliderY + Theme.S(50);
            int rowH = Theme.S(30);
            _lblTarget.Location = new Point(Theme.S(20), rowY + Theme.S(7));
            _btnMinus.SetBounds(Theme.S(92), rowY, Theme.S(34), rowH);
            _targetField.SetBounds(Theme.S(130), rowY, Theme.S(110), rowH);
            _btnPlus.SetBounds(Theme.S(244), rowY, Theme.S(34), rowH);
            _lblStep.Location = new Point(Theme.S(294), rowY + Theme.S(7));
            _stepCombo.SetBounds(Theme.S(334), rowY, Theme.S(96), rowH);
            _btnTare.SetBounds(Theme.S(440), rowY, Theme.S(58), rowH);
            _btnZero.SetBounds(Theme.S(504), rowY, Theme.S(58), rowH);
        }

        // ---------- 仿真卡 ----------
        private void BuildSimCard()
        {
            _simCard = new CardPanel { Title = "仿真与规格", Radius = 12 };
            _simCard.SizeChanged += (s, e) => LayoutSimCard();
            Controls.Add(_simCard);

            _lblRate = NewLabel("加料速度", 13, Theme.Muted);
            _simCard.Controls.Add(_lblRate);
            _rateSlider = new ThinSlider { Minimum = 0, Maximum = 100 };
            _rateSlider.ValueChanged += (s, e) => rate_ValueChanged();
            _simCard.Controls.Add(_rateSlider);

            _lblNoise = NewLabel("噪声", 13, Theme.Muted);
            _simCard.Controls.Add(_lblNoise);
            _noiseSlider = new ThinSlider { Minimum = 0, Maximum = 100 };
            _noiseSlider.ValueChanged += (s, e) => noise_ValueChanged();
            _simCard.Controls.Add(_noiseSlider);

            _lblStable = NewLabel("稳定判定", 13, Theme.Muted);
            _simCard.Controls.Add(_lblStable);
            _stableField = new Field();
            _stableField.Inner.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { CommitStableWindow(); e.SuppressKeyPress = true; } };
            _stableField.Inner.Leave += (s, e) => CommitStableWindow();
            _simCard.Controls.Add(_stableField);
            _lblMs = NewLabel("ms", 12, Theme.Muted);
            _simCard.Controls.Add(_lblMs);

            _lblCapacity = NewLabel("量程", 13, Theme.Muted);
            _simCard.Controls.Add(_lblCapacity);
            _capacityCombo = new FlatCombo();
            _capacityCombo.SetItems("5 kg", "300 g", "3 kg", "6 kg", "15 kg", "30 kg", "150 kg");
            _capacityCombo.SelectedIndexChanged += (s, e) => capacity_Changed();
            _simCard.Controls.Add(_capacityCombo);

            _lblDivision = NewLabel("分度值", 13, Theme.Muted);
            _simCard.Controls.Add(_lblDivision);
            _divisionCombo = new FlatCombo();
            _divisionCombo.SetItems("0.01 g", "0.02 g", "0.05 g", "0.1 g", "0.2 g", "0.5 g", "1 g", "2 g", "5 g", "10 g", "20 g", "50 g", "100 g");
            _divisionCombo.SelectedIndexChanged += (s, e) => division_Changed();
            _simCard.Controls.Add(_divisionCombo);

            _lblUnit = NewLabel("单位", 13, Theme.Muted);
            _simCard.Controls.Add(_lblUnit);
            _unitToggle = new SegmentedToggle { Items = new[] { "kg", "g" } };
            _unitToggle.SelectedIndexChanged += (s, e) => unit_Changed();
            _simCard.Controls.Add(_unitToggle);

            _btnOverload = new FlatButton { Text = "模拟超载" };
            _btnOverload.Click += (s, e) => SimulateOverload();
            _simCard.Controls.Add(_btnOverload);

            _btnCurve = new FlatButton { Text = "加载曲线" };
            _btnCurve.Click += (s, e) => PlayCurve();
            _simCard.Controls.Add(_btnCurve);

            _hint = NewLabel("双击数字可直接输入", 11, Theme.Muted);
            _simCard.Controls.Add(_hint);
            _lastHint = _hint.Text;
        }

        private void LayoutSimCard()
        {
            int w = _simCard.ClientSize.Width;
            int h = _simCard.ClientSize.Height;

            _lblRate.Location = new Point(Theme.S(18), Theme.S(42) + Theme.S(7));
            _rateSlider.SetBounds(Theme.S(100), Theme.S(42), Theme.S(110), Theme.S(24));
            _lblNoise.Location = new Point(Theme.S(18), Theme.S(84) + Theme.S(7));
            _noiseSlider.SetBounds(Theme.S(100), Theme.S(84), Theme.S(110), Theme.S(24));

            _lblStable.Location = new Point(Theme.S(18), Theme.S(126) + Theme.S(6));
            _stableField.SetBounds(Theme.S(96), Theme.S(116), Theme.S(56), Theme.S(28));
            _lblMs.Location = new Point(Theme.S(158), Theme.S(123));

            int col2 = Theme.S(246);
            _lblCapacity.Location = new Point(col2, Theme.S(42) + Theme.S(7));
            _capacityCombo.SetBounds(col2 + Theme.S(42), Theme.S(42), Theme.S(100), Theme.S(30));
            _lblDivision.Location = new Point(Theme.S(232), Theme.S(84) + Theme.S(7));
            _divisionCombo.SetBounds(Theme.S(288), Theme.S(84), Theme.S(108), Theme.S(30));
            _lblUnit.Location = new Point(col2, Theme.S(126) + Theme.S(6));
            _unitToggle.SetBounds(Theme.S(288), Theme.S(116), Theme.S(116), Theme.S(30));

            _btnOverload.SetBounds(Theme.S(452), Theme.S(36), Theme.S(96), Theme.S(30));
            _btnCurve.SetBounds(Theme.S(452), Theme.S(78), Theme.S(96), Theme.S(30));
            _hint.Location = new Point(Theme.S(452), Theme.S(126));
        }

        // ---------- 串口卡 ----------
        private void BuildSerialCard()
        {
            _serialCard = new CardPanel { Title = "串口设置", Radius = 12 };
            _serialCard.SizeChanged += (s, e) => LayoutSerialCard();
            Controls.Add(_serialCard);

            _lblPort = NewLabel("端口", 13, Theme.Muted);
            _serialCard.Controls.Add(_lblPort);
            _portCombo = new FlatCombo();
            _serialCard.Controls.Add(_portCombo);

            _btnFindPort = new FlatButton { Text = "查找" };
            _btnFindPort.Click += (s, e) => RefreshPorts(true);
            _serialCard.Controls.Add(_btnFindPort);

            _serialChip = new Chip();
            _serialChip.SetState(false, "已关闭");
            _serialCard.Controls.Add(_serialChip);

            _lblBaud = NewLabel("波特率", 13, Theme.Muted);
            _serialCard.Controls.Add(_lblBaud);
            _baudCombo = new FlatCombo();
            _baudCombo.SetItems("1200", "2400", "4800", "9600", "14400", "19200", "38400", "57600", "115200", "230400", "460800", "921600");
            _serialCard.Controls.Add(_baudCombo);

            _lblDataBits = NewLabel("数据位", 13, Theme.Muted);
            _serialCard.Controls.Add(_lblDataBits);
            _dataBitsCombo = new FlatCombo();
            _dataBitsCombo.SetItems("5", "6", "7", "8");
            _serialCard.Controls.Add(_dataBitsCombo);

            _lblStopBits = NewLabel("停止位", 13, Theme.Muted);
            _serialCard.Controls.Add(_lblStopBits);
            _stopBitsCombo = new FlatCombo();
            _stopBitsCombo.SetItems("1", "1.5", "2");
            _serialCard.Controls.Add(_stopBitsCombo);

            _lblParity = NewLabel("校验", 13, Theme.Muted);
            _serialCard.Controls.Add(_lblParity);
            _parityCombo = new FlatCombo();
            _parityCombo.SetItems("None", "Odd", "Even", "Mark", "Space");
            _serialCard.Controls.Add(_parityCombo);

            _lblFlow = NewLabel("流控", 13, Theme.Muted);
            _serialCard.Controls.Add(_lblFlow);
            _flowCombo = new FlatCombo();
            _flowCombo.SetItems("无", "RTS/CTS", "XOn/XOff");
            _serialCard.Controls.Add(_flowCombo);

            _lblEncoding = NewLabel("编码", 13, Theme.Muted);
            _serialCard.Controls.Add(_lblEncoding);
            _encodingCombo = new FlatCombo();
            _encodingCombo.SetItems(TextEncodings.Names);
            _encodingCombo.SelectedIndexChanged += (s, e) => encoding_Changed();
            _serialCard.Controls.Add(_encodingCombo);

            _btnOpenClose = new FlatButton { Text = "打开串口", Primary = true };
            _btnOpenClose.Click += (s, e) => TogglePort();
            _serialCard.Controls.Add(_btnOpenClose);

            _sentLabel = NewLabel("已发送 0 帧", 12, Theme.Muted);
            _serialCard.Controls.Add(_sentLabel);

            _serialTip = NewLabel("提示：串口拔出后可自动重连（设置里可关闭）", 11, Theme.Muted);
            _serialCard.Controls.Add(_serialTip);
        }

        private void LayoutSerialCard()
        {
            int w = _serialCard.ClientSize.Width;

            _lblPort.Location = new Point(Theme.S(18), Theme.S(38) + Theme.S(7));
            _portCombo.SetBounds(Theme.S(58), Theme.S(38), Theme.S(150), Theme.S(30));
            _btnFindPort.SetBounds(Theme.S(216), Theme.S(38), Theme.S(62), Theme.S(30));
            PlaceChipRight(_serialChip, Theme.S(38));

            int row2 = Theme.S(78);
            int x = PlacePair(_lblBaud, _baudCombo, Theme.S(18), row2, Theme.S(82));
            x = PlacePair(_lblDataBits, _dataBitsCombo, x + Theme.S(8), row2, Theme.S(46));
            PlacePair(_lblStopBits, _stopBitsCombo, x + Theme.S(8), row2, Theme.S(44));

            int row3 = Theme.S(118);
            x = PlacePair(_lblParity, _parityCombo, Theme.S(18), row3, Theme.S(72));
            x = PlacePair(_lblFlow, _flowCombo, x + Theme.S(4), row3, Theme.S(80));
            PlacePair(_lblEncoding, _encodingCombo, x + Theme.S(4), row3, Theme.S(78));

            _btnOpenClose.SetBounds(Theme.S(18), Theme.S(160), Theme.S(150), Theme.S(30));
            _sentLabel.Location = new Point(Theme.S(182), Theme.S(167));
            _serialTip.Location = new Point(Theme.S(18), Theme.S(206) + Theme.S(6));
        }

        /// <summary>把状态胶囊贴到卡片右边。</summary>
        private void PlaceChipRight(Chip chip, int y)
        {
            chip.AutoWidth(24);
            int x = _serialCard.ClientSize.Width - Theme.S(18) - chip.Width;
            chip.SetBounds(x, y, chip.Width, Theme.S(30));
        }

        /// <summary>把「标签 + 输入控件」成对摆好，返回控件右边界。</summary>
        private int PlacePair(Label label, Control field, int x, int y, int fieldWidth)
        {
            label.Location = new Point(x, y + Theme.S(7));
            int fx = x + label.PreferredSize.Width + Theme.S(6);
            field.SetBounds(fx, y, fieldWidth, Theme.S(30));
            return fx + fieldWidth;
        }

        // ---------- 输出卡 ----------
        private void BuildOutputCard()
        {
            _outputCard = new CardPanel { Title = "输出设置", Radius = 12 };
            _outputCard.SizeChanged += (s, e) => LayoutOutputCard();
            Controls.Add(_outputCard);

            _rbButton = new PillRadio { Text = "按键输出", GroupKey = "trigger" };
            _rbContinuous = new PillRadio { Text = "连续输出", GroupKey = "trigger" };
            _rbStable = new PillRadio { Text = "稳定后输出", GroupKey = "trigger" };
            _rbButton.CheckedChanged += (s, e) => { if (_rbButton.Checked) TriggerChanged(); };
            _rbContinuous.CheckedChanged += (s, e) => { if (_rbContinuous.Checked) TriggerChanged(); };
            _rbStable.CheckedChanged += (s, e) => { if (_rbStable.Checked) TriggerChanged(); };
            _outputCard.Controls.Add(_rbButton);
            _outputCard.Controls.Add(_rbContinuous);
            _outputCard.Controls.Add(_rbStable);

            _lblInterval = NewLabel("间隔", 13, Theme.Muted);
            _outputCard.Controls.Add(_lblInterval);
            _intervalField = new Field();
            _intervalField.Inner.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { CommitInterval(); e.SuppressKeyPress = true; } };
            _intervalField.Inner.Leave += (s, e) => CommitInterval();
            _outputCard.Controls.Add(_intervalField);
            _lblMs2 = NewLabel("ms", 12, Theme.Muted);
            _outputCard.Controls.Add(_lblMs2);

            _btnSendNow = new FlatButton { Text = "立即发送", Primary = true };
            _btnSendNow.Click += (s, e) => SendNow(true);
            _outputCard.Controls.Add(_btnSendNow);

            _lblFormat = NewLabel("格式", 13, Theme.Muted);
            _outputCard.Controls.Add(_lblFormat);
            _profileCombo = new FlatCombo();
            _profileCombo.SelectedIndexChanged += (s, e) => profile_Changed();
            _outputCard.Controls.Add(_profileCombo);

            _lblVars = NewLabel("变量 {W}净重 {GW}毛重 {TW}皮重 {S}状态 {U}单位 {T}时间 {N}序号 {D}分度值", 10, Theme.Faint);
            _outputCard.Controls.Add(_lblVars);

            _templateField = new Field();
            _templateField.Inner.Font = Theme.Mono(12);
            _templateField.Inner.TextAlign = HorizontalAlignment.Left;
            _templateField.Inner.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { CommitTemplate(); e.SuppressKeyPress = true; } };
            _templateField.Inner.Leave += (s, e) => CommitTemplate();
            _templateField.Inner.TextChanged += (s, e) => UpdatePreview();
            _outputCard.Controls.Add(_templateField);

            _lblPreviewCaption = NewLabel("预览", 11, Theme.Muted);
            _outputCard.Controls.Add(_lblPreviewCaption);
            _lblPreview = NewMonoLabel("", 12, Theme.LogTx);
            _outputCard.Controls.Add(_lblPreview);

            _outputTip = NewLabel("连续模式下按间隔定时发送，窗口失焦仍生效", 11, Theme.Muted);
            _outputCard.Controls.Add(_outputTip);
        }

        private void LayoutOutputCard()
        {
            int w = _outputCard.ClientSize.Width;
            int h = _outputCard.ClientSize.Height;

            _rbButton.SetBounds(Theme.S(18), Theme.S(44), Theme.S(96), Theme.S(22));
            _rbContinuous.SetBounds(Theme.S(118), Theme.S(44), Theme.S(96), Theme.S(22));
            _rbStable.SetBounds(Theme.S(218), Theme.S(44), Theme.S(120), Theme.S(22));

            _lblInterval.Location = new Point(Theme.S(18), Theme.S(72) + Theme.S(7));
            _intervalField.SetBounds(Theme.S(58), Theme.S(72), Theme.S(66), Theme.S(28));
            _lblMs2.Location = new Point(Theme.S(128), Theme.S(79));
            _btnSendNow.SetBounds(Theme.S(186), Theme.S(72), Theme.S(96), Theme.S(30));

            _lblFormat.Location = new Point(Theme.S(18), Theme.S(106) + Theme.S(7));
            _profileCombo.SetBounds(Theme.S(58), Theme.S(106), Theme.S(150), Theme.S(30));

            _templateField.SetBounds(Theme.S(18), Theme.S(138), w - Theme.S(36), Theme.S(30));
            _lblVars.Location = new Point(Theme.S(18), Theme.S(172));
            _lblPreviewCaption.Location = new Point(Theme.S(18), Theme.S(196));
            _lblPreview.Location = new Point(Theme.S(52), Theme.S(194));
            _outputTip.Location = new Point(Theme.S(18), Theme.S(220) + Theme.S(6));
        }

        // ---------- 日志卡 ----------
        private void BuildLogCard()
        {
            _logCard = new CardPanel { Radius = 12 };
            _logCard.SizeChanged += (s, e) => LayoutLogCard();
            Controls.Add(_logCard);

            _btnHex = new FlatButton { Text = "HEX" };
            _btnHex.Click += (s, e) =>
            {
                _log.HexMode = !_log.HexMode;
                _btnHex.Primary = _log.HexMode;
                _settings.HexLog = _log.HexMode;
                _btnHex.Invalidate();
            };
            _logCard.Controls.Add(_btnHex);

            _btnClear = new FlatButton { Text = "清空" };
            _btnClear.Click += (s, e) =>
            {
                _log.ClearAll();
                UpdateLogCounts();
            };
            _logCard.Controls.Add(_btnClear);

            _logCounts = NewLabel("TX 0  ·  RX 0  ·  错误 0", 11, Theme.Muted);
            _logCard.Controls.Add(_logCounts);

            _log = new LogView { MaxRows = _settings.LogMax };
            _logCard.Controls.Add(_log);
        }

        private void LayoutLogCard()
        {
            int w = _logCard.ClientSize.Width;
            int h = _logCard.ClientSize.Height;

            _btnHex.SetBounds(w - Theme.S(158), Theme.S(12), Theme.S(56), Theme.S(26));
            _btnClear.SetBounds(w - Theme.S(96), Theme.S(12), Theme.S(76), Theme.S(26));
            _logCounts.Location = new Point(Theme.S(110), Theme.S(18));
            _log.SetBounds(Theme.S(10), Theme.S(52), w - Theme.S(20), h - Theme.S(58));
        }

        // =====================================================================
        //  总布局
        // =====================================================================
        private void LayoutAll()
        {
            if (_header == null) return;

            int cw = ClientSize.Width;
            int chh = ClientSize.Height;

            _header.SetBounds(0, 0, cw, Theme.S(HeaderH));

            int left = Theme.S(Edge);
            int right = cw - Theme.S(Edge);
            int contentTop = Theme.S(HeaderH) + Theme.S(Gap);
            int contentW = right - left;
            int leftW = contentW - Theme.S(RightW) - Theme.S(Gap);

            int logW = contentW;
            int logTop = chh - Theme.S(Edge) - Theme.S(LogH);

            _weightCard.SetBounds(left, contentTop, leftW, Theme.S(WeightH));

            int simTop = contentTop + Theme.S(WeightH) + Theme.S(16);
            _simCard.SetBounds(left, simTop, leftW, Math.Max(Theme.S(150), logTop - Theme.S(18) - simTop));

            int rx = right - Theme.S(RightW);
            _serialCard.SetBounds(rx, contentTop, Theme.S(RightW), Theme.S(SerialH));

            int outTop = contentTop + Theme.S(SerialH) + Theme.S(14);
            _outputCard.SetBounds(rx, outTop, Theme.S(RightW), Math.Max(Theme.S(200), logTop - Theme.S(12) - outTop));

            _logCard.SetBounds(left, logTop, logW, Theme.S(LogH));

            LayoutHeader();
            LayoutWeightCard();
            LayoutSimCard();
            LayoutSerialCard();
            LayoutOutputCard();
            LayoutLogCard();
        }

        private void LayoutHeader()
        {
            _btnSettings.AutoWidth(44);
            _btnRefreshPorts.AutoWidth(40);

            int x = _header.Width - Theme.S(Edge) - _btnSettings.Width;
            _btnSettings.SetBounds(x, Theme.S(16), _btnSettings.Width, Theme.S(30));

            x -= Theme.S(8) + _btnRefreshPorts.Width;
            _btnRefreshPorts.SetBounds(x, Theme.S(16), _btnRefreshPorts.Width, Theme.S(30));

            _headerChip.AutoWidth(26);
            x -= Theme.S(12) + _headerChip.Width;
            _headerChip.SetBounds(x, Theme.S(18), _headerChip.Width, Theme.S(28));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutAll();
        }

        // =====================================================================
        //  头部绘制
        // =====================================================================
        private void PaintHeader(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);

            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);

            var logo = new Rectangle(Theme.S(20), Theme.S(16), Theme.S(30), Theme.S(30));
            using (var path = Shape.Round(logo, Theme.S(8)))
            using (var b = new SolidBrush(Theme.Accent))
                g.FillPath(b, path);

            using (var pen = new Pen(Color.White, Math.Max(1.6f, Theme.Scale * 1.6f)))
            {
                int cx = logo.X + logo.Width / 2;
                int top = logo.Y + Theme.S(8);
                g.DrawLine(pen, logo.X + Theme.S(7), top, logo.Right - Theme.S(7), top);
                g.DrawLine(pen, cx, top, cx, logo.Bottom - Theme.S(7));
                g.DrawLine(pen, logo.X + Theme.S(9), logo.Bottom - Theme.S(7), logo.Right - Theme.S(9), logo.Bottom - Theme.S(7));
            }

            TextRenderer.DrawText(g, "电子秤模拟器", Theme.Ui(20, true), new Point(Theme.S(62), Theme.S(18)), Theme.Text,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "Scale Simulator  v1.0", Theme.Ui(11), new Point(Theme.S(62), Theme.S(44)), Theme.Muted,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        // =====================================================================
        //  数据绑定 / 状态
        // =====================================================================
        private void ApplySettingsToUi()
        {
            _suppressUi = true;
            try
            {
                // 规格
                SyncSpecCombos();
                _unitToggle.SelectedIndex = _spec.IsUnitG ? 1 : 0;

                // 仿真
                _rateSlider.Value = TauToPercent(_settings.TauMs);
                _noiseSlider.Value = _settings.NoisePercent;
                _stableField.Text = ((int)Math.Round(_settings.StableWindowMs)).ToString(CultureInfo.InvariantCulture);

                // 串口
                RefreshPorts(false);
                SelectComboText(_baudCombo, _settings.Serial.BaudRate.ToString(CultureInfo.InvariantCulture));
                SelectComboText(_dataBitsCombo, _settings.Serial.DataBits.ToString(CultureInfo.InvariantCulture));
                SelectComboText(_stopBitsCombo, SerialConfig.StopBitsShort(_settings.Serial.StopBits));
                SelectComboText(_parityCombo, _settings.Serial.Parity.ToString());
                SelectComboText(_flowCombo, FlowText(_settings.Serial.Handshake));
                SelectComboText(_encodingCombo, TextEncodings.GetDisplayName(_settings.Serial.EncodingName));

                // 输出（先同步单选状态，不要把加载到的触发方式覆盖掉）
                _rbButton.Checked = _settings.Trigger == TriggerMode.Button;
                _rbContinuous.Checked = _settings.Trigger == TriggerMode.Continuous;
                _rbStable.Checked = _settings.Trigger == TriggerMode.OnStable;

                _intervalField.Text = _settings.IntervalMs.ToString(CultureInfo.InvariantCulture);
                _templateField.Text = _settings.Template;
                _log.HexMode = _settings.HexLog;
                _btnHex.Primary = _settings.HexLog;
                _log.MaxRows = _settings.LogMax;

                RefreshProfileCombo();

                UpdateStepCombo();
                UpdateSliderRange();
                UpdateTargetFieldFromModel();
                UpdateSpecTexts();
                UpdateSerialChip();
                UpdateIntervalEnabled();
                UpdatePreview();
            }
            finally
            {
                _suppressUi = false;
            }
        }

        private TriggerMode TriggerFromUi()
        {
            if (_rbButton.Checked) return TriggerMode.Button;
            if (_rbStable.Checked) return TriggerMode.OnStable;
            return TriggerMode.Continuous;
        }

        private static void SelectComboText(FlatCombo combo, string text)
        {
            if (combo == null || string.IsNullOrEmpty(text)) return;
            combo.SelectText(text);
            if (combo.SelectedIndex < 0 && combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        /// <summary>设置对话框里建/删过虚拟串口时，主界面端口下拉跟着刷新并选中新端口。</summary>
        private void RefreshPortsIfVirtualPortsChanged(int before)
        {
            if (Com0Com.ChangeCounter == before) return;

            RefreshPorts(true);
            string created = Com0Com.LastCreatedPort;
            if (!string.IsNullOrEmpty(created))
            {
                SelectComboText(_portCombo, created);
                LogInfo("已创建虚拟串口 " + created + "，已在端口里选中；另一端留给上位机。");
                Com0Com.LastCreatedPort = null;
            }
            else
            {
                LogInfo("虚拟串口已变更，端口列表已刷新。");
            }
        }

        /// <summary>窗口重新获得焦点时，若系统里的串口变了（比如刚在别处建了虚拟串口）就自动刷新。</summary>
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            try { RefreshPortsIfSystemPortsChanged(); }
            catch { }
        }

        private void RefreshPortsIfSystemPortsChanged()
        {
            if (_suppressUi) return;

            var ports = SerialLink.AvailablePorts();
            var shown = new List<string>();
            foreach (object item in _portCombo.Items)
            {
                string text = Convert.ToString(item, CultureInfo.InvariantCulture);
                if (string.IsNullOrEmpty(text) || text.StartsWith("（", StringComparison.Ordinal)) continue;
                shown.Add(text);
            }

            if (ports.Count == shown.Count)
            {
                bool same = true;
                for (int i = 0; i < ports.Count; i++)
                {
                    if (!string.Equals(ports[i], shown[i], StringComparison.OrdinalIgnoreCase)) { same = false; break; }
                }
                if (same) return;
            }

            RefreshPorts(true);
            LogInfo("检测到串口变化，端口列表已更新：" + (ports.Count == 0 ? "（没有可用串口）" : string.Join("、", ports.ToArray())));
        }

        private void RefreshPorts(bool keepSelection)
        {
            string previous = _portCombo.SelectedItem == null ? _settings.Serial.PortName : Convert.ToString(_portCombo.SelectedItem, CultureInfo.InvariantCulture);
            var ports = SerialLink.AvailablePorts();
            _suppressUi = true;
            try
            {
                _portCombo.Items.Clear();
                foreach (var p in ports) _portCombo.Items.Add(p);
                if (_portCombo.Items.Count == 0)
                {
                    _portCombo.Items.Add("（未发现串口）");
                    _portCombo.SelectedIndex = 0;
                }
                else
                {
                    string want = keepSelection && !string.IsNullOrEmpty(previous) ? previous : _settings.Serial.PortName;
                    int idx = -1;
                    for (int i = 0; i < _portCombo.Items.Count; i++)
                        if (string.Equals(Convert.ToString(_portCombo.Items[i], CultureInfo.InvariantCulture), want, StringComparison.OrdinalIgnoreCase))
                            idx = i;
                    _portCombo.SelectedIndex = idx >= 0 ? idx : 0;
                }
            }
            finally
            {
                _suppressUi = false;
            }
        }

        private void SyncSpecCombos()
        {
            _suppressUi = true;
            try
            {
                string capText = FormatCapacity(_spec.CapacityG);
                if (!_capacityCombo.Items.Contains(capText))
                {
                    _capacityCombo.Items.Add(capText);
                }
                SelectComboText(_capacityCombo, capText);

                string divText = FormatDivision(_spec.DivisionG);
                if (!_divisionCombo.Items.Contains(divText))
                {
                    _divisionCombo.Items.Add(divText);
                }
                SelectComboText(_divisionCombo, divText);
            }
            finally
            {
                _suppressUi = false;
            }
        }

        private static string FormatCapacity(decimal grams)
        {
            if (grams >= 1000m && grams % 1000m == 0m)
                return (grams / 1000m).ToString("0.###", CultureInfo.InvariantCulture) + " kg";
            return grams.ToString("0.###", CultureInfo.InvariantCulture) + " g";
        }

        private static string FormatDivision(decimal grams)
        {
            if (grams >= 1000m && grams % 1000m == 0m)
                return (grams / 1000m).ToString("0.###", CultureInfo.InvariantCulture) + " kg";
            return grams.ToString("0.###", CultureInfo.InvariantCulture) + " g";
        }

        private static bool TryParseWeight(string text, out decimal grams)
        {
            grams = 0m;
            if (string.IsNullOrEmpty(text)) return false;

            string s = text.Trim().Replace(" ", string.Empty).Replace("，", string.Empty);
            bool kg = false;
            if (s.EndsWith("kg", StringComparison.OrdinalIgnoreCase))
            {
                kg = true;
                s = s.Substring(0, s.Length - 2);
            }
            else if (s.EndsWith("g", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - 1);
            }

            decimal v;
            if (!decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
            grams = kg ? v * 1000m : v;
            return true;
        }

        private void UpdateStepCombo()
        {
            decimal d = _spec.DisplayDivision;
            var steps = new List<decimal> { d, d * 10m, d * 100m, d * 1000m, d * 10000m };
            var items = new List<string>();
            foreach (var s in steps)
            {
                if (s <= 0m || s > _spec.DisplayCapacity) continue;
                string t = s.ToString("0.####", CultureInfo.InvariantCulture) + " " + _spec.UnitText;
                if (!items.Contains(t)) items.Add(t);
            }

            string keep = _stepCombo.SelectedItem == null ? null : Convert.ToString(_stepCombo.SelectedItem, CultureInfo.InvariantCulture);
            _suppressUi = true;
            try
            {
                _stepCombo.Items.Clear();
                _stepCombo.Items.AddRange(items.ToArray());
                if (items.Count > 0)
                {
                    int idx = keep == null ? 0 : Math.Max(0, items.IndexOf(keep));
                    _stepCombo.SelectedIndex = idx < items.Count ? idx : 0;
                }
            }
            finally
            {
                _suppressUi = false;
            }
        }

        private decimal CurrentStepG
        {
            get
            {
                string text = _stepCombo.SelectedItem == null ? null : Convert.ToString(_stepCombo.SelectedItem, CultureInfo.InvariantCulture);
                decimal grams;
                if (text != null && TryParseWeight(text, out grams) && grams > 0m) return grams;
                return _spec.DivisionG;
            }
        }

        private void UpdateSliderRange()
        {
            _suppressUi = true;
            try
            {
                _slider.Minimum = 0;
                _slider.Maximum = (double)_spec.DisplayCapacity;
                _slider.Value = Math.Min(_slider.Value, _slider.Maximum);
                _tickMin.Text = "0";
                _tickMid.Text = (_spec.DisplayCapacity / 2m).ToString("0.###", CultureInfo.InvariantCulture);
                _tickMax.Text = _spec.DisplayCapacity.ToString("0.###", CultureInfo.InvariantCulture) + " " + _spec.UnitText;
            }
            finally
            {
                _suppressUi = false;
            }
        }

        private void UpdateTargetFieldFromModel()
        {
            _suppressUi = true;
            try
            {
                decimal netTarget = _spec.ToDisplay(_sim.NetTargetG);
                _targetField.Text = netTarget.ToString("F" + _spec.Decimals, CultureInfo.InvariantCulture);
                _slider.Value = (double)netTarget;
            }
            finally
            {
                _suppressUi = false;
            }
        }

        private void UpdateSpecTexts()
        {
            _lcd.SpecText = "量程 " + FormatCapacity(_spec.CapacityG) + " · 分度值 " + FormatDivision(_spec.DivisionG);
            _serialTip.Text = NoPortsFound()
                ? "未发现串口：插 USB 转串口，或在「设置」里创建虚拟串口"
                : (string.IsNullOrEmpty(_serial.PortName)
                    ? "提示：未打开串口时，发送按钮只在本机计数"
                    : "提示：串口拔出后可自动重连（设置里可关闭）");
        }

        /// <summary>下拉框里只有占位项时，说明这台机器一个串口都没有。</summary>
        private bool NoPortsFound()
        {
            if (_portCombo == null || _portCombo.Items.Count == 0) return true;
            return Convert.ToString(_portCombo.Items[0], CultureInfo.InvariantCulture).StartsWith("（未发现", StringComparison.Ordinal);
        }

        // =====================================================================
        //  交互
        // =====================================================================
        private void slider_ValueChanged()
        {
            if (_suppressUi) return;
            decimal net = (decimal)_slider.Value;
            _sim.SetNetTarget(_spec.FromDisplay(net));
            _suppressUi = true;
            try
            {
                _targetField.Text = _spec.ToDisplay(_sim.NetTargetG).ToString("F" + _spec.Decimals, CultureInfo.InvariantCulture);
            }
            finally
            {
                _suppressUi = false;
            }
        }

        private void target_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                CommitTargetField();
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                UpdateTargetFieldFromModel();
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Up)
            {
                Nudge(1);
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Down)
            {
                Nudge(-1);
                e.SuppressKeyPress = true;
            }
        }

        private void CommitTargetField()
        {
            if (_suppressUi) return;

            decimal display;
            if (!decimal.TryParse(_targetField.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out display))
            {
                UpdateTargetFieldFromModel();
                ShowHint("输入的不是数字", true);
                return;
            }

            decimal grams = _spec.FromDisplay(display);
            if (grams > _spec.CapacityG) grams = _spec.CapacityG;
            if (grams < 0m) grams = 0m;

            _sim.SetNetTarget(grams);
            UpdateTargetFieldFromModel();
        }

        private void Nudge(int direction)
        {
            decimal step = CurrentStepG;
            decimal target = _sim.NetTargetG + direction * step;
            if (target > _spec.CapacityG) target = _spec.CapacityG;
            if (target < 0m) target = 0m;
            _sim.SetNetTarget(target);
            UpdateTargetFieldFromModel();
        }

        private void rate_ValueChanged()
        {
            if (_suppressUi) return;
            double tau = PercentToTau(_rateSlider.Value);
            _sim.TauMs = tau;
            _settings.TauMs = tau;
        }

        private void noise_ValueChanged()
        {
            if (_suppressUi) return;
            _settings.NoisePercent = _noiseSlider.Value;
            _sim.NoiseE = _settings.NoisePercent / 100.0 * 2.0;
        }

        private static double TauToPercent(double tauMs)
        {
            // 滑块左 = 瞬间（0ms），右 = 很慢（1500ms）
            double clamped = Math.Max(0, Math.Min(1500, tauMs));
            return clamped / 1500.0 * 100.0;
        }

        private static double PercentToTau(double percent)
        {
            return Math.Max(0, Math.Min(100, percent)) / 100.0 * 1500.0;
        }

        private void CommitStableWindow()
        {
            if (_suppressUi) return;
            int ms;
            if (!int.TryParse(_stableField.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ms) || ms < 50 || ms > 5000)
            {
                _stableField.Text = ((int)_sim.StableWindowMs).ToString(CultureInfo.InvariantCulture);
                ShowHint("稳定判定时间取 50–5000 ms", true);
                return;
            }
            _sim.StableWindowMs = ms;
            _settings.StableWindowMs = ms;
        }

        private void capacity_Changed()
        {
            if (_suppressUi) return;
            decimal grams;
            if (!TryParseWeight(Convert.ToString(_capacityCombo.SelectedItem, CultureInfo.InvariantCulture), out grams)) return;
            ApplySpec(grams, _spec.DivisionG, _spec.Unit);
        }

        private void division_Changed()
        {
            if (_suppressUi) return;
            decimal grams;
            if (!TryParseWeight(Convert.ToString(_divisionCombo.SelectedItem, CultureInfo.InvariantCulture), out grams)) return;
            ApplySpec(_spec.CapacityG, grams, _spec.Unit);
        }

        private void unit_Changed()
        {
            if (_suppressUi) return;
            var unit = _unitToggle.SelectedIndex == 1 ? WeightUnit.Gram : WeightUnit.Kilogram;
            if (unit == _spec.Unit)
            {
                _suppressUi = true;
                try
                {
                    _unitToggle.SelectedIndex = _spec.IsUnitG ? 1 : 0;
                }
                finally
                {
                    _suppressUi = false;
                }
                return;
            }
            ApplySpec(_spec.CapacityG, _spec.DivisionG, unit);
        }

        private void ApplySpec(decimal capacityG, decimal divisionG, WeightUnit unit)
        {
            var candidate = new ScaleSpec(capacityG, divisionG, unit);
            string error;
            if (!candidate.Validate(out error))
            {
                ShowHint(error, true);
                _suppressUi = true;
                try
                {
                    SyncSpecCombos();
                    _unitToggle.SelectedIndex = _spec.IsUnitG ? 1 : 0;
                }
                finally
                {
                    _suppressUi = false;
                }
                return;
            }

            _spec = candidate;
            _sim.AttachSpec(_spec);
            _settings.CapacityG = _spec.CapacityG;
            _settings.DivisionG = _spec.DivisionG;
            _settings.Unit = _spec.IsUnitG ? "g" : "kg";

            _suppressUi = true;
            try
            {
                SyncSpecCombos();
                _unitToggle.SelectedIndex = _spec.IsUnitG ? 1 : 0;
                UpdateStepCombo();
                UpdateSliderRange();
                UpdateTargetFieldFromModel();
                UpdateSpecTexts();
                UpdatePreview();
            }
            finally
            {
                _suppressUi = false;
            }

            ShowHint("规格已切换：" + FormatCapacity(_spec.CapacityG) + " / " + FormatDivision(_spec.DivisionG), false);
        }

        private void SimulateOverload()
        {
            decimal overload = _spec.CapacityG + 6m * _spec.DivisionG;
            _sim.ForceNetTarget(overload);
            UpdateTargetFieldFromModel();
            ShowHint("已超出量程，输出会变成 " + _settings.OverloadText, false);
        }

        private void PlayCurve()
        {
            // 简单的加料曲线演示：0 → 30% → 100% → 0，各停 1.2 秒
            var steps = new[] { 0.3m, 1.0m, 0.0m, 0.55m };
            var timer = new System.Windows.Forms.Timer { Interval = 1200 };
            int index = 0;
            timer.Tick += (s, e) =>
            {
                if (index >= steps.Length || _closing)
                {
                    timer.Stop();
                    timer.Dispose();
                    return;
                }
                _sim.SetNetTarget(_spec.CapacityG * steps[index]);
                UpdateTargetFieldFromModel();
                index++;
            };
            _sim.SetNetTarget(0m);
            UpdateTargetFieldFromModel();
            timer.Start();
            ShowHint("加载曲线播放中…", false);
        }

        private void TriggerChanged()
        {
            if (_suppressUi) return;
            _settings.Trigger = TriggerFromUi();
            UpdateIntervalEnabled();
            _sendAccumMs = 0;
            _wasStable = _sim.Stable;
        }

        private void UpdateIntervalEnabled()
        {
            bool continuous = TriggerFromUi() == TriggerMode.Continuous;
            _intervalField.ReadOnly = !continuous;
            _lblMs2.ForeColor = continuous ? Theme.Muted : Theme.Faint;
        }

        private void CommitInterval()
        {
            if (_suppressUi) return;
            int ms;
            if (!int.TryParse(_intervalField.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ms) || ms < 50 || ms > 60000)
            {
                _intervalField.Text = _settings.IntervalMs.ToString(CultureInfo.InvariantCulture);
                ShowHint("间隔取 50–60000 ms", true);
                return;
            }
            _settings.IntervalMs = ms;
            _sendAccumMs = 0;
        }

        private void encoding_Changed()
        {
            if (_suppressUi) return;
            string enc = Convert.ToString(_encodingCombo.SelectedItem, CultureInfo.InvariantCulture);
            _settings.Serial.EncodingName = enc;
            _settings.OutputEncoding = enc;
            ShowHint("串口编码改为 " + enc, false);
        }

        private void profile_Changed()
        {
            if (_suppressUi) return;
            string name = Convert.ToString(_profileCombo.SelectedItem, CultureInfo.InvariantCulture);
            var profile = _settings.Profiles.FirstOrDefault(p => p.Name == name);
            if (profile == null) return;

            _settings.ApplyProfile(profile);
            _settings.Serial.EncodingName = profile.EncodingName;
            _settings.OutputEncoding = profile.EncodingName;

            _suppressUi = true;
            try
            {
                _templateField.Text = _settings.Template;
                _intervalField.Text = _settings.IntervalMs.ToString(CultureInfo.InvariantCulture);
                SelectComboText(_encodingCombo, TextEncodings.GetDisplayName(_settings.Serial.EncodingName));
            }
            finally
            {
                _suppressUi = false;
            }
            UpdatePreview();
        }

        private void RefreshProfileCombo()
        {
            string keep = _profileCombo.SelectedItem == null ? _settings.Profiles.FirstOrDefault()?.Name : Convert.ToString(_profileCombo.SelectedItem, CultureInfo.InvariantCulture);
            _suppressUi = true;
            try
            {
                _profileCombo.Items.Clear();
                foreach (var p in _settings.Profiles) _profileCombo.Items.Add(p.Name);
                if (_profileCombo.Items.Count > 0)
                {
                    int idx = 0;
                    for (int i = 0; i < _profileCombo.Items.Count; i++)
                        if (string.Equals(Convert.ToString(_profileCombo.Items[i], CultureInfo.InvariantCulture), keep, StringComparison.Ordinal))
                            idx = i;
                    _profileCombo.SelectedIndex = idx;
                }
            }
            finally
            {
                _suppressUi = false;
            }
        }

        private void CommitTemplate()
        {
            if (_suppressUi) return;
            string t = _templateField.Text ?? string.Empty;
            _settings.Template = t;
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            if (_templateField == null) return;

            var profile = new OutputProfile("preview", _templateField.Text ?? string.Empty, _settings.Serial.EncodingName, _settings.Checksum, _settings.IntervalMs);
            var snapshot = BuildSnapshot();

            string text;
            try
            {
                text = _formatter.RenderText(snapshot, profile);
            }
            catch (Exception ex)
            {
                _lblPreview.Text = "模板有误：" + ex.Message;
                _lblPreview.ForeColor = Theme.Danger;
                return;
            }

            int bytes = TextEncodings.Get(profile.EncodingName).GetByteCount(text);
            string shown = TemplateEngine.EscapeForPreview(text);
            if (shown.Length > 42) shown = shown.Substring(0, 42) + "…";
            _lblPreview.Text = shown + "   |   " + bytes.ToString(CultureInfo.InvariantCulture) + " B";
            _lblPreview.ForeColor = Theme.LogTx;
        }

        private WeightSnapshot BuildSnapshot()
        {
            decimal net = _sim.DisplayNetWithNoiseG;
            decimal gross = _spec.Quantize(_sim.NoisyGrossG);
            decimal tare = _sim.DisplayTareG;

            return new WeightSnapshot
            {
                Spec = _spec,
                NetG = net,
                GrossG = gross,
                TareG = tare,
                Stable = _sim.Stable,
                Overload = net > _spec.OverloadG,
                Time = DateTime.Now,
                Sequence = _seq,
                StableText = _settings.StableText,
                UnstableText = _settings.UnstableText,
                OverloadText = _settings.OverloadText
            };
        }

        // =====================================================================
        //  串口
        // =====================================================================
        private void TogglePort()
        {
            if (_serial.IsOpen)
            {
                ClosePort("已关闭串口");
                return;
            }
            OpenPort();
        }

        private void OpenPort()
        {
            var cfg = CollectSerialConfig();
            if (string.IsNullOrEmpty(cfg.PortName) || cfg.PortName.StartsWith("（", StringComparison.Ordinal))
            {
                ShowHint("没有可用串口：插 USB 转串口，或在「设置」里创建虚拟串口", true);
                return;
            }

            string error;
            if (!_serial.Open(cfg, out error))
            {
                _serialChip.SetState(false, "打开失败", true);
                LogInfo(error);
                ShowHint(error, true);
                UpdateSerialChip();
                return;
            }

            _settings.Serial = cfg;
            _reconnectAttempt = 0;
            _btnOpenClose.Text = "关闭串口";
            _btnOpenClose.Primary = true;
            _serialChip.SetState(true, "已打开");
            UpdateSerialChip();
            LogInfo("已打开 " + cfg.Summary + " · " + TextEncodings.GetDisplayName(cfg.EncodingName));
        }

        private void ClosePort(string reason)
        {
            _serial.Close();
            _btnOpenClose.Text = "打开串口";
            _btnOpenClose.Primary = true;
            _serialChip.SetState(false, "已关闭");
            UpdateSerialChip();
            if (!string.IsNullOrEmpty(reason)) LogInfo(reason);
        }

        private SerialConfig CollectSerialConfig()
        {
            var cfg = new SerialConfig();
            cfg.PortName = _portCombo.SelectedItem == null ? "" : Convert.ToString(_portCombo.SelectedItem, CultureInfo.InvariantCulture);

            int baud;
            cfg.BaudRate = int.TryParse(Convert.ToString(_baudCombo.SelectedItem, CultureInfo.InvariantCulture), out baud) ? baud : 9600;

            int bits;
            cfg.DataBits = int.TryParse(Convert.ToString(_dataBitsCombo.SelectedItem, CultureInfo.InvariantCulture), out bits) ? bits : 8;

            string sb = Convert.ToString(_stopBitsCombo.SelectedItem, CultureInfo.InvariantCulture);
            cfg.StopBits = sb == "2" ? StopBits.Two : (sb == "1.5" ? StopBits.OnePointFive : StopBits.One);

            string parity = Convert.ToString(_parityCombo.SelectedItem, CultureInfo.InvariantCulture);
            cfg.Parity = parity == "Odd" ? Parity.Odd
                : parity == "Even" ? Parity.Even
                : parity == "Mark" ? Parity.Mark
                : parity == "Space" ? Parity.Space
                : Parity.None;

            string flow = Convert.ToString(_flowCombo.SelectedItem, CultureInfo.InvariantCulture);
            cfg.Handshake = flow == "RTS/CTS" ? Handshake.RequestToSend
                : flow == "XOn/XOff" ? Handshake.XOnXOff
                : Handshake.None;

            cfg.EncodingName = Convert.ToString(_encodingCombo.SelectedItem, CultureInfo.InvariantCulture);
            return cfg;
        }

        private static string FlowText(Handshake h)
        {
            switch (h)
            {
                case Handshake.RequestToSend: return "RTS/CTS";
                case Handshake.XOnXOff: return "XOn/XOff";
                case Handshake.RequestToSendXOnXOff: return "RTS/CTS";
                default: return "无";
            }
        }

        private void UpdateSerialChip()
        {
            bool open = _serial.IsOpen;
            _serialChip.SetState(open, open ? "已打开" : "已关闭");
            PlaceChipRight(_serialChip, Theme.S(38));

            if (open)
            {
                _headerChip.SetState(true, _serial.PortName + " · " + _settings.Serial.BaudRate + " " +
                    _settings.Serial.DataBits + SerialConfig.ParityShort(_settings.Serial.Parity) +
                    SerialConfig.StopBitsShort(_settings.Serial.StopBits) + " · 已连接");
            }
            else
            {
                _headerChip.SetState(false, "未连接");
            }
            _headerChip.AutoWidth(26);
            LayoutHeader();
        }

        private void SendNow(bool manual)
        {
            if (!_serial.IsOpen)
            {
                if (manual)
                {
                    ShowHint("串口还没打开", true);
                    LogInfo("串口未打开，本条没有发送");
                }
                return;
            }

            var profile = CurrentProfile();
            var snapshot = BuildSnapshot();
            byte[] bytes;
            string text;
            try
            {
                text = _formatter.RenderText(snapshot, profile);
                bytes = TextEncodings.Get(profile.EncodingName).GetBytes(text);
            }
            catch (Exception ex)
            {
                LogError("模板渲染失败：" + ex.Message);
                return;
            }

            if (bytes.Length == 0)
            {
                if (manual) ShowHint("模板渲染出来是空的", true);
                return;
            }

            if (_serial.Send(bytes))
            {
                _seq++;
                _log.Add("TX", text, bytes.Length);
                UpdateLogCounts();
            }
            else
            {
                LogError("发送队列已满，丢弃一帧");
            }
        }

        private OutputProfile CurrentProfile()
        {
            return new OutputProfile("current", _settings.Template, _settings.Serial.EncodingName, _settings.Checksum, _settings.IntervalMs);
        }

        // =====================================================================
        //  定时器
        // =====================================================================
        private void OnTick(object sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalMilliseconds;
            double dt = now - _lastTickMs;
            _lastTickMs = now;
            if (dt <= 0) return;
            if (dt > 500) dt = 500;

            _sim.Advance(dt);

            UpdateLcd();

            var mode = TriggerFromUi();
            if (mode == TriggerMode.Continuous)
            {
                _sendAccumMs += dt;
                int interval = Math.Max(50, _settings.IntervalMs);
                while (_sendAccumMs >= interval)
                {
                    _sendAccumMs -= interval;
                    if (_serial.IsOpen) SendNow(false);
                }
            }
            else if (mode == TriggerMode.OnStable)
            {
                bool stable = _sim.Stable && !_sim.Overload;
                if (stable && !_wasStable && _serial.IsOpen) SendNow(false);
                _wasStable = stable;
            }

            // 自动重连
            if (!_serial.IsOpen && _settings.AutoReconnect && _reconnectAttempt > 0 && _reconnectAttempt < 60)
            {
                _reconnectAccumMs += dt;
                if (_reconnectAccumMs >= 2000)
                {
                    _reconnectAccumMs = 0;
                    _reconnectAttempt++;
                    string err;
                    var cfg = CollectSerialConfig();
                    if (_serial.Open(cfg, out err))
                    {
                        _reconnectAttempt = 0;
                        _serialChip.SetState(true, "已重连");
                        UpdateSerialChip();
                        LogInfo("串口已自动重连");
                    }
                }
            }
        }

        private void UpdateLcd()
        {
            decimal net = _sim.DisplayNetWithNoiseG;
            bool overload = net > _spec.OverloadG;

            string valueText = overload ? _settings.OverloadText : _spec.FormatGrams(net);
            if (_lcd.ValueText != valueText) _lcd.ValueText = valueText;
            if (_lcd.UnitText != _spec.UnitText) _lcd.UnitText = _spec.UnitText;
            if (_lcd.Overload != overload) _lcd.Overload = overload;

            bool stable = _sim.Stable && !overload;
            if (_lcd.Stable != stable)
            {
                _lcd.Stable = stable;
                _lcd.Badge = stable ? "STABLE" : "UNSTABLE";
            }

            string footer = "毛重 " + (overload ? _settings.OverloadText : _spec.FormatGrams(_sim.DisplayGrossG)) + " " + _spec.UnitText +
                            "    皮重 " + _spec.FormatGrams(_sim.DisplayTareG) + " " + _spec.UnitText;
            if (_lcd.Footer != footer) _lcd.Footer = footer;

            _sentLabel.Text = "已发送 " + _sentFrames.ToString(CultureInfo.InvariantCulture) + " 帧";
        }

        private void UpdateLogCounts()
        {
            _logCounts.Text = "TX " + _sentFrames.ToString(CultureInfo.InvariantCulture) +
                              "  ·  RX " + _rxFrames.ToString(CultureInfo.InvariantCulture) +
                              "  ·  错误 " + _errorFrames.ToString(CultureInfo.InvariantCulture);
        }

        private void LogInfo(string message)
        {
            _log.Add("INFO", message, 0);
            UpdateLogCounts();
        }

        private void LogError(string message)
        {
            _errorFrames++;
            _log.Add("ERR", message, 0);
            UpdateLogCounts();
        }

        private void ShowHint(string message, bool warn)
        {
            if (_hint == null) return;
            _hint.Text = message;
            _hint.ForeColor = warn ? Theme.Danger : Theme.GreenText;
            _lastHint = message;

            var timer = new System.Windows.Forms.Timer { Interval = 2600 };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                timer.Dispose();
                if (!_closing && _hint.Text == message)
                {
                    _hint.Text = "双击数字可直接输入";
                    _hint.ForeColor = Theme.Muted;
                }
            };
            timer.Start();
        }

        // =====================================================================
        //  设置
        // =====================================================================
        private void OpenSettings()
        {
            int portsBefore = Com0Com.ChangeCounter;
            using (var form = new SettingsForm(_settings))
            {
                if (form.ShowDialog(this) != DialogResult.OK)
                {
                    RefreshPortsIfVirtualPortsChanged(portsBefore);
                    return;
                }
                RefreshPortsIfVirtualPortsChanged(portsBefore);

                _settings.AutoReconnect = form.AutoReconnect;
                _settings.StableText = form.StableText;
                _settings.UnstableText = form.UnstableText;
                _settings.OverloadText = form.OverloadText;
                _settings.LogMax = form.LogMax;
                _settings.Remember = form.Remember;
                _log.MaxRows = form.LogMax;

                if (_settings.Remember)
                {
                    // 勾上就立刻存一次，免得用户以为"点了没生效"
                    CaptureSettings();
                    string saveError;
                    if (_settings.Save(out saveError))
                        LogInfo("设置已记住：关闭后下次自动恢复（" + AppSettings.StorePath + "）");
                    else
                    {
                        _settings.Remember = false;
                        ShowHint("设置没能保存：" + saveError, true);
                    }
                }
                else
                {
                    AppSettings.DeleteStore();
                    LogInfo("已取消记住设置：关闭后回到默认值");
                }

                UpdateLcd();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 默认不写任何文件；只有用户勾了"记住本次设置"才存到 exe 同目录
            if (!_closing)
            {
                _closing = true;
                _tick.Stop();

                try
                {
                    if (_settings.Remember)
                    {
                        CaptureSettings();
                        string error;
                        if (!_settings.Save(out error) && !string.IsNullOrEmpty(error))
                        {
                            // 保存失败不拦退出，只告知一次
                            try
                            {
                                MessageBox.Show(this, "设置没能保存，本次仍可正常退出。\r\n\r\n" + error,
                                    "记住设置失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                            catch { }
                        }
                    }
                    else
                    {
                        AppSettings.DeleteStore();
                    }
                }
                catch { }

                try { _serial.Dispose(); } catch { }
            }
            base.OnFormClosing(e);
        }

        /// <summary>把界面上的当前状态读回 _settings（保存时用）。</summary>
        private void CaptureSettings()
        {
            try
            {
                _settings.Serial = CollectSerialConfig();
                _settings.Trigger = TriggerFromUi();

                int interval;
                if (int.TryParse(_intervalField.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out interval)
                    && interval >= 10 && interval <= 60000)
                    _settings.IntervalMs = interval;

                _settings.Template = _templateField.Text ?? _settings.Template;
                _settings.HexLog = _log.HexMode;

                _settings.CapacityG = _spec.CapacityG;
                _settings.DivisionG = _spec.DivisionG;
                _settings.Unit = _spec.IsUnitG ? "g" : "kg";
                _settings.TauMs = _sim.TauMs;
                _settings.NoisePercent = _noiseSlider.Value;
                _settings.StableWindowMs = _sim.StableWindowMs;
            }
            catch
            {
            }
        }


        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            _serial.FrameSent += bytes =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        _sentFrames++;
                        UpdateLogCounts();
                    }));
                }
                catch (InvalidOperationException) { }
            };

            _serial.FrameReceived += bytes =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        _rxFrames++;
                        string text = TextEncodings.Get(_settings.Serial.EncodingName).GetString(bytes);
                        _log.Add("RX", text, bytes.Length);
                        UpdateLogCounts();
                    }));
                }
                catch (InvalidOperationException) { }
            };

            _serial.Failed += message =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        LogError(message);
                        if (_serial.IsOpen) _serial.Close();
                        _serialChip.SetState(false, "已断开", true);
                        _btnOpenClose.Text = "打开串口";
                        UpdateSerialChip();
                        if (_settings.AutoReconnect)
                        {
                            _reconnectAttempt = 1;
                            _reconnectAccumMs = 0;
                            LogInfo("将在 2 秒后尝试自动重连…");
                        }
                    }));
                }
                catch (InvalidOperationException) { }
            };

            LogInfo("电子秤模拟器已就绪 · 当前规格 " + FormatCapacity(_spec.CapacityG) + " / 分度值 " + FormatDivision(_spec.DivisionG) + (_settings.Remember ? " · 已恢复上次设置" : " · 本次使用默认设置"));
            UpdateLogCounts();
            _lastTickMs = _clock.Elapsed.TotalMilliseconds;
            _tick.Start();
        }
    }
}
