using System;
using System.IO;
using System.Text.Json;

namespace VoltageDrop
{
    public enum VdMethod
    {
        /// <summary>NEC Chapter 9 Table 9 effective impedance: Z = R·cosθ + X·sinθ.</summary>
        NecTable9 = 0,
        /// <summary>Hand-calc method: VD = 2·K·I·L / CM (or √3 for three-phase).</summary>
        KFactor = 1
    }

    public enum CurrentBasis
    {
        LoadCurrent = 0,
        BreakerRating = 1,
        Continuous125 = 2
    }

    /// <summary>User settings, saved to %AppData%\VoltageDrop\settings.json.</summary>
    public class VdSettings
    {
        public VdMethod Method { get; set; } = VdMethod.NecTable9;
        public CurrentBasis Basis { get; set; } = CurrentBasis.LoadCurrent;

        /// <summary>Limit for a single circuit's own drop (NEC 210.19 / 215.2 informational notes: 3%).</summary>
        public double CircuitLimitPercent { get; set; } = 3.0;

        /// <summary>Limit for feeder + branch combined, from the source to the load (informational notes: 5%).</summary>
        public double TotalLimitPercent { get; set; } = 5.0;

        /// <summary>Used when a circuit has no power factor in Revit.</summary>
        public double DefaultPowerFactor { get; set; } = 0.9;

        /// <summary>K constants for the K-factor method (ohm·cmil/ft at 75°C).</summary>
        public double KCopper { get; set; } = 12.9;
        public double KAluminum { get; set; } = 21.2;

        /// <summary>Electrical Circuits parameters the results are written to (create them as project parameters).</summary>
        public string VdParameterName { get; set; } = "VD Percent";
        public string TotalVdParameterName { get; set; } = "VD Total Percent";

        public bool FailuresOnly { get; set; }

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "VoltageDrop", "settings.json");

        public static VdSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<VdSettings>(File.ReadAllText(FilePath)) ?? new VdSettings();
            }
            catch { }
            return new VdSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }
    }
}
