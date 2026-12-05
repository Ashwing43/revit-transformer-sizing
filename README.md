# Revit Electrical Tools

Revit 2025+ add-ins for electrical design (C#, .NET 8). Both add a button to a shared **Electrical Tools** ribbon tab.

| Add-in | What it does |
|---|---|
| [TransformerSizing](TransformerSizing/README.md) | Sizes transformers from downstream panel demand using NEC/ANSI kVA ratings, writes kVA to the family, flags overloads, exports CSV |
| [VoltageDrop](VoltageDrop/README.md) | Branch and feeder voltage drop, cumulative to the source, by NEC Table 9 or K-factor; suggests conductor upsizing, writes VD % to circuits, highlights failures, exports CSV |

## Build

Open `RevitElectricalTools.sln` in Visual Studio 2022, or from the command line:

```
dotnet build RevitElectricalTools.sln -c Debug
```

Debug builds install both add-ins into `%AppData%\Autodesk\Revit\Addins\2025\`. Add `-p:RevitVersion=2026` for Revit 2026.
