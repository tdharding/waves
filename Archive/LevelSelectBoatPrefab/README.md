# LevelSelectBoat prefab (retired 2026-11-21)

The level select boat used to be dropped into each world from `Assets/Prefab/LevelSelectPrefabs/LevelSelectBoat.prefab`
via the External Environment Designer's Core Prefabs › Boat slot.

## Why it went
- Layers of scale and turn between the body and the hull: `Boat` (×1.5, X +90°) › `TheBoat1v3` (×1.2) ›
  `BoatDesign` (X −90°) — ×1.8 hidden in transforms, a +90/−90 pair, and the hull lean found by the "Boat" tag.
- Tuning lived on the prefab (Wake Bands' Wave Band Disruption) instead of in a preset.
- User rule: presets over prefabs.

## What replaced it
- `Assets/Editor/ExternalEnvironmentDesigner.PlayerBoat.cs` builds `PlayerBoat › LevelSelectBoat › Lean › BoatDesign`
  by script (Scene Deploy › Player Boat GO › Deploy), and rebuilds an old prefab boat in place.
- The ×1.8 went into `BoatDesignProcedural1`: Overall Scale 1.5 → 2.7, Height Offset −0.037 → −0.0666
  (`BoatDesignProcedural1.before.asset` here is the old copy).
- Wave Band Disruption (3.87 / 0.55 / 1 / 3.29) moved into the river water preset's Boat Trail (`BoatTrailSettings`).
- `LevelSelectDataController` finds the `Lean` child by name (`LevelSelectBoatControl.LeanName`).
- The designer's Boat prefab slot and `LevelSelectDesignerData.boatPrefab` were removed.

## Files here
- `LevelSelectBoat.prefab` (+ .meta) — verbatim copy.
- `DeployPlayerBoat.old.cs.txt` — the old deploy method.
- `BoatDesignProcedural1.before.asset` — the preset before the ×1.8.

The prefab is still in Assets until every world has been rebuilt with Deploy; delete it there afterwards.
