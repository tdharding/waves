# Reflection Gradient Map (retired 2026-11-29)

The baked water reflections first coloured everything they reflected through one **Gradient Map**
(`RiverReflectionSettings.gradient`, pushed as `_LevelSelectReflectionGradient`): the reflected
thing's brightness — light facing, darkened in shadow — looked up from dark to light. So a green
object reflected exactly like a grey one of the same brightness.

The user hadn't asked for the gradient and had it removed the same day it was built, in favour of a
baked **Colour map**: each downward ray reads the material's main texture × main colour × vertex
colour where it lands, and the water reflects that colour darkened by the same brightness.

These are the files as they were with the gradient:

- `Assets/ScriptsData/LevelSelectScripts/RiverReflectionSettings.cs` — `gradient`, `gradientSet`,
  `EnsureGradient`, `GradientTexture`.
- `Assets/TextureMatShader/LevelSelectMaterials/LevelSelectReflection.hlsl` — the gradient lookup.
- `Assets/Editor/LevelSelectReflectionBaker.cs` — the bake before the Colour map.

Also gone: `reflectionGradient` / `reflectionGradientSet` on `LevelSelectLight` (hidden, only kept
for the one-time copy onto the river water preset), and the tuner's `EnsureGradient` call.
