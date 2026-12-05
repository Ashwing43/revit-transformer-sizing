using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.UI;

namespace TransformerSizing
{
    /// <summary>Finds transformers, works out their demand load, picks a standard size, and writes it back.</summary>
    public static class TransformerSizer
    {
        // ------------------------------------------------------------------ discovery

        public static List<FamilyInstance> FindTransformers(Document doc, SizingSettings settings)
        {
            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_ElectricalEquipment)
                .WhereElementIsNotElementType()
                .OfType<FamilyInstance>()
                .Where(fi => IsTransformer(fi, settings))
                .ToList();
        }

        private static bool IsTransformer(FamilyInstance fi, SizingSettings settings)
        {
            // Revit transformer families carry a Secondary Distribution System parameter.
            Parameter? secondary = fi.get_Parameter(BuiltInParameter.RBS_FAMILY_CONTENT_SECONDARY_DISTRIBSYS);
            if (secondary != null && secondary.HasValue && secondary.AsElementId() != ElementId.InvalidElementId)
                return true;

            // Fallback for families where that parameter isn't set yet.
            if (string.IsNullOrWhiteSpace(settings.NameKeyword)) return false;
            string name = $"{fi.Symbol?.FamilyName} {fi.Symbol?.Name}";
            return name.IndexOf(settings.NameKeyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ------------------------------------------------------------------ calculation

        public static List<TransformerResult> Calculate(Document doc, SizingSettings settings)
        {
            var results = new List<TransformerResult>();

            foreach (FamilyInstance fi in FindTransformers(doc, settings))
            {
                bool singlePhase = IsSinglePhase(doc, fi);
                var (demandKva, source) = GetDemandKva(fi);

                var r = new TransformerResult
                {
                    Id = fi.Id,
                    Name = GetDisplayName(fi),
                    FamilyAndType = $"{fi.Symbol?.FamilyName} : {fi.Symbol?.Name}",
                    Phase = singlePhase ? "1Ø" : "3Ø",
                    DemandKva = demandKva,
                    LoadSource = source,
                    RequiredKva = demandKva * (1 + settings.SparePercent / 100.0)
                };

                IEnumerable<double> sizes = (singlePhase ? settings.SinglePhaseSizes : settings.ThreePhaseSizes).OrderBy(x => x);
                r.RecommendedKva = demandKva > 0
                    ? sizes.Where(x => x >= r.RequiredKva - 1e-6).Select(x => (double?)x).FirstOrDefault()
                    : null;

                Parameter? ratingParam = FindRatingParameter(fi, settings.RatingParameterName, out bool isType);
                r.RatingParameterFound = ratingParam != null;
                r.RatingIsTypeParameter = isType;
                r.ExistingKva = ratingParam != null ? ReadKva(ratingParam) : null;

                if (r.ExistingKva is double existing && existing > 0)
                {
                    r.ExistingLoadingPercent = demandKva / existing * 100.0;
                    r.IsOverloaded = r.ExistingLoadingPercent > settings.OverloadThresholdPercent;
                }

                r.Notes = BuildNotes(r, settings);
                results.Add(r);
            }

            return results.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static string BuildNotes(TransformerResult r, SizingSettings s)
        {
            var notes = new List<string>();
            if (r.DemandKva <= 0) notes.Add("No downstream load found");
            else if (r.RecommendedKva == null) notes.Add("Exceeds largest standard size - split the load or add sizes");
            if (r.IsOverloaded) notes.Add($"Overloaded at current rating ({r.ExistingLoadingPercent:0}%)");
            if (!r.RatingParameterFound) notes.Add($"Parameter '{s.RatingParameterName}' not found");
            else if (r.RatingIsTypeParameter) notes.Add("Rating is a type parameter - change the type instead");
            if (r.ExistingKva.HasValue && r.RecommendedKva.HasValue && r.ExistingKva > r.RecommendedKva * 1.5)
                notes.Add("Current rating looks oversized");
            return string.Join("; ", notes);
        }

        private static string GetDisplayName(FamilyInstance fi)
        {
            foreach (BuiltInParameter bip in new[] { BuiltInParameter.RBS_ELEC_PANEL_NAME, BuiltInParameter.ALL_MODEL_MARK })
            {
                string? value = fi.get_Parameter(bip)?.AsString();
                if (!string.IsNullOrWhiteSpace(value)) return value!;
            }
            return $"{fi.Name} [{fi.Id.Value}]";
        }

        private static bool IsSinglePhase(Document doc, FamilyInstance fi)
        {
            // The secondary side decides which size table applies; fall back to the primary system.
            foreach (BuiltInParameter bip in new[]
                     {
                         BuiltInParameter.RBS_FAMILY_CONTENT_SECONDARY_DISTRIBSYS,
                         BuiltInParameter.RBS_FAMILY_CONTENT_DISTRIBUTION_SYSTEM
                     })
            {
                ElementId? id = fi.get_Parameter(bip)?.AsElementId();
                if (id != null && id != ElementId.InvalidElementId && doc.GetElement(id) is DistributionSysType dist)
                    return dist.ElectricalPhase == ElectricalPhase.SinglePhase;
            }
            return false;
        }

        /// <summary>
        /// Demand load in kVA. Order of preference:
        /// 1. The transformer's own "Total Estimated Demand" (Revit applies demand factors for us).
        /// 2. Sum of "Total Estimated Demand" of each panel fed from the transformer.
        /// 3. Connected (apparent) load of the feeder circuit, for loads that aren't panels.
        /// </summary>
        private static (double kva, string source) GetDemandKva(FamilyInstance fi)
        {
            double own = ReadApparentPowerKva(fi.get_Parameter(BuiltInParameter.RBS_ELEC_PANEL_TOTAL_DEMAND_PARAM));
            if (own > 0) return (own, "Transformer estimated demand");

            double panelDemand = 0, connected = 0;
            ISet<ElectricalSystem>? systems = fi.MEPModel?.GetAssignedElectricalSystems();
            if (systems != null)
            {
                foreach (ElectricalSystem sys in systems)
                {
                    if (sys.BaseEquipment?.Id != fi.Id) continue; // only circuits fed FROM this transformer

                    double sysDemand = 0;
                    foreach (Element e in sys.Elements)
                        sysDemand += ReadApparentPowerKva(e.get_Parameter(BuiltInParameter.RBS_ELEC_PANEL_TOTAL_DEMAND_PARAM));

                    if (sysDemand > 0)
                        panelDemand += sysDemand;
                    else
                        connected += UnitUtils.ConvertFromInternalUnits(sys.ApparentLoad, UnitTypeId.KilovoltAmperes);
                }
            }

            if (panelDemand > 0 && connected > 0) return (panelDemand + connected, "Panel demand + connected load");
            if (panelDemand > 0) return (panelDemand, "Downstream panel demand");
            if (connected > 0) return (connected, "Connected load (no demand factors)");
            return (0, "None");
        }

        private static double ReadApparentPowerKva(Parameter? p)
        {
            if (p == null || !p.HasValue || p.StorageType != StorageType.Double) return 0;
            return UnitUtils.ConvertFromInternalUnits(p.AsDouble(), UnitTypeId.KilovoltAmperes);
        }

        // ------------------------------------------------------------------ rating parameter

        private static Parameter? FindRatingParameter(FamilyInstance fi, string name, out bool isType)
        {
            isType = false;
            if (string.IsNullOrWhiteSpace(name)) return null;

            Parameter? p = fi.LookupParameter(name);
            if (p != null) return p;

            p = fi.Symbol?.LookupParameter(name);
            if (p != null) isType = true;
            return p;
        }

        /// <summary>Picks the right unit for a parameter: apparent power, real power, or a plain number already in kVA.</summary>
        private static ForgeTypeId? PowerUnitFor(Parameter p)
        {
            ForgeTypeId spec = p.Definition.GetDataType();
            if (!UnitUtils.IsMeasurableSpec(spec)) return null;
            if (UnitUtils.IsValidUnit(spec, UnitTypeId.KilovoltAmperes)) return UnitTypeId.KilovoltAmperes;
            if (UnitUtils.IsValidUnit(spec, UnitTypeId.Kilowatts)) return UnitTypeId.Kilowatts;
            return null;
        }

        private static double? ReadKva(Parameter p)
        {
            if (!p.HasValue) return null;
            switch (p.StorageType)
            {
                case StorageType.Double:
                    ForgeTypeId? unit = PowerUnitFor(p);
                    return unit != null ? UnitUtils.ConvertFromInternalUnits(p.AsDouble(), unit) : p.AsDouble();
                case StorageType.Integer:
                    return p.AsInteger();
                case StorageType.String:
                    Match m = Regex.Match(p.AsString() ?? "", @"\d+(\.\d+)?");
                    return m.Success ? double.Parse(m.Value, CultureInfo.InvariantCulture) : null;
                default:
                    return null;
            }
        }

        private static bool WriteKva(Parameter p, double kva)
        {
            if (p.IsReadOnly) return false;
            switch (p.StorageType)
            {
                case StorageType.Double:
                    ForgeTypeId? unit = PowerUnitFor(p);
                    return p.Set(unit != null ? UnitUtils.ConvertToInternalUnits(kva, unit) : kva);
                case StorageType.Integer:
                    return p.Set((int)Math.Round(kva)); // 112.5 rounds - use a Number/Power parameter for half sizes
                case StorageType.String:
                    return p.Set(kva.ToString("0.#", CultureInfo.InvariantCulture) + " kVA");
                default:
                    return false;
            }
        }

        // ------------------------------------------------------------------ model changes

        /// <summary>Writes the recommended kVA to each transformer's rating parameter in one transaction.</summary>
        public static (int written, List<string> skipped) WriteSizes(Document doc, IEnumerable<TransformerResult> results, SizingSettings settings)
        {
            int written = 0;
            var skipped = new List<string>();

            using var t = new Transaction(doc, "Write transformer sizes");
            t.Start();

            foreach (TransformerResult r in results)
            {
                if (r.RecommendedKva is not double kva) { skipped.Add($"{r.Name}: no recommended size"); continue; }
                if (doc.GetElement(r.Id) is not FamilyInstance fi) { skipped.Add($"{r.Name}: element no longer exists"); continue; }

                Parameter? p = FindRatingParameter(fi, settings.RatingParameterName, out bool isType);
                if (p == null) { skipped.Add($"{r.Name}: parameter '{settings.RatingParameterName}' not found"); continue; }
                if (isType) { skipped.Add($"{r.Name}: '{settings.RatingParameterName}' is a type parameter"); continue; }

                if (WriteKva(p, kva)) written++;
                else skipped.Add($"{r.Name}: parameter is read-only or couldn't be set");
            }

            if (written > 0) t.Commit(); else t.RollBack();
            return (written, skipped);
        }

        /// <summary>Colours overloaded / unsizable transformers red in the active view and selects them.</summary>
        public static int HighlightOverloads(UIDocument uidoc, IEnumerable<TransformerResult> results)
        {
            Document doc = uidoc.Document;
            View view = doc.ActiveView;

            List<ElementId> ids = results
                .Where(r => r.IsOverloaded || (r.DemandKva > 0 && r.RecommendedKva == null))
                .Select(r => r.Id)
                .ToList();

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

                using var t = new Transaction(doc, "Highlight overloaded transformers");
                t.Start();
                foreach (ElementId id in ids)
                {
                    try { view.SetElementOverrides(id, ogs); }
                    catch (Autodesk.Revit.Exceptions.ApplicationException) { /* view template may lock overrides */ }
                }
                t.Commit();
            }

            uidoc.Selection.SetElementIds(ids);
            return ids.Count;
        }

        /// <summary>Removes the highlight overrides from every transformer in the active view.</summary>
        public static void ClearHighlights(UIDocument uidoc, IEnumerable<TransformerResult> results)
        {
            Document doc = uidoc.Document;
            View view = doc.ActiveView;
            if (!view.AreGraphicsOverridesAllowed()) return;

            using var t = new Transaction(doc, "Clear transformer highlights");
            t.Start();
            foreach (TransformerResult r in results)
            {
                try { view.SetElementOverrides(r.Id, new OverrideGraphicSettings()); }
                catch (Autodesk.Revit.Exceptions.ApplicationException) { }
            }
            t.Commit();
            uidoc.Selection.SetElementIds(new List<ElementId>());
        }
    }
}
