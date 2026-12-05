using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Autodesk.Revit.UI;
using DB = Autodesk.Revit.DB;

namespace TransformerSizing
{
    public partial class SizingWindow : Window
    {
        private readonly UIDocument _uidoc;
        private readonly SizingSettings _settings;
        private List<TransformerResult> _results = new();

        public SizingWindow(UIDocument uidoc)
        {
            InitializeComponent();
            _uidoc = uidoc;
            _settings = SizingSettings.Load();
            LoadSettingsIntoUi();
            Loaded += (_, _) => RunCalculation();
        }

        // ------------------------------------------------------------------ settings <-> UI

        private void LoadSettingsIntoUi()
        {
            var inv = CultureInfo.InvariantCulture;
            ParamNameBox.Text = _settings.RatingParameterName;
            SpareBox.Text = _settings.SparePercent.ToString(inv);
            ThresholdBox.Text = _settings.OverloadThresholdPercent.ToString(inv);
            KeywordBox.Text = _settings.NameKeyword;
            ThreePhaseBox.Text = string.Join(", ", _settings.ThreePhaseSizes.Select(x => x.ToString(inv)));
            SinglePhaseBox.Text = string.Join(", ", _settings.SinglePhaseSizes.Select(x => x.ToString(inv)));
        }

        private bool ReadSettingsFromUi()
        {
            var inv = CultureInfo.InvariantCulture;

            if (!double.TryParse(SpareBox.Text, NumberStyles.Float, inv, out double spare) || spare < 0)
                return Fail("Spare capacity must be a number of 0 or more.");
            if (!double.TryParse(ThresholdBox.Text, NumberStyles.Float, inv, out double threshold) || threshold <= 0)
                return Fail("Overload threshold must be a positive number.");
            if (!TryParseSizes(ThreePhaseBox.Text, out List<double> three))
                return Fail("3Ø sizes must be a comma-separated list of positive numbers.");
            if (!TryParseSizes(SinglePhaseBox.Text, out List<double> single))
                return Fail("1Ø sizes must be a comma-separated list of positive numbers.");

            _settings.RatingParameterName = ParamNameBox.Text.Trim();
            _settings.SparePercent = spare;
            _settings.OverloadThresholdPercent = threshold;
            _settings.NameKeyword = KeywordBox.Text.Trim();
            _settings.ThreePhaseSizes = three;
            _settings.SinglePhaseSizes = single;
            _settings.Save();
            return true;
        }

        private static bool TryParseSizes(string text, out List<double> sizes)
        {
            sizes = new List<double>();
            foreach (string part in text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || v <= 0)
                    return false;
                sizes.Add(v);
            }
            sizes = sizes.Distinct().OrderBy(x => x).ToList();
            return sizes.Count > 0;
        }

        private bool Fail(string message)
        {
            MessageBox.Show(this, message, "Transformer Sizing", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        // ------------------------------------------------------------------ actions

        private void RunCalculation()
        {
            if (!ReadSettingsFromUi()) return;

            try
            {
                _results = TransformerSizer.Calculate(_uidoc.Document, _settings);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Calculation failed:\n\n" + ex, "Transformer Sizing", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            ResultsGrid.ItemsSource = _results;

            int overloaded = _results.Count(r => r.IsOverloaded);
            int tooBig = _results.Count(r => r.DemandKva > 0 && r.RecommendedKva == null);
            int noLoad = _results.Count(r => r.DemandKva <= 0);
            StatusText.Text = _results.Count == 0
                ? "No transformers found. Check that they are Electrical Equipment with a Secondary Distribution System, or set the name keyword."
                : $"{_results.Count} transformer(s) found · {overloaded} overloaded · {tooBig} above the largest standard size · {noLoad} with no load. " +
                  $"Sizing = demand × {1 + _settings.SparePercent / 100:0.00}, rounded up to the next standard rating.";
        }

        private void Recalculate_Click(object sender, RoutedEventArgs e) => RunCalculation();

        private void WriteSizes_Click(object sender, RoutedEventArgs e)
        {
            List<TransformerResult> toWrite = _results.Where(r => r.RecommendedKva.HasValue).ToList();
            if (toWrite.Count == 0) { Fail("There are no recommended sizes to write."); return; }

            if (MessageBox.Show(this,
                    $"Write the recommended kVA to '{_settings.RatingParameterName}' on {toWrite.Count} transformer(s)?\n\n" +
                    "You can undo this in Revit with Ctrl+Z after closing this window.",
                    "Transformer Sizing", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                var (written, skipped) = TransformerSizer.WriteSizes(_uidoc.Document, toWrite, _settings);
                string msg = $"Updated {written} transformer(s).";
                if (skipped.Count > 0)
                    msg += $"\n\nSkipped {skipped.Count}:\n" + string.Join("\n", skipped.Take(20)) +
                           (skipped.Count > 20 ? $"\n…and {skipped.Count - 20} more" : "");
                MessageBox.Show(this, msg, "Transformer Sizing", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Writing sizes failed:\n\n" + ex.Message, "Transformer Sizing", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            RunCalculation(); // refresh existing ratings and loading %
        }

        private void Highlight_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                int count = TransformerSizer.HighlightOverloads(_uidoc, _results);
                StatusText.Text = count == 0
                    ? "No overloaded transformers to highlight."
                    : $"Highlighted and selected {count} transformer(s) in the active view.";
            }
            catch (Exception ex)
            {
                Fail("Highlighting failed: " + ex.Message);
            }
        }

        private void ClearHighlights_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                TransformerSizer.ClearHighlights(_uidoc, _results);
                StatusText.Text = "Cleared highlights in the active view.";
            }
            catch (Exception ex)
            {
                Fail("Clearing highlights failed: " + ex.Message);
            }
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (_results.Count == 0) { Fail("Nothing to export yet."); return; }

            var dialog = new SaveFileDialog
            {
                Title = "Export transformer sizing",
                Filter = "CSV (opens in Excel)|*.csv",
                FileName = $"{System.IO.Path.GetFileNameWithoutExtension(_uidoc.Document.Title)} - Transformer Sizing.csv"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                CsvExporter.Export(dialog.FileName, _results, _settings);
                StatusText.Text = "Exported to " + dialog.FileName;
            }
            catch (Exception ex)
            {
                Fail("Export failed: " + ex.Message);
            }
        }

        private void ResultsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ResultsGrid.SelectedItem is not TransformerResult r) return;
            try
            {
                var ids = new List<DB.ElementId> { r.Id };
                _uidoc.Selection.SetElementIds(ids);
                _uidoc.ShowElements(ids);
            }
            catch (Exception ex)
            {
                StatusText.Text = "Couldn't show element: " + ex.Message;
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
