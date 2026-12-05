using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace VoltageDrop
{
    /// <summary>Writes the voltage drop report as CSV (opens directly in Excel).</summary>
    public static class CsvExporter
    {
        public static void Export(string path, IEnumerable<CircuitResult> results, VdSettings s)
        {
            string method = s.Method == VdMethod.NecTable9 ? "NEC Ch. 9 Table 9" : "K-factor";
            string basis = s.Basis switch
            {
                CurrentBasis.BreakerRating => "breaker rating",
                CurrentBasis.Continuous125 => "load x 125%",
                _ => "load current"
            };

            var sb = new StringBuilder();
            sb.AppendLine($"# Method: {method}; pass/fail on {basis}; circuit limit {Num(s.CircuitLimitPercent)}%, total limit {Num(s.TotalLimitPercent)}%");
            sb.AppendLine(string.Join(",",
                "Panel", "Circuit", "Load", "Type", "Poles", "Voltage", "Length ft",
                "Load A", "Breaker A", "Power factor", "Wire", "Material", "Conduit",
                "VD % @ load", "VD % @ breaker", "VD % @ 125%", "VD % (basis)",
                "Upstream VD %", "Total VD %", "Pass", "Suggested wire", "Notes", "Element Id"));

            foreach (CircuitResult r in results)
            {
                sb.AppendLine(string.Join(",",
                    Q(r.Panel), Q(r.CircuitNumber), Q(r.LoadName), r.CircuitType, r.Poles.ToString(CultureInfo.InvariantCulture),
                    Num(r.Voltage), Num(r.LengthFt), Num(r.LoadAmps), Num(r.BreakerAmps), Num(r.PowerFactor),
                    Q(r.WireSize), r.Material, r.Conduit,
                    Num(r.VdAtLoad), Num(r.VdAtBreaker), Num(r.VdAt125), Num(r.VdPercent),
                    Num(r.UpstreamVdPercent), Num(r.TotalVdPercent),
                    r.Computed ? (r.Fails ? "No" : "Yes") : "",
                    Q(r.SuggestedWire), Q(r.Notes), r.Id.Value.ToString(CultureInfo.InvariantCulture)));
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static string Num(double? value) =>
            value.HasValue ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) : "";

        private static string Q(string? text)
        {
            text ??= "";
            return text.Any(c => c == ',' || c == '"' || c == '\n' || c == '\r')
                ? "\"" + text.Replace("\"", "\"\"") + "\""
                : text;
        }
    }
}
