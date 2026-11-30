# Ripple Area tuner section (retired 2026-11-15)

**What it was:** the "Ripple Areas" header in the Level Select River Tuner
(`RiverEdgeRippleSettings`): one set of Up/Down Brightness, Spacing, Speed, Distort Strength/Scale
and Wave Height shared by every lake Ripple Area in the world, pushed as single globals
(`_RiverRippleAreaUp`, `_RiverRippleAreaSpacing`, … `_RiverRippleAreaWaveHeight`).

**Why it went:** each Ripple Area now wears its own linked `RippleAreaPreset`, picked in the
External Environment Designer's left panel when the area is selected and edited in the Preset
Editor. The preset adds Normal Strength (the waves' normal lit by the Level Select Light).

**What was kept:** the numbers. `LevelSelectWaterPreset`'s values became
`Assets/ScriptsData/DataScripts/RippleAreaPresets/Default RippleArea.asset`, which the designer puts on
every area with no preset.

`RiverEdgeRippleSettings.RippleAreas.cs.txt` holds the removed slices verbatim.
