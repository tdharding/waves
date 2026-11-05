# Soul Path Glow — baked outer glow (retired 2026-11-01)

A second baked glow round each soul route's band: Outer Glow Strength (live, `_SoulGlowOuterStrength`)
and Outer Glow Reach (baked), saved as `SoulGlowOuter_<scene>` beside the inner glow atlas. Gathered in
the same pass as the inner glow (`CastToPatches` outer args: view share of each patch, smoothstep fade
from the band to the outer reach, walls block it) and added in `RiverGlow_Soul`.

Built from a misread of the user's ask. They wanted the soul PATH itself (the band drawn on the water)
to have an outer part, not a second light. Replaced by the Outer Path in `TravellingSoulZone.hlsl`.

The .txt files are the working copies as they were (Unity never compiles them); `OuterGlow.diff.txt`
is the whole change against the 26102026 commit, except the Lighting window's labels and stale
warnings, which are in `LevelSelectLightingWindow.cs.txt`.
