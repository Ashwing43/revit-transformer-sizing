using System.Reflection;
using Autodesk.Revit.UI;

namespace TransformerSizing
{
    /// <summary>Adds the "Electrical Tools > Transformers > Size Transformers" ribbon button.</summary>
    public class App : IExternalApplication
    {
        private const string TabName = "Electrical Tools";

        public Result OnStartup(UIControlledApplication application)
        {
            try { application.CreateRibbonTab(TabName); }
            catch (Autodesk.Revit.Exceptions.ArgumentException) { /* tab already exists */ }

            RibbonPanel panel = application.CreateRibbonPanel(TabName, "Transformers");

            var buttonData = new PushButtonData(
                "SizeTransformers",
                "Size\nTransformers",
                Assembly.GetExecutingAssembly().Location,
                typeof(SizeTransformersCommand).FullName)
            {
                ToolTip = "Size every transformer in the model from the demand load of the panels it feeds, " +
                          "using NEC/ANSI standard kVA ratings.",
                LargeImage = IconFactory.Create(32),
                Image = IconFactory.Create(16)
            };

            panel.AddItem(buttonData);
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
    }
}
