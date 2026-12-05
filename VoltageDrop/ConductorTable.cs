using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace VoltageDrop
{
    /// <summary>
    /// One conductor size. Resistance and reactance are ohms per 1000 ft at 75°C for three single
    /// conductors in conduit, per NEC Chapter 9 Table 9. Circular mils per Chapter 9 Table 8.
    /// "Pvc" columns are used for any non-magnetic conduit.
    /// </summary>
    public sealed record Conductor(
        string Size,
        double CircularMils,
        double XlPvc, double XlSteel,
        double RCuPvc, double RCuSteel,
        double? RAlPvc, double? RAlSteel)
    {
        public bool IsKcmil => !Size.Contains('/') && double.Parse(Size, CultureInfo.InvariantCulture) >= 250;
        public string Display => IsKcmil ? $"{Size} kcmil" : $"#{Size}";
    }

    public static class ConductorTable
    {
        // Verify against the NEC edition your project uses; values are from Chapter 9 Tables 8 and 9.
        public static readonly IReadOnlyList<Conductor> All = new List<Conductor>
        {
            //          size     cmil     XL pvc  XL stl  R Cu pvc R Cu stl R Al pvc R Al stl
            new Conductor("14",    4110,  0.058, 0.073, 3.1,    3.1,    null,   null),
            new Conductor("12",    6530,  0.054, 0.068, 2.0,    2.0,    3.2,    3.2),
            new Conductor("10",   10380,  0.050, 0.063, 1.2,    1.2,    2.0,    2.0),
            new Conductor("8",    16510,  0.052, 0.065, 0.78,   0.78,   1.3,    1.3),
            new Conductor("6",    26240,  0.051, 0.064, 0.49,   0.49,   0.81,   0.81),
            new Conductor("4",    41740,  0.048, 0.060, 0.31,   0.31,   0.51,   0.51),
            new Conductor("3",    52620,  0.047, 0.059, 0.25,   0.25,   0.40,   0.40),
            new Conductor("2",    66360,  0.045, 0.057, 0.19,   0.20,   0.32,   0.32),
            new Conductor("1",    83690,  0.046, 0.057, 0.15,   0.16,   0.25,   0.25),
            new Conductor("1/0", 105600,  0.044, 0.055, 0.12,   0.12,   0.20,   0.20),
            new Conductor("2/0", 133100,  0.043, 0.054, 0.10,   0.10,   0.16,   0.16),
            new Conductor("3/0", 167800,  0.042, 0.052, 0.077,  0.079,  0.13,   0.13),
            new Conductor("4/0", 211600,  0.041, 0.051, 0.062,  0.063,  0.10,   0.10),
            new Conductor("250", 250000,  0.041, 0.052, 0.052,  0.054,  0.085,  0.086),
            new Conductor("300", 300000,  0.041, 0.051, 0.044,  0.045,  0.071,  0.072),
            new Conductor("350", 350000,  0.040, 0.050, 0.038,  0.039,  0.061,  0.063),
            new Conductor("400", 400000,  0.040, 0.049, 0.033,  0.035,  0.054,  0.055),
            new Conductor("500", 500000,  0.039, 0.048, 0.027,  0.029,  0.043,  0.045),
            new Conductor("600", 600000,  0.039, 0.048, 0.023,  0.025,  0.036,  0.038),
            new Conductor("750", 750000,  0.038, 0.048, 0.019,  0.021,  0.029,  0.031),
            new Conductor("1000",1000000, 0.037, 0.046, 0.015,  0.018,  0.023,  0.025),
        };

        public static int IndexOf(string size) =>
            All.ToList().FindIndex(c => string.Equals(c.Size, size, StringComparison.OrdinalIgnoreCase));

        /// <summary>Effective impedance in ohms per 1000 ft, or null if the size isn't made in that material.</summary>
        public static double? EffectiveZ(Conductor c, bool aluminum, bool steelConduit, double powerFactor)
        {
            double? r = aluminum
                ? (steelConduit ? c.RAlSteel : c.RAlPvc)
                : (steelConduit ? c.RCuSteel : c.RCuPvc);
            if (r == null) return null;

            double x = steelConduit ? c.XlSteel : c.XlPvc;
            double pf = Math.Clamp(powerFactor, 0.01, 1.0);
            double sin = Math.Sqrt(1 - pf * pf);
            return r.Value * pf + x * sin;
        }
    }

    /// <summary>Reads Revit's wire size string, e.g. "3-#10, 1-#10", "#12", "2 Sets of 4-#3/0, 1-#4", "4-250 MCM".</summary>
    public static class WireSizeParser
    {
        private static readonly Regex SetsRegex = new(@"(\d+)\s*sets?\s*of", RegexOptions.IgnoreCase);

        // First match is the hot conductor; Revit lists hots first and ground last.
        private static readonly Regex SizeRegex = new(
            @"#\s*(\d/0|\d+)|(\d+)\s*(?:kcmil|mcm)|(\d/0|\d+)\s*awg",
            RegexOptions.IgnoreCase);

        public static bool TryParse(string? text, out Conductor? conductor, out int sets)
        {
            conductor = null;
            sets = 1;
            if (string.IsNullOrWhiteSpace(text)) return false;

            Match setsMatch = SetsRegex.Match(text);
            if (setsMatch.Success && int.TryParse(setsMatch.Groups[1].Value, out int s) && s > 0)
                sets = s;

            Match m = SizeRegex.Match(text);
            if (!m.Success) return false;

            string size = m.Groups[1].Success ? m.Groups[1].Value
                        : m.Groups[2].Success ? m.Groups[2].Value
                        : m.Groups[3].Value;

            int index = ConductorTable.IndexOf(size);
            if (index < 0) return false;
            conductor = ConductorTable.All[index];
            return true;
        }
    }
}
