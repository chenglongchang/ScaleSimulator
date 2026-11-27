using System;
using System.Collections.Generic;

namespace ScaleSimulator.Core
{
    /// <summary>
    /// 重量仿真：目标值 → 一阶惯性跟随 → 叠加噪声 → 按分度值量化 → 稳定判定。
    /// 纯逻辑，不碰界面；由界面定时器以固定 dt 驱动。
    /// </summary>
    public sealed class WeightSimulator
    {
        private readonly Random _random = new Random();
        private readonly Queue<Sample> _history = new Queue<Sample>();
        private double _noiseGauss;
        private bool _hasNoise;
        private double _sinceNoiseMs;
        private double _settleLeftMs;
        private long _clockMs;

        public ScaleSpec Spec { get; private set; }

        /// <summary>目标毛重（克）。</summary>
        public decimal TargetG { get; set; }

        /// <summary>当前毛重（克，未量化）。</summary>
        public decimal GrossG { get; private set; }

        public decimal TareG { get; private set; }

        /// <summary>跟随时间常数（毫秒），0 表示瞬间到位。</summary>
        public double TauMs { get; set; }

        /// <summary>噪声幅度（单位：分度值 e）。</summary>
        public double NoiseE { get; set; }

        /// <summary>稳定判定窗口（毫秒）。</summary>
        public double StableWindowMs { get; set; }

        public bool Stable { get; private set; }

        public bool Overload
        {
            get { return DisplayNetG > Spec.OverloadG; }
        }

        /// <summary>量化后的显示净重（克）。</summary>
        public decimal DisplayNetG
        {
            get { return Spec.Quantize(GrossG - TareG); }
        }

        public decimal DisplayGrossG
        {
            get { return Spec.Quantize(GrossG); }
        }

        public decimal DisplayTareG
        {
            get { return Spec.Quantize(TareG); }
        }

        public WeightSimulator(ScaleSpec spec)
        {
            Spec = spec;
            TauMs = 300;
            NoiseE = 0.3;
            StableWindowMs = 300;
            GrossG = 0m;
            TargetG = 0m;
            TareG = 0m;
        }

        public void AttachSpec(ScaleSpec spec)
        {
            Spec = spec;
            _history.Clear();
            // 换规格后旧的目标值可能超出新量程，夹一下
            if (TargetG > Spec.CapacityG) TargetG = Spec.CapacityG;
            if (TargetG < 0m) TargetG = 0m;
            if (GrossG > Spec.CapacityG) GrossG = Spec.CapacityG;
            TareG = Spec.Quantize(TareG);
        }

        public void Advance(double dtMs)
        {
            if (dtMs <= 0) return;
            if (dtMs > 500) dtMs = 500; // 窗口被拖动/系统休眠后不要一次跳很远
            _clockMs += (long)Math.Round(dtMs);

            if (TauMs <= 1)
            {
                GrossG = TargetG;
            }
            else
            {
                // 一阶惯性：v += (target - v) * dt / tau，dt 大时收敛系数上限 1
                double k = Math.Min(1.0, dtMs / TauMs);
                GrossG = GrossG + (TargetG - GrossG) * (decimal)k;

                // 指数收敛尾部不会真正到 0，按"3τ 内基本到位"收口，避免永远差几个分度
                if (_settleLeftMs > 0)
                {
                    _settleLeftMs -= dtMs;
                    if (_settleLeftMs <= 0) GrossG = TargetG;
                }
                else if (Spec.DivisionG > 0m && Math.Abs(TargetG - GrossG) < Spec.DivisionG * 0.5m)
                {
                    GrossG = TargetG;
                }
            }

            UpdateNoise(dtMs);

            decimal displayNet = DisplayNetG;
            _history.Enqueue(new Sample(_clockMs, displayNet));
            while (_history.Count > 0 && _clockMs - _history.Peek().Tick > StableWindowMs * 2)
                _history.Dequeue();

            Stable = EvaluateStable(displayNet);
        }

        private bool EvaluateStable(decimal displayNet)
        {
            if (Spec.DivisionG <= 0m) return true;

            // 条件一：目标与当前值的差在 1e 内（还在爬升时不算稳定）
            if (Math.Abs(GrossG - TargetG) > Spec.DivisionG * 1.0m) return false;

            long now = _clockMs;
            decimal min = displayNet;
            decimal max = displayNet;
            int count = 0;

            foreach (var s in _history)
            {
                if (now - s.Tick > StableWindowMs) continue;
                count++;
                if (s.Value < min) min = s.Value;
                if (s.Value > max) max = s.Value;
            }

            if (count < 3) return false;

            // 条件二：稳定窗口内极差 ≤ 1e
            return max - min <= Spec.DivisionG * 1.0001m;
        }

        /// <summary>
        /// 噪声用「每 100ms 更新一次平滑噪声」的方式，避免 30fps 抖动成马赛克；
        /// 幅度以分度值为单位，0 表示完全干净。
        /// </summary>
        private void UpdateNoise(double dtMs)
        {
            _sinceNoiseMs += dtMs;
            if (!_hasNoise || _sinceNoiseMs >= 100)
            {
                _sinceNoiseMs = 0;
                _noiseGauss = NextGaussian();
                _hasNoise = true;
            }
        }

        private double NextGaussian()
        {
            double u1 = 1.0 - _random.NextDouble();
            double u2 = _random.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }

        /// <summary>显示值 = 平滑值 + 噪声（噪声不写回 GrossG，避免噪声被积分）。稳定后不再叠加噪声，与真秤的稳定滤波一致。</summary>
        public decimal NoisyGrossG
        {
            get
            {
                if (NoiseE <= 0 || Stable) return GrossG;
                double sigma = NoiseE * (double)Spec.DivisionG * 0.35;
                return GrossG + (decimal)(_noiseGauss * sigma);
            }
        }

        /// <summary>显示净值（带噪声，量化后）。</summary>
        public decimal DisplayNetWithNoiseG
        {
            get { return Spec.Quantize(NoisyGrossG - TareG); }
        }

        public void Tare()
        {
            TareG = Spec.Quantize(GrossG);
            ArmSettle();
            _history.Clear();
        }

        public void ClearTare()
        {
            TareG = 0m;
            ArmSettle();
            _history.Clear();
        }

        public void Zero()
        {
            TargetG = 0m;
            GrossG = 0m;
            TareG = 0m;
            _settleLeftMs = 0;
            _history.Clear();
            Stable = false;
        }

        /// <summary>直接设定净重目标（界面输入/滑块用，单位：克，指净重）。</summary>
        public void SetNetTarget(decimal netGrams)
        {
            if (netGrams < 0m) netGrams = 0m;
            if (netGrams > Spec.CapacityG) netGrams = Spec.CapacityG;
            TargetG = netGrams + TareG;
            ArmSettle();
        }

        /// <summary>强制设定净重目标（允许超出量程，用于"模拟超载"演示）。</summary>
        public void ForceNetTarget(decimal netGrams)
        {
            if (netGrams < 0m) netGrams = 0m;
            TargetG = netGrams + TareG;
            ArmSettle();
        }

        /// <summary>目标变化后给一段"基本到位"的收口时间，之后直接吸附到目标值。</summary>
        private void ArmSettle()
        {
            _settleLeftMs = (TauMs <= 1 ? 0 : TauMs * 3.0) + 1.0;
        }

        public decimal NetTargetG
        {
            get { return TargetG - TareG; }
        }

        private struct Sample
        {
            public readonly long Tick;
            public readonly decimal Value;

            public Sample(long tick, decimal value)
            {
                Tick = tick;
                Value = value;
            }
        }
    }
}
