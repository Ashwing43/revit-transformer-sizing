using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.UI;

namespace VoltageDrop
{
    /// <summary>Calculates own and cumulative voltage drop for every power circuit, and suggests conductor upsizing.</summary>
    public static class VoltageDropCalculator
    {
        // ------------------------------------------------------------------ main calculation

        public static List<CircuitResult> Calculate(Document doc, VdSettings s)
        {
            List<ElectricalSystem> circuits = new FilteredElementCollector(doc)
                .OfClass(typeof(ElectricalSystem))
                .Cast<ElectricalSystem>()
                .Where(c => c.SystemType == ElectricalSystemType.PowerCircuit)
                .ToList();

            // Map each piece of electrical equipment (panel, transformer, switchboard) to the circuit that feeds it.
            var feederOf = new Dictionary<ElementId, ElectricalSystem>();
            var feederIds = new HashSet<ElementId>();
            foreach (ElectricalSystem c in circuits)
            {
                foreach (Element e in c.Elements)
                {
                    if (e.Category?.BuiltInCategory == BuiltInCategory.OST_ElectricalEquipment)
                    {
                        feederOf[e.Id] = c;
                        feederIds.Add(c.Id);
                    }
                }
            }

            // Pass 1: each circuit's own drop, with the conductor data kept for upsizing.
            var results = new Dictionary<ElementId, CircuitResult>();
            var inputs = new Dictionary<ElementId, CircuitInputs>();
            foreach (ElectricalSystem c in circuits)
            {
                var (result, input) = ComputeOwn(c, s, feederIds.Contains(c.Id));
                results[c.Id] = result;
                inputs[c.Id] = input;
            }

            // Pass 2: walk up the feeder chain to the source or the nearest transformer secondary.
            var upstreamCache = new Dictionary<ElementId, (double vd, bool incomplete)>();
            foreach (ElectricalSystem c in circuits)
            {
                var (vd, incomplete) = Upstream(c, feederOf, results, upstreamCache, new HashSet<ElementId> { c.Id });
                results[c.Id].UpstreamVdPercent = vd;
                results[c.Id].UpstreamIncomplete = incomplete;
            }

            // Pass 3: pass/fail, upsizing suggestion, notes.
            foreach (CircuitResult r in results.Values)
            {
                Evaluate(r, inputs[r.Id], s);
            }

            return results.Values
                .OrderBy(r => r.Panel, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => PadNumber(r.CircuitNumber), StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>Conductor and circuit data needed to recompute the drop for a different wire size.</summary>
        private sealed class CircuitInputs
        {
            public Conductor? Conductor;
            public int Sets = 1;
            public bool Aluminum;
            public bool Steel;
            public string? Problem;
        }

        private static (CircuitResult, CircuitInputs) ComputeOwn(ElectricalSystem c, VdSettings s, bool isFeeder)
        {
            var r = new CircuitResult { Id = c.Id, IsFeeder = isFeeder };
            var input = new CircuitInputs();

            r.Panel = SafeString(() => c.PanelName);
            r.CircuitNumber = SafeString(() => c.CircuitNumber);
            r.LoadName = SafeString(() => c.LoadName);
            foreach (Element e in c.Elements) r.LoadIds.Add(e.Id);

            try
            {
                r.Poles = c.PolesNumber;
                r.Voltage = UnitUtils.ConvertFromInternalUnits(c.Voltage, UnitTypeId.Volts);
                r.LengthFt = UnitUtils.ConvertFromInternalUnits(c.Length, UnitTypeId.Feet);
                r.LoadAmps = UnitUtils.ConvertFromInternalUnits(c.ApparentCurrent, UnitTypeId.Amperes);
                r.BreakerAmps = UnitUtils.ConvertFromInternalUnits(c.Rating, UnitTypeId.Amperes);
                r.PowerFactor = c.PowerFactor > 0 && c.PowerFactor <= 1 ? c.PowerFactor : s.DefaultPowerFactor;
            }
            catch (Exception ex)
            {
                input.Problem = "Couldn't read circuit data: " + ex.Message;
                return (r, input);
            }

            WireType? wireType = null;
            try { wireType = c.WireType; } catch { }
            input.Aluminum = wireType?.WireMaterial?.Name?.IndexOf("alum", StringComparison.OrdinalIgnoreCase) >= 0;
            input.Steel = wireType?.Conduit == WireConduitType.Steel;
            r.Material = input.Aluminum ? "Al" : "Cu";
            r.Conduit = input.Steel ? "Steel" : "Non-mag";

            r.WireSize = SafeString(() => c.WireSizeString);
            if (!WireSizeParser.TryParse(r.WireSize, out Conductor? conductor, out int sets))
            {
                input.Problem = string.IsNullOrWhiteSpace(r.WireSize) ? "No wire size" : $"Can't read wire size '{r.WireSize}'";
                return (r, input);
            }
            input.Conductor = conductor;
            input.Sets = sets;
            r.Sets = sets;

            if (r.LengthFt <= 0) { input.Problem = "Circuit length is 0 (no path calculated)"; return (r, input); }
            if (r.Voltage <= 0) { input.Problem = "Circuit voltage is 0"; return (r, input); }

            r.VdAtLoad = VdPercent(r.LoadAmps, r, input, conductor!, s);
            r.VdAtBreaker = VdPercent(r.BreakerAmps, r, input, conductor!, s);
            r.VdAt125 = VdPercent(r.LoadAmps * 1.25, r, input, conductor!, s);

            r.BasisAmps = BasisAmps(r, s.Basis);
            r.VdPercent = s.Basis switch
            {
                CurrentBasis.BreakerRating => r.VdAtBreaker,
                CurrentBasis.Continuous125 => r.VdAt125,
                _ => r.VdAtLoad
            };

            if (r.VdPercent == null)
                input.Problem = $"{conductor!.Display} isn't available in aluminum";

            return (r, input);
        }

        private static double BasisAmps(CircuitResult r, CurrentBasis basis) => basis switch
        {
            CurrentBasis.BreakerRating => r.BreakerAmps,
            CurrentBasis.Continuous125 => r.LoadAmps * 1.25,
            _ => r.LoadAmps
        };

        /// <summary>
        /// Percent drop for one circuit. Single-phase (1 or 2 poles) uses a factor of 2 (out and back);
        /// three-phase uses √3. Parallel sets divide the drop.
        /// </summary>
        private static double? VdPercent(double amps, CircuitResult r, CircuitInputs input, Conductor conductor, VdSettings s)
        {
            if (amps <= 0) return 0;
            double factor = r.Poles >= 3 ? Math.Sqrt(3) : 2.0;
            double volts;

            if (s.Method == VdMethod.KFactor)
            {
                double k = input.Aluminum ? s.KAluminum : s.KCopper;
                volts = factor * k * amps * r.LengthFt / (conductor.CircularMils * input.Sets);
            }
            else
            {
                double? z = ConductorTable.EffectiveZ(conductor, input.Aluminum, input.Steel, r.PowerFactor);
                if (z == null) return null;
                volts = factor * amps * r.LengthFt * z.Value / 1000.0 / input.Sets;
            }

            return volts / r.Voltage * 100.0;
        }

        // ------------------------------------------------------------------ cumulative drop

        private static (double vd, bool incomplete) Upstream(
            ElectricalSystem circuit,
            Dictionary<ElementId, ElectricalSystem> feederOf,
            Dictionary<ElementId, CircuitResult> results,
            Dictionary<ElementId, (double, bool)> cache,
            HashSet<ElementId> visited)
        {
            if (cache.TryGetValue(circuit.Id, out var cached)) return cached;

            FamilyInstance? panel = null;
            try { panel = circuit.BaseEquipment; } catch { }

            (double, bool) value = (0, false);
            if (panel != null && !IsTransformer(panel) &&
                feederOf.TryGetValue(panel.Id, out ElectricalSystem? feeder) &&
                visited.Add(feeder.Id))
            {
                CircuitResult feederResult = results[feeder.Id];
                var (above, aboveIncomplete) = Upstream(feeder, feederOf, results, cache, visited);
                value = (above + (feederResult.VdPercent ?? 0), aboveIncomplete || !feederResult.VdPercent.HasValue);
            }

            cache[circuit.Id] = value;
            return value;
        }

        /// <summary>Voltage drop percentages restart on the secondary side of a transformer.</summary>
        private static bool IsTransformer(FamilyInstance fi)
        {
            Parameter? p = fi.get_Parameter(BuiltInParameter.RBS_FAMILY_CONTENT_SECONDARY_DISTRIBSYS);
            return p != null && p.HasValue && p.AsElementId() != ElementId.InvalidElementId;
        }

        // ------------------------------------------------------------------ pass / fail and upsizing

        private static void Evaluate(CircuitResult r, CircuitInputs input, VdSettings s)
        {
            var notes = new List<string>();
            if (input.Problem != null) notes.Add(input.Problem);

            if (r.VdPercent is double own && input.Conductor != null)
            {
                double total = own + r.UpstreamVdPercent;
                bool ownFails = own > s.CircuitLimitPercent;
                bool totalFails = total > s.TotalLimitPercent;
                r.Fails = ownFails || totalFails;

                if (ownFails) notes.Add($"Circuit drop {own:0.00}% > {s.CircuitLimitPercent:0.#}%");
                if (totalFails) notes.Add($"Total drop {total:0.00}% > {s.TotalLimitPercent:0.#}%");
                if (totalFails && !ownFails && r.UpstreamVdPercent > s.CircuitLimitPercent * 0.5)
                    notes.Add($"Upstream feeders contribute {r.UpstreamVdPercent:0.00}% - upsizing a feeder may help more");

                if (r.Fails) r.SuggestedWire = SuggestWire(r, input, s, notes);
            }

            if (r.UpstreamIncomplete) notes.Add("An upstream feeder couldn't be calculated, so the total may be low");
            r.Notes = string.Join("; ", notes);
        }

        /// <summary>Smallest conductor (same material, conduit and number of sets) that brings this circuit within both limits.</summary>
        private static string SuggestWire(CircuitResult r, CircuitInputs input, VdSettings s, List<string> notes)
        {
            int start = ConductorTable.IndexOf(input.Conductor!.Size);
            double amps = BasisAmps(r, s.Basis);

            for (int i = start + 1; i < ConductorTable.All.Count; i++)
            {
                Conductor candidate = ConductorTable.All[i];
                double? vd = VdPercent(amps, r, input, candidate, s);
                if (vd == null) continue;
                if (vd <= s.CircuitLimitPercent && vd + r.UpstreamVdPercent <= s.TotalLimitPercent)
                {
                    string sets = input.Sets > 1 ? $"{input.Sets} sets of " : "";
                    return $"{sets}{candidate.Display} ({vd:0.00}%)";
                }
            }

            if (s.TotalLimitPercent - r.UpstreamVdPercent <= 0)
                notes.Add("Upstream drop already uses the whole total limit - fix the feeder first");
            else
                notes.Add("No single conductor up to 1000 kcmil passes - add parallel sets or shorten the run");
            return "";
        }

        // ------------------------------------------------------------------ model changes

        /// <summary>Writes own and total VD % to the two circuit parameters, if they exist on the circuits.</summary>
        public static (int written, List<string> problems) WriteResults(Document doc, IEnumerable<CircuitResult> results, VdSettings s)
        {
            int written = 0;
            var problems = new List<string>();
            bool reportedMissing = false;

            using var t = new Transaction(doc, "Write voltage drop results");
            t.Start();

            foreach (CircuitResult r in results)
            {
                if (r.VdPercent == null) continue;
                if (doc.GetElement(r.Id) is not ElectricalSystem c) continue;

                Parameter? own = string.IsNullOrWhiteSpace(s.VdParameterName) ? null : c.LookupParameter(s.VdParameterName);
                Parameter? total = string.IsNullOrWhiteSpace(s.TotalVdParameterName) ? null : c.LookupParameter(s.TotalVdParameterName);

                if (own == null && total == null)
                {
                    if (!reportedMissing)
                    {
                        problems.Add($"Circuits don't have '{s.VdParameterName}' or '{s.TotalVdParameterName}'. " +
                                     "Add them as project parameters on the Electrical Circuits category.");
                        reportedMissing = true;
                    }
                    continue;
                }

                bool ok = true;
                if (own != null) ok &= SetPercent(own, r.VdPercent.Value);
                if (total != null && r.TotalVdPercent.HasValue) ok &= SetPercent(total, r.TotalVdPercent.Value);

                if (ok) written++;
                else problems.Add($"{r.Panel}-{r.CircuitNumber}: parameter is read-only or the wrong type");
            }

            if (written > 0) t.Commit(); else t.RollBack();
            return (written, problems);
        }

        private static bool SetPercent(Parameter p, double percent)
        {
            if (p.IsReadOnly) return false;
            double rounded = Math.Round(percent, 2);
            return p.StorageType switch
            {
                StorageType.Double => p.Set(rounded),
                StorageType.String => p.Set($"{rounded:0.00}%"),
                _ => false
            };
        }

        /// <summary>Colours the loads of failing circuits red in the active view and selects them.</summary>
        public static int HighlightFailures(UIDocument uidoc, IEnumerable<CircuitResult> results)
        {
            Document doc = uidoc.Document;
            View view = doc.ActiveView;

            List<ElementId> ids = results.Where(r => r.Fails).SelectMany(r => r.LoadIds).Distinct().ToList();

            if (ids.Count > 0 && view.AreGraphicsOverridesAllowed())
            {
                var red = new Color(220, 30, 30);
                var ogs = new OverrideGraphicSettings()
                    .SetProjectionLineColor(red)
                    .SetProjectionLineWeight(8);

                FillPatternElement? solid = new FilteredElementCollector(doc)
                    .OfClass(typeof(FillPatternElement))
                    .Cast<FillPatternElement>()
                    .FirstOrDefault(f => f.GetFillPattern().IsSolidFill);
                if (solid != null)
                    ogs.SetSurfaceForegroundPatternId(solid.Id).SetSurfaceForegroundPatternColor(red);

                using var t = new Transaction(doc, "Highlight voltage drop failures");
                t.Start();
                foreach (ElementId id in ids)
                {
                    try { view.SetElementOverrides(id, ogs); }
                    catch (Autodesk.Revit.Exceptions.ApplicationException) { /* element not in view or locked by template */ }
                }
                t.Commit();
            }

            uidoc.Selection.SetElementIds(ids);
            return ids.Count;
        }

        public static void ClearHighlights(UIDocument uidoc, IEnumerable<CircuitResult> results)
        {
            Document doc = uidoc.Document;
            View view = doc.ActiveView;
            if (!view.AreGraphicsOverridesAllowed()) return;

            using var t = new Transaction(doc, "Clear voltage drop highlights");
            t.Start();
            foreach (ElementId id in results.SelectMany(r => r.LoadIds).Distinct())
            {
                try { view.SetElementOverrides(id, new OverrideGraphicSettings()); }
                catch (Autodesk.Revit.Exceptions.ApplicationException) { }
            }
            t.Commit();
            uidoc.Selection.SetElementIds(new List<ElementId>());
        }

        // ------------------------------------------------------------------ helpers

        private static string SafeString(Func<string?> get)
        {
            try { return get() ?? ""; } catch { return ""; }
        }

        /// <summary>Sorts circuit numbers like "2,4,6" and "10" naturally.</summary>
        private static string PadNumber(string text)
        {
            string first = text.Split(',')[0].Trim();
            return int.TryParse(first, out int n) ? n.ToString("D4") : text;
        }
    }
}
