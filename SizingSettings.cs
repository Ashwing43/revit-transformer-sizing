using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace TransformerSizing
{
    /// <summary>User settings, saved to %AppData%\TransformerSizing\settings.json.</summary>
    public class SizingSettings
    {
        /// <summary>Instance parameter on the transformer family that holds its kVA rating.</summary>
        public string RatingParameterName { get; set; } = "kVA";

        /// <summary>Spare / growth capacity added on top of the demand load before picking a size.</summary>
        public double SparePercent { get; set; } = 25;

        /// <summary>A transformer is flagged as overloaded when demand exceeds this % of its current rating.</summary>
        public double OverloadThresholdPercent { get; set; } = 100;

        /// <summary>Fallback: electrical equipment whose family or type name contains this is treated as a transformer.</summary>
        public string NameKeyword { get; set; } = "Transformer";

        /// <summary>Standard NEC/ANSI three-phase ratings (kVA), typical dry-type and pad-mount sizes.</summary>
        public List<double> ThreePhaseSizes { get; set; } = new()
            { 15, 30, 45, 75, 112.5, 150, 225, 300, 500, 750, 1000, 1500, 2000, 2500 };

        /// <summary>Standard NEC/ANSI single-phase ratings (kVA).</summary>
        public List<double> SinglePhaseSizes { get; set; } = new()
            { 5, 7.5, 10, 15, 25, 37.5, 50, 75, 100, 167, 250, 333, 500 };

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TransformerSizing", "settings.json");

        public static SizingSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<SizingSettings>(File.ReadAllText(FilePath)) ?? new SizingSettings();
            }
            catch
            {
                // Corrupt or unreadable file: fall back to defaults.
            }
            return new SizingSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // Settings are a convenience; never fail the command over them.
            }
        }
    }
}
