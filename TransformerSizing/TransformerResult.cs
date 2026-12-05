using Autodesk.Revit.DB;

namespace TransformerSizing
{
    /// <summary>One row of the sizing report.</summary>
    public class TransformerResult
    {
        public ElementId Id { get; set; } = ElementId.InvalidElementId;
        public string Name { get; set; } = "";
        public string FamilyAndType { get; set; } = "";
        public string Phase { get; set; } = "";

        /// <summary>Demand load in kVA (Revit's estimated demand where available).</summary>
        public double DemandKva { get; set; }
        public string LoadSource { get; set; } = "";

        /// <summary>Demand plus spare capacity.</summary>
        public double RequiredKva { get; set; }

        /// <summary>Smallest standard size that covers RequiredKva; null if it exceeds the largest size in the list.</summary>
        public double? RecommendedKva { get; set; }

        /// <summary>Rating currently on the family, if the parameter exists and has a value.</summary>
        public double? ExistingKva { get; set; }
        public double? ExistingLoadingPercent { get; set; }

        public bool IsOverloaded { get; set; }
        public bool RatingParameterFound { get; set; }
        public bool RatingIsTypeParameter { get; set; }

        public string Notes { get; set; } = "";

        /// <summary>Row needs a look but is not overloaded (no load, no size, parameter missing).</summary>
        public bool NeedsAttention =>
            !IsOverloaded && (DemandKva <= 0 || RecommendedKva == null || !RatingParameterFound || RatingIsTypeParameter);
    }
}
