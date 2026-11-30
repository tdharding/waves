# Arena Soul Fish Display (archived 2026-11-21)

What it was: when the boat sailed into an arena entrance's DisplayTrigger (radius 9.17), the
entrance's `LevelSelectArenaProximity` told the arena's `LevelSelectArenaController` to show the
shared `LevelSelectSoulFishDisplay` (the "ArenaSoulsWindow" deployed under LEVELSELECT_SCRIPTS):
a render texture of `DisplayFishSwimmer` fish showing that level's soul count, faded onto the
entrance's "Souldisplay" mesh.

Why it went: it wasn't used by the new door system (doors now built by Generate, no prefab —
see Archive/ArenaPrefabs). The user wants it back later, led by the External Environment Designer.

## What is here
- `Assets/...` — the files exactly as they were, **with their .meta files**, so moving them back to
  the same paths restores every GUID and reference:
  - scripts `LevelSelectSoulFishDisplay`, `LevelSelectArenaProximity`, `DisplayFishSwimmer`,
    editor `LevelSelectSoulFishDisplayEditor`
  - prefabs `ArenaSoulsWindowPrefab`, `LevelSelectSoulFishDisplayPrefab`, `LevelSelectArenaFace (1)`
  - `LevelSelectArenaSoulFishDisplay.mat`, `LevelSelectSoulFishDisplayRenderer.renderTexture`
- `*.cs.txt` — the slices cut from files that stayed:
  - `LevelSelectArenaController_display.cs.txt` — `soulFishDisplay` field, Show/HideSoulFishDisplay
  - `LevelSelectDataController_WireSoulFishDisplay.cs.txt` — hands the display to every arena in Awake
  - `ExternalEnvironmentDesigner_display.cs.txt` — "Arena Souls Window" prefab field, Setup deploy
    row, `DeployArenaSoulsWindow`, and the Generate wiring of each entrance's proximity

## Kept
- `LevelSelectDesignerData.arenaSoulsWindowPrefab` (serialized; still saved/loaded by the setup IO,
  nothing reads it).
- The Souldisplay mesh came from `Assets/Mesh/LevelSelect/ArenaHeadV2.blend`, still in Assets.

## Bringing it back
Move the `Assets/...` files back, re-add the slices, and have Generate build the proximity trigger
and display surface per door (from designer data) instead of taking them from the entrance prefab.
