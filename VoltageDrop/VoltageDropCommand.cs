using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace VoltageDrop
{
    [Transaction(TransactionMode.Manual)]
    public class VoltageDropCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument? uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null || uidoc.Document.IsFamilyDocument)
            {
                message = "Open a project (not a family) before running Voltage Drop.";
                return Result.Failed;
            }

            // Modal window: button handlers still run in the Revit API context,
            // so they can open transactions directly.
            var window = new VdWindow(uidoc);
            new WindowInteropHelper(window).Owner = commandData.Application.MainWindowHandle;
            window.ShowDialog();

            return Result.Succeeded;
        }
    }
}
