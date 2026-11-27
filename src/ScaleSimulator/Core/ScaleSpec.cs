using System;
using System.Globalization;

namespace ScaleSimulator.Core
{
    public enum WeightUnit
    {
        Gram = 0,
        Kilogram = 1
    }

    /// <summary>
    /// 秤的规格：量程、分度值、显示单位。内部一律用「克」做 decimal 运算，
    /// 只在显示和输出时换算，避免 kg/g 来回换算的舍入误差。
    /// </summary>
    public sealed class ScaleSpec
    {
        public const decimal DefaultCapacityG = 5000m;   // 5 kg
        public const decimal DefaultDivisionG = 0.01m;   // 0.01 g

        public decimal CapacityG { get; set; }
        public decimal DivisionG { get; set; }
        public WeightUnit Unit { get; set; }

        public ScaleSpec()
        {
            CapacityG = DefaultCapacityG;
            DivisionG = DefaultDivisionG;
            Unit = WeightUnit.Gram;
        }

        public ScaleSpec(decimal capacityG, decimal divisionG, WeightUnit unit)
        {
            CapacityG = capacityG;
            DivisionG = divisionG;
            Unit = unit;
        }

        public ScaleSpec Clone()
        {
            return new ScaleSpec(CapacityG, DivisionG, Unit);
        }

        /// <summary>超载阈值：Max + 9e（OIML 习惯）。</summary>
        public decimal OverloadG { get { return CapacityG + 9m * DivisionG; } }

        public bool IsUnitG { get { return Unit == WeightUnit.Gram; } }

        public string UnitText { get { return IsUnitG ? "g" : "kg"; } }

        public decimal DisplayCapacity { get { return IsUnitG ? CapacityG : CapacityG / 1000m; } }

        public decimal DisplayDivision { get { return IsUnitG ? DivisionG : DivisionG / 1000m; } }

        /// <summary>显示小数位：由分度值推导（0.01 g → 2 位，1 g → 0 位，0.5 g → 1 位）。</summary>
        public int Decimals
        {
            get
            {
                decimal d = DisplayDivision;
                int n = 0;
                while (d != decimal.Truncate(d) && n < 5)
                {
                    d *= 10m;
                    n++;
                }
                return n;
            }
        }

        public decimal ToDisplay(decimal grams)
        {
            return IsUnitG ? grams : grams / 1000m;
        }

        public decimal FromDisplay(decimal value)
        {
            return IsUnitG ? value : value * 1000m;
        }

        /// <summary>把克值按分度值对齐（四舍五入到最近的分度）。</summary>
        public decimal Quantize(decimal grams)
        {
            if (DivisionG <= 0m) return grams;
            decimal steps = Math.Round(grams / DivisionG, MidpointRounding.AwayFromZero);
            return steps * DivisionG;
        }

        public string FormatGrams(decimal grams, string format = null)
        {
            decimal v = ToDisplay(grams);
            string f = string.IsNullOrEmpty(format) ? "F" + Decimals.ToString(CultureInfo.InvariantCulture) : format;
            return v.ToString(f, CultureInfo.InvariantCulture);
        }

        public string FormatDisplay(decimal displayValue, string format = null)
        {
            string f = string.IsNullOrEmpty(format) ? "F" + Decimals.ToString(CultureInfo.InvariantCulture) : format;
            return displayValue.ToString(f, CultureInfo.InvariantCulture);
        }

        /// <summary>规格是否自洽（量程 &gt; 0、分度值 &gt; 0 且能整除量程）。</summary>
        public bool Validate(out string error)
        {
            if (CapacityG <= 0m)
            {
                error = "量程必须大于 0";
                return false;
            }
            if (DivisionG <= 0m)
            {
                error = "分度值必须大于 0";
                return false;
            }
            if (DivisionG > CapacityG)
            {
                error = "分度值不能大于量程";
                return false;
            }
            decimal steps = CapacityG / DivisionG;
            if (decimal.Truncate(steps) != steps)
            {
                error = "分度值必须能整除量程";
                return false;
            }
            if (steps > 2000000m)
            {
                error = "分度数过大（超过 200 万），请调整量程或分度值";
                return false;
            }
            error = null;
            return true;
        }
    }
}
