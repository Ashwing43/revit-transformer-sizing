using System.Reflection;
using Autodesk.Revit.UI;

namespace VoltageDrop
{
    /// <summary>Adds "Electrical Tools > Circuits > Voltage Drop" to the ribbon (shares the tab with Transformer Sizing).</summary>
    public class App : IExternalApplication
    {
        private const string TabName = "Electrical Tools";

        public Result OnStartup(UIControlledApplication application)
        {
            try { application.CreateRibbonTab(TabName); }
            catch (Autodesk.Revit.Exceptions.ArgumentException) { /* tab already created by another add-in */ }

            RibbonPanel panel = application.CreateRibbonPanel(TabName, "Circuits");

            var buttonData = new PushButtonData(
                "VoltageDrop",
                "Voltage\nDrop",
                Assembly.GetExecutingAssembly().Location,
                typeof(VoltageDropCommand).FullName)
            {
                ToolTip = "Check voltage drop on every branch circuit and feeder, including the cumulative drop " +
                          "from the source, and suggest larger conductors where limits are exceeded.",
                LargeImage = IconFactory.Create(32),
                Image = IconFactory.Create(16)
            };

            panel.AddItem(buttonData);
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
    }
}
