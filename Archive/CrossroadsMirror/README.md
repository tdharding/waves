# Crossroads — Mirror Branch (retired 2026-11-10)

How a crossroads (one river through + two rivers starting on the same junction node) used to be
built, before the square Crossroads Hub replaced it.

## What it was
- The junction's second branch was recorded in `DesignerJunction.mirrorBranchPathId` (the
  "↙ Mirror" field in the junction panel).
- Generate cut both branches into the river running through as two mouths on the same rings,
  and FORCED the mirror to leave exactly opposite the branch (`-branchDir`), ignoring its drawn
  heading up to its lead-in.
- Both branches had to have identical `TopColumns` (same Run Shape), or the mirror's opening was
  left out.

## Why it went
The built runs didn't flow like the drawing: each branch opening was aimed along the chord to its
next node, the mirror was turned to oppose the branch, and the first ring sat on that chord while
the rest followed the drawn curve — a visible jog a ring or two in. The river running through
was also privileged: the two others were half-openings cut into its sides.

## What replaced it
`Assets/Editor/ExternalEnvironmentDesigner.CrossroadsHubs.cs` — a square hub piece of its own
(own Designation, "Crossroads Hubs"). The river running through is cut either side of it, and
all four rivers meet it square-on to one of its faces; the lead-ins stand on the hub's axes.

## Kept
- `mirrorBranchPathId` stays in `LevelSelectDesignerData` (serialized; never renamed) but nothing
  reads or writes it any more.
- The per-branch keys (`BranchKey` / `BranchKeyOf`) and the branch trim at a collar are still
  used — the hub's two side openings are made exactly that way.

## Files
- `ExternalEnvironmentDesigner.MirrorBranches.cs` — the whole partial, verbatim.
- `GenerateJunctionSplit.cs.txt` — the junction pass with its branch + mirror loop.
- `DrawJunctionPathField.cs.txt` — the junction panel field, with the Mirror variant.
- `ExternalEnvironmentDesigner.JunctionLeadIns.cs.txt` — lead-ins, with the mirror's lead-in
  placed opposite the branch's.
