using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace TransformerSizing
{
    /// <summary>Writes the sizing report as CSV (opens directly in Excel).</summary>
    public static class CsvExporter
    {
        public static void Export(string path, IEnumerable<TransformerResult> results, SizingSettings settings)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# Spare capacity {Num(settings.SparePercent)}%, overload threshold {Num(settings.OverloadThresholdPercent)}%");
            sb.AppendLine(string.Join(",",
                "Name", "Family : Type", "Phase", "Demand kVA", "Load source", "Required kVA",
                "Recommended kVA", "Existing kVA", "Existing loading %", "Overloaded", "Notes", "Element Id"));

            foreach (TransformerResult r in results)
            {
                sb.AppendLine(string.Join(",",
                    Q(r.Name), Q(r.FamilyAndType), Q(r.Phase),
                    Num(r.DemandKva), Q(r.LoadSource), Num(r.RequiredKva),
                    Num(r.RecommendedKva), Num(r.ExistingKva), Num(r.ExistingLoadingPercent),
                    r.IsOverloaded ? "Yes" : "No", Q(r.Notes), r.Id.Value.ToString(CultureInfo.InvariantCulture)));
            }

            // UTF-8 with BOM so Excel shows the Ø symbol correctly.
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
