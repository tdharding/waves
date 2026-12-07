# Reflection Step March (retired 2026-12-04)

The baked water reflections' old way of finding what each water pixel's reflected line of sight
meets, plus the two settings that went with it.

## What it was

- **Steps** (`RiverReflectionSettings.steps`, River Tuner ▸ Reflections, 4–64): the line of sight
  was checked at fixed steps of Fade Distance ÷ Steps (50 m ÷ 64 = 0.78 m), then 5 halvings
  closed in on the edge.
- **Wave Wobble** (`RiverReflectionSettings.waveWobble`, 0–4): tilted the mirror by the water's
  own normal, times this. The preset had it at 3.82.
- **The bake's "enclosed" rule:** when a texel's ray left the first thing into air and then met
  the same mesh again below, the air was always taken for a hollow (a pipe's inside) and filled in.

## Why it went

- Fixed steps skipped anything thinner than a step. Where the steps landed shifted slowly from
  pixel to pixel, so the skipped and found parts formed bands along every reflection's edges:
  the "stretch marks". The user worked out the cause: "how steps distribute themselves across
  fade distance".
- Wave Wobble was removed on the user's request ("not sure what it does and maybe interfering").
- The enclosed rule also filled the open air under a spike's head over its own bell base, so the
  head reflected as a solid column down to the ground.

## What replaced it

- `LSReflect_March` in `LevelSelectReflection.hlsl` walks every texel's cell that the line of
  sight crosses, so nothing is stepped over and neighbouring pixels look in the same places.
  It skips 8×8-texel blocks it passes over, using the new Highest map (baked:
  `LevelSelectReflectionHighest_<scene>.asset`, plus `reflectionHighestParams` on the light).
- In the bake, `LookSideways` replaces the enclosed rule. From halfway down the air it looks
  along x, along z and both diagonals. The air is a hollow only if some way meets the same mesh
  in both directions within 8 m.
- Kept: the 5 halvings, Edge Softness and everything after the hit. The light's hidden legacy
  fields `reflectionSteps` and `reflectionWaveWobble` stay, but nothing reads them now.

## Files

- `LevelSelectReflection.StepMarch.hlsl.txt`: the old defines, mirror and march, verbatim.
- `RiverReflectionSettings.StepsWobble.cs.txt`: the two settings and their push/copy lines.
- `LevelSelectReflectionBaker.Enclosed.cs.txt`: the old same-mesh rule in `CastRays`.
