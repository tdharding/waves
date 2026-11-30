# Texture map: one colour per cell + Soften Edges (retired 2026-11-22)

What it was: the Landscape Maps **Texture** tab stored ONE colour per cell
(`LandscapeMaps.texture`, cells 0 Erase / 1 Red / 2 Blue / 3 Yellow). The shader (and the
designer canvas, in C#) read each colour as 0/1 per cell through a Catmull-Rom curve, then
`smoothstep(0.5 - s/2, 0.5 + s/2, read)` with a per-colour **Soften Edges** slider
(`softenRed/Blue/Yellow`, 0.3 default) — at most about one cell of feather.

Why it went: the user wanted ~10x more feathering, painted where they want it like the
Height map's Blend brush, not one setting per colour.

What replaced it: each cell holds an AMOUNT of Red, Blue and Yellow (`paintRed/paintBlue/
paintYellow` grids, 0-1). The Texture tab has Draw / Blend; Blend is the Height tab's box blur.
The Soften Edges sliders and `_LandscapePaintSoften` are gone. Old one-colour paintings are
converted on load (`LandscapeMaps.UpgradeTexture`).

Files: full copies of LandscapeMaps.cs and ExternalEnvironmentDesigner.LandscapeMaps.cs as they
were, plus the LandscapeTool.PushPaintMap and LandscapeShading.hlsl paint-weight slices.
