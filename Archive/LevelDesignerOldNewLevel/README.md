# Level Designer — old New

Retired 2026-11-25. What the Level Designer's toolbar **New** used to do:

- Copied a whole existing level scene (LevelSelectWorld1a, else the first LevelSelectWorld* in
  Build Settings — which by then meant all of LevelSelectWorld2, rivers, cameras and all).
- Made an empty data asset with a main river stub, auto-filled a few prefabs, and tried to
  pre-fill Setup from a `LevelSelectWorld1Data_SetupBackup.json` that no longer existed.

Replaced by `Assets/Editor/LevelDesigner.NewLevel.cs`: a blank scene holding World2's working
parts, World2's data settings with the drawn content cleared, and level-named copies of World2's
main presets. `OldNewLevel.cs.txt` holds the three methods verbatim (`CreateNewDataAsset`,
`CreateLinkedScene`, `TryApplySetupTemplate`). `ApplySetupFromFile` and `SeedMainRiverStartNode`
were kept — the new New and Setup's restore still use them.
