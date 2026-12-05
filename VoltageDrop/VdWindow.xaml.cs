using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Autodesk.Revit.UI;

namespace VoltageDrop
{
    public partial class VdWindow : Window
    {
        private readonly UIDocument _uidoc;
        private readonly VdSettings _settings;
        private List<CircuitResult> _results = new();
        private bool _loading = true;

        public VdWindow(UIDocument uidoc)
        {
            InitializeComponent();
            _uidoc = uidoc;
            _settings = VdSettings.Load();
            LoadSettingsIntoUi();
            _loading = false;
            Loaded += (_, _) => RunCalculation();
        }

        // ------------------------------------------------------------------ settings <-> UI

        private void LoadSettingsIntoUi()
        {
            var inv = CultureInfo.InvariantCulture;
            MethodBox.SelectedIndex = (int)_settings.Method;
            BasisBox.SelectedIndex = (int)_settings.Basis;
            CircuitLimitBox.Text = _settings.CircuitLimitPercent.ToString(inv);
            TotalLimitBox.Text = _settings.TotalLimitPercent.ToString(inv);
            PfBox.Text = _settings.DefaultPowerFactor.ToString(inv);
            KCuBox.Text = _settings.KCopper.ToString(inv);
            KAlBox.Text = _settings.KAluminum.ToString(inv);
            VdParamBox.Text = _settings.VdParameterName;
            TotalParamBox.Text = _settings.TotalVdParameterName;
            FailuresOnlyBox.IsChecked = _settings.FailuresOnly;
        }

        private bool ReadSettingsFromUi()
        {
            if (!TryNumber(CircuitLimitBox.Text, out double circuitLimit) || circuitLimit <= 0)
                return Fail("Circuit limit must be a positive number.");
            if (!TryNumber(TotalLimitBox.Text, out double totalLimit) || totalLimit <= 0)
                return Fail("Total limit must be a positive number.");
            if (!TryNumber(PfBox.Text, out double pf) || pf <= 0 || pf > 1)
                return Fail("Default power factor must be between 0 and 1.");
            if (!TryNumber(KCuBox.Text, out double kCu) || kCu <= 0)
                return Fail("K for copper must be a positive number.");
            if (!TryNumber(KAlBox.Text, out double kAl) || kAl <= 0)
                return Fail("K for aluminum must be a positive number.");

            _settings.Method = (VdMethod)Math.Max(0, MethodBox.SelectedIndex);
            _settings.Basis = (CurrentBasis)Math.Max(0, BasisBox.SelectedIndex);
            _settings.CircuitLimitPercent = circuitLimit;
            _settings.TotalLimitPercent = totalLimit;
            _settings.DefaultPowerFactor = pf;
            _settings.KCopper = kCu;
            _settings.KAluminum = kAl;
            _settings.VdParameterName = VdParamBox.Text.Trim();
            _settings.TotalVdParameterName = TotalParamBox.Text.Trim();
            _settings.FailuresOnly = FailuresOnlyBox.IsChecked == true;
            _settings.Save();
            return true;
        }

        private static bool TryNumber(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        private bool Fail(string message)
        {
            MessageBox.Show(this, message, "Voltage Drop", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        // ------------------------------------------------------------------ calculation and display

        private void RunCalculation()
        {
            if (!ReadSettingsFromUi()) return;

            try
            {
                _results = VoltageDropCalculator.Calculate(_uidoc.Document, _settings);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Calculation failed:\n\n" + ex, "Voltage Drop", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            ShowResults();
        }

        private void ShowResults()
        {
            ResultsGrid.ItemsSource = _settings.FailuresOnly ? _results.Where(r => r.Fails).ToList() : _results;

            int computed = _results.Count(r => r.Computed);
            int failing = _results.Count(r => r.Fails);
            int skipped = _results.Count - computed;
            int feeders = _results.Count(r => r.IsFeeder);
            StatusText.Text = _results.Count == 0
                ? "No power circuits found in this model."
                : $"{_results.Count} circuit(s) ({feeders} feeders) · {computed} calculated · {failing} over the limit · " +
                  $"{skipped} couldn't be calculated (see Notes). Limits: {_settings.CircuitLimitPercent:0.#}% per circuit, " +
                  $"{_settings.TotalLimitPercent:0.#}% total.";
        }

        private void FailuresOnly_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.FailuresOnly = FailuresOnlyBox.IsChecked == true;
            _settings.Save();
            ShowResults();
        }

        // ------------------------------------------------------------------ actions

        private void Recalculate_Click(object sender, RoutedEventArgs e) => RunCalculation();

        private void Write_Click(object sender, RoutedEventArgs e)
        {
            int count = _results.Count(r => r.Computed);
            if (count == 0) { Fail("There are no calculated circuits to write."); return; }

            if (MessageBox.Show(this,
                    $"Write VD % to '{_settings.VdParameterName}' and '{_settings.TotalVdParameterName}' on {count} circuit(s)?\n\n" +
                    "You can undo this in Revit with Ctrl+Z after closing this window.",
                    "Voltage Drop", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                var (written, problems) = VoltageDropCalculator.WriteResults(_uidoc.Document, _results, _settings);
                string msg = $"Updated {written} circuit(s).";
                if (problems.Count > 0)
                    msg += "\n\n" + string.Join("\n", problems.Take(20)) +
                           (problems.Count > 20 ? $"\n…and {problems.Count - 20} more" : "");
                MessageBox.Show(this, msg, "Voltage Drop", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Fail("Writing results failed: " + ex.Message);
            }
        }

        private void Highlight_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                int count = VoltageDropCalculator.HighlightFailures(_uidoc, _results);
                StatusText.Text = count == 0
                    ? "No failing circuits to highlight."
                    : $"Highlighted and selected {count} load(s) on failing circuits in the active view.";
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
                VoltageDropCalculator.ClearHighlights(_uidoc, _results);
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
                Title = "Export voltage drop report",
                Filter = "CSV (opens in Excel)|*.csv",
                FileName = $"{System.IO.Path.GetFileNameWithoutExtension(_uidoc.Document.Title)} - Voltage Drop.csv"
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
            if (ResultsGrid.SelectedItem is not CircuitResult r || r.LoadIds.Count == 0) return;
            try
            {
                _uidoc.Selection.SetElementIds(r.LoadIds);
                _uidoc.ShowElements(r.LoadIds);
            }
            catch (Exception ex)
            {
                StatusText.Text = "Couldn't show elements: " + ex.Message;
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
