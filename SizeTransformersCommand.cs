using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace TransformerSizing
{
    [Transaction(TransactionMode.Manual)]
    public class SizeTransformersCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument? uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null || uidoc.Document.IsFamilyDocument)
            {
                message = "Open a project (not a family) before running Transformer Sizing.";
                return Result.Failed;
            }

            // Modal window: its button handlers still run inside the Revit API context,
            // so they can open transactions directly without an ExternalEvent.
            var window = new SizingWindow(uidoc);
            new WindowInteropHelper(window).Owner = commandData.Application.MainWindowHandle;
            window.ShowDialog();

            return Result.Succeeded;
        }
    }
}
