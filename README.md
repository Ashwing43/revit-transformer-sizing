# Transformer Sizing for Revit 2025+

A Revit add-in that sizes every transformer in the model from the demand load of the panels it feeds. It uses NEC/ANSI standard kVA ratings and can:

- write the recommended kVA back to the transformer family
- show a report of demand, required and recommended size, and current loading
- export that report to CSV (opens in Excel)
- highlight overloaded transformers in the active view

## Install without building

Ready-built copies are in the [`installable`](installable) folder, which GitHub Actions rebuilds on every push to `main`:

1. Close Revit.
2. Open `installable\Revit2025` (or `Revit2026`) and double-click **install.bat**.
3. Start Revit and click **Always Load** when asked.

## Build and install

You need Visual Studio 2022 (or the .NET 8 SDK) and Revit 2025 or 2026 installed.

```
dotnet build -c Debug                      # Revit 2025
dotnet build -c Debug -p:RevitVersion=2026 # Revit 2026
```

A **Debug** build copies the add-in into `%AppData%\Autodesk\Revit\Addins\<version>\` automatically. Start Revit and look for **Electrical Tools › Transformers › Size Transformers**.

For a **Release** build, copy these into the same Addins folder yourself:

```
TransformerSizing.addin
TransformerSizing\TransformerSizing.dll
```

If Revit isn't in the default location, pass `-p:RevitInstallDir="D:\Autodesk\Revit 2025\\"`.

## How sizing works

1. **Find transformers**: Electrical Equipment with a *Secondary Distribution System* set. As a fallback, it also picks up equipment whose family or type name contains the keyword (default `Transformer`).
2. **Get the demand load**, in this order of preference:
   - the transformer's own *Total Estimated Demand* (Revit has already applied your demand factors)
   - the sum of *Total Estimated Demand* on each panel fed from the transformer
   - the connected (apparent) load of feeder circuits to non-panel loads
3. **Required kVA** = demand × (1 + spare %). The default spare is 25%.
4. **Recommended kVA** = the smallest standard rating ≥ required kVA. The size table depends on the phase of the secondary distribution system.
   - 3Ø: 15, 30, 45, 75, 112.5, 150, 225, 300, 500, 750, 1000, 1500, 2000, 2500
   - 1Ø: 5, 7.5, 10, 15, 25, 37.5, 50, 75, 100, 167, 250, 333, 500
5. **Overloaded** = demand above the overload threshold (default 100%) of the rating currently in the kVA parameter.

All settings can be changed in the dialog and are saved to `%AppData%\TransformerSizing\settings.json`.

## The kVA parameter

Set **kVA parameter** to the name of the parameter your transformer family uses (default `kVA`). The add-in works with:

- Apparent Power or Power parameters (unit conversion is handled)
- Number parameters (value written in kVA)
- Text parameters (written as `75 kVA`)
- Integer parameters (rounded, so 112.5 becomes 113; avoid these)

It writes to **instance** parameters only. If the rating is a **type** parameter, the row is flagged and skipped, because changing it would resize every transformer of that type. Swap the type instead.

## Row colours

- **Red**: overloaded at the current rating
- **Amber**: needs a look (no load found, above the largest standard size, or the parameter is missing or a type parameter)

Double-click a row to select and zoom to that transformer.

## Limits

This is a load-based first pass, not a substitute for engineering judgement. It does **not** account for:

- K-factor or harmonic derating
- ambient temperature or altitude derating
- motor starting inrush
- impedance or voltage drop
- NEC 450.3 overcurrent protection sizing, which is a separate check from kVA

## Test checklist

- [ ] Ribbon button appears and the dialog opens with a project open
- [ ] Transformers with downstream panels show demand that matches the panel schedules
- [ ] A transformer with no panels shows "No downstream load found"
- [ ] Write sizes updates the parameter, and Ctrl+Z undoes it
- [ ] Highlight colours overloaded units red in a floor plan, and Clear removes it
- [ ] The CSV opens in Excel with the Ø symbol intact
