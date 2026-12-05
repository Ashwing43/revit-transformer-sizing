# Voltage Drop for Revit 2025+

A Revit add-in that checks voltage drop on every power circuit in the model, for branch circuits and feeders. It reports each circuit's own drop and the **cumulative** drop from the source, and suggests a larger conductor where a limit is exceeded.

It appears in **Electrical Tools › Circuits › Voltage Drop**, on the same tab as Transformer Sizing.

## Build and install

```
cd VoltageDrop
dotnet build -c Debug                      # Revit 2025
dotnet build -c Debug -p:RevitVersion=2026 # Revit 2026
```

A Debug build copies `VoltageDrop.addin` and `VoltageDrop\VoltageDrop.dll` into `%AppData%\Autodesk\Revit\Addins\<version>\`.

## What it reads from each circuit

| Value | Source in Revit |
|---|---|
| Voltage, poles | Circuit *Voltage* and *Number of Poles* |
| Length | Circuit *Length*, which depends on the circuit path mode you've set |
| Load current | Circuit *Apparent Current* |
| Breaker | Circuit *Rating* |
| Power factor | Circuit *Power Factor*, or the dialog default (0.9) if blank |
| Conductor size and parallel sets | The circuit's wire size string, e.g. `3-#10, 1-#10` or `2 Sets of 4-#3/0, 1-#4` |
| Copper or aluminum, steel or non-magnetic conduit | The circuit's *Wire Type* |

A circuit is treated as a **feeder** when one of its loads is Electrical Equipment (a panel, switchboard or transformer).

## Calculation

**Current.** Drop is calculated at all three bases and shown side by side:

- load current
- breaker rating
- load × 125%

The *Pass/fail on* dropdown chooses which one decides pass/fail and drives the wire suggestion.

**Method.** Chosen per run:

- **NEC Chapter 9 Table 9**: Z = R·PF + X·sin(acos PF), using the AC resistance and reactance for the circuit's material and conduit type.
  - Single-phase (1 or 2 poles): VD = 2·I·L·Z / 1000 / sets
  - Three-phase: VD = √3·I·L·Z / 1000 / sets
- **K-factor**: VD = 2·K·I·L / (CM·sets) for single-phase, or √3 instead of 2 for three-phase. K is 12.9 for copper and 21.2 for aluminum, both editable.

VD % = VD / circuit voltage × 100.

**Cumulative drop.** For each circuit, the add-in walks up through the feeders that supply its panel and adds their drops. The chain **stops at a transformer**, because percentages restart on the secondary side.

**Limits** (both editable):

- 3% for a single circuit
- 5% total, feeder + branch

These are the NEC informational notes to 210.19(A) and 215.2(A).

**Wire suggestion.** The smallest conductor that brings the circuit within both limits, keeping the same material, conduit and number of sets. If even 1000 kcmil isn't enough, it says to add parallel sets or shorten the run. If the upstream feeders are the main cause, the notes say so.

## Writing results to the model

Create two **project parameters** on the **Electrical Circuits** category:

- `VD Percent`
- `VD Total Percent`

Number type is best; Text also works and is written as `2.85%`. The names can be changed in the dialog. Revit's built-in *Voltage Drop* parameter is read-only, which is why separate parameters are needed. The add-in only writes results. It never changes wire sizes.

## Row colours

- **Red**: over the circuit limit or the total limit
- **Amber**: couldn't be calculated, or an upstream feeder couldn't be calculated

Calculation can fail because of a missing wire size, zero length, an aluminum #14 conductor, and so on. The Notes column says why.

Double-click a row to select and zoom to the circuit's loads. **Highlight failures** colours the loads of failing circuits red in the active view.

## Limits

- Table 9 values assume three single conductors in conduit at 75°C. Check them against the NEC edition your project uses (`ConductorTable.cs`).
- The wire suggestion looks at one circuit at a time. Upsizing a feeder lowers the totals of everything downstream, so after changing a feeder, recalculate.
- The result depends on Revit's circuit length. Set the circuit path mode, or use the *Length* parameter, so lengths are realistic.
- Multiwire branch circuits with a shared neutral are treated as standard single-phase or three-phase circuits.

## Test checklist

- [ ] A 120 V, 20 A, 100 ft, #12 Cu circuit at PF 0.9 in PVC shows about 6.1% (Table 9) or 6.6% (K-factor)
- [ ] Feeder drop is added to the branch circuits of the panel it feeds
- [ ] The total resets below a transformer
- [ ] Switching *Pass/fail on* changes which rows fail
- [ ] Write fills both circuit parameters, and Ctrl+Z undoes it
- [ ] The CSV opens in Excel
