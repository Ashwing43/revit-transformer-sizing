using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace VoltageDrop
{
    /// <summary>One row of the voltage drop report.</summary>
    public class CircuitResult
    {
        public ElementId Id { get; set; } = ElementId.InvalidElementId;
        public List<ElementId> LoadIds { get; set; } = new();

        public string Panel { get; set; } = "";
        public string CircuitNumber { get; set; } = "";
        public string LoadName { get; set; } = "";
        public bool IsFeeder { get; set; }
        public string CircuitType => IsFeeder ? "Feeder" : "Branch";

        public int Poles { get; set; }
        public double Voltage { get; set; }
        public double LengthFt { get; set; }
        public double LoadAmps { get; set; }
        public double BreakerAmps { get; set; }
        public double PowerFactor { get; set; }

        /// <summary>Amps used for pass/fail, per the chosen current basis.</summary>
        public double BasisAmps { get; set; }

        public string WireSize { get; set; } = "";
        public int Sets { get; set; } = 1;
        public string Material { get; set; } = "";
        public string Conduit { get; set; } = "";
        public string MaterialAndConduit => $"{Material} / {Conduit}";

        /// <summary>Own drop at each of the three current bases (percent of circuit voltage).</summary>
        public double? VdAtLoad { get; set; }
        public double? VdAtBreaker { get; set; }
        public double? VdAt125 { get; set; }

        /// <summary>Own drop at the chosen basis.</summary>
        public double? VdPercent { get; set; }

        /// <summary>Sum of feeder drops between the source (or transformer secondary) and this circuit's panel.</summary>
        public double UpstreamVdPercent { get; set; }
        public bool UpstreamIncomplete { get; set; }
        public double? TotalVdPercent => VdPercent.HasValue ? VdPercent + UpstreamVdPercent : null;

        public bool Computed => VdPercent.HasValue;
        public bool Fails { get; set; }
        public bool NeedsAttention => !Computed || (!Fails && UpstreamIncomplete);

        public string SuggestedWire { get; set; } = "";
        public string Notes { get; set; } = "";
    }
}
