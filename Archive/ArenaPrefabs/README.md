# Arena head + entrance prefabs (archived 2026-11-21)

What it was: `GenerateArenas` instantiated `LEVELSELECTARENAHEADPREFAB` (arena controller, designer
tag, radius gizmo) per arena and `LEVELSELECTARENAENTRANCE` per door (ENTERCOLLIDER:
`LevelSelectEnter` sceneToLoad "Waves1" + trigger sphere r 2.87; the soul fish display bits; an
inactive ArenaHeadV2 model; a `PrefabBaselineAlignment` used to seat it in the archway).

Why it went: twice (2026-11-12, 2026-11-21) the World2 scene lost both arena heads while the walls
and archways stayed, so no door prompts. The user wanted the old prefab system gone and everything
built with the arena.

## Now
Generate builds it in code (`ExternalEnvironmentDesigner.GenerateArenas` → `ArenaObjectFor`,
`BuildArenaDoor`):
- arena object under ARENAS: `LevelSelectDesignerArenaTag`, `LevelSelectArenaController`,
  `LevelSelectArenaRadiusGizmo`
- door `Entrance_N`: trigger `SphereCollider` + `LevelSelectInteractPoint` + `LevelSelectEnter`, on the
  water on the archway centreline at the door depth (no archway: primary at the arena object,
  secondary on its entrance node)
- per-door **Enter Prompt** / **Enter Reach** (Entrances box; data `enterPrompt`/`enterReach` on
  the arena for the primary and on each secondary entrance), world **Door Scene** (`arenaDoorScene`,
  "Waves1") in place of the prefab fields
- an arena object still made from the old prefab is replaced on Generate

## What is here
- The two prefabs with their .meta files.
- `GenerateArenas_prefabs.cs.txt` — the old method + `GetArenaRadius` prefab fallback.
- `TryEntranceInArchway_prefabAligner.cs.txt` — the old aligner-based seating.

## Kept
`arenaPrefab`, `arenaEntrancePrefab`, `DesignerArena.arenaPrefabOverride` stay serialized (unused).
`LevelSpawner.arenaEntrancePrefab` is the in-level one and unrelated.
