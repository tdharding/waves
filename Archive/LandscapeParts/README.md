# Landscape Parts (Holes / NoiseUp / NoiseDown)

Retired 2026-11-01 on the user's ask. Each landscape designation (Landscape, Red, Blue, Yellow)
used to split into three parts, each wearing a variant A–D:

- **Holes** — below Hole Depth off the tile base (Hole Softness blend, `_LandscapeBaseY` pushed
  from the designer, Hole Depth gizmo plane on LandscapeTool).
- **NoiseUp / NoiseDown** — which way the rocky noise leant (Noise Softness blend), read from
  CalculateHills' Noise output.

These sat under a "Where The Parts Split" section in the Level Select Landscape Tuner.

Why it went: the painted Texture map designations (Red/Blue/Yellow) took over the job of saying
what the ground is. Each designation now wears ONE variant. Spikes moved under the Designation
dropdown. Paint Softness was kept.

Files here are verbatim copies from just before the change (`.txt` so nothing compiles them).
CalculateHills still outputs Noise and the subgraph still wires it in; the shader ignores it.
