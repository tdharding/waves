# White Fade (archived 2026-11-22)

The level select's single fade out from the boat: one Radius / Opacity / Fade Sharpness /
Saturation, one grain (size, amount, scroll speed) on the Screen Picture, the rising gradient and
Fade Sky.

**Replaced by the Distant Fade Planes** (user's ask): two planes, near and far, each with its own
distance, saturation, grain and wavy distortion. Files were renamed in place, with their .meta
files moved alongside, so every GUID reference still holds:

- `WhiteFade.hlsl` / `.shadersubgraph` → `DistantFadePlane.hlsl` / `.shadersubgraph`
- `WhiteFadeSettings.cs` → `DistantFadeSettings.cs` (also holds `DistantFadePlane`)
- `WhiteFadeScreenPicture.cs` → `DistantFadeScreenPicture.cs` (ramp only now; grain moved per plane)
- `LevelSelectWhiteFadePreset.cs` → `LevelSelectDistantFadePreset.cs`
- `WhiteFadeTunerSection.cs` → `DistantFadeTunerSection.cs`
- `WhiteFadePreset1.asset` → `DistantFadePreset1.asset` (old numbers became Plane 2; Plane 1 starts at Opacity 0)

Kept: the shared Screen Picture ramp, Rising From The Bottom, Fade Sky, the boat centre, camera fog
overrides (now on Plane 2's Radius) and the Gizmo Manager's Scene-view switch.

The `.txt` files are slices of shared files as they were: the Scene-view switch from
`GizmoManagerWindow.cs` and the fade block of `SkyboxGradientClouds.shader`.

**Later the same day:** the shared Screen Picture ramp was retired too (user's ask) — each plane
now fades to its own Gradient Map (the object's brightness looked up on a gradient). The slimmed
`DistantFadeScreenPicture.cs` it had become is kept here beside the original.

**Then (same day): the lighting took total ownership** (user's ask — "rather than multiple
places"). The fade now lives on the scene's `LevelSelectLight` (`distantFade`), is kept in the
`LevelSelectLightingPreset` with the light's other numbers (Load / Save), and is pushed by
`LevelSelectLight.Push`. Retired and kept here: `LevelSelectDistantFadePreset.cs`,
`DistantFadePreset1.asset` (its numbers were copied onto the World2 light and
`NewLevelSelectLightingPreset`), and the designer's Distant Fade Preset picker + data field
(`ExternalEnvironmentDesigner.DistantFadePresetPicker.cs.txt`).
