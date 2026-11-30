# Designer Landscape Maps (retired 2026-11-25)

What it was: the second tool under the Level Designer's Landscape button arrow — **Landscape ▾ >
Landscape Maps**. It painted the Height, Noise and Texture grids of a `LandscapeMapsPreset` on the
designer's 2D canvas, with its own working copy, Active Preset row, Load / Save / Save as New, save
reminder, and the designer's Lock Generate holding the painted ground on the Changes list.

Why it went: the user asked for the landscape maps to be their own tuner window, painted straight
onto the landscape tiles in the Scene view with the open map laid over them.

What replaced it: `Assets/Editor/LandscapeMapsTuner.cs` + `LandscapeMapsTuner.Brush.cs`
(Tools/Tuners/Landscape Maps Tuner) and `Assets/Shaders/LandscapeMapsOverlay.shader`. The brush
maths (Draw / Blend / Lower / Higher, the Draw blend modes, eye dropper, Whole Map) moved across
unchanged, and keeps the same `LSD_LandscapeMaps_*` EditorPrefs keys, so brush settings carry over.
The tuner has its own Lock (TunerGenerateLock) instead of the designer's Changes list entry.

What the designer kept (`Assets/Editor/LevelDesigner.LandscapeMaps.cs`, rewritten small):
- the Landscape button's arrow — its Landscape Maps item now opens the tuner;
- the level's **Landscape Maps Preset** row, moved into ScenePresets;
- standing spikes / trees / blobs / spheres / structures back on the painted ground when the tuner
  says the ground moved;
- growing the scene's painted grids as the tiles grow (`KeepLandscapeMapAreaInStep`, scene copy only);
- `ActiveHillPoints`, `LandscapeTileArea`.

Files here:
- `Assets/Editor/LevelDesigner.LandscapeMaps.cs` — the partial as it was, verbatim.
- `LevelDesigner.callsites.cs.txt` — every call into it from LevelDesigner.cs, GenerateLock, NewLevel
  and LandscapeMap, with context, as of that day.
