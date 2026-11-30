# Interior Designer — first-pass walls (retired 2026-11-05)

The Interior Designer's first wall tool: its own data classes (`InteriorWall`, `InteriorWallNode`),
a thin map drawing (line + rings), a panel of plain property fields with an Outer Wall tick, and
walls built only at GENERATE.

**Why it went:** the user asked for one wall tool for both designers, so improvements reach both.
Interior walls now use Level Select's wall data (`LevelSelectDesignerData.DesignerWall` / `WallNode`)
and the shared tool in `Assets/Editor/DesignerCore/DesignerWindow.Walls.cs` — the same map look,
panel (Wall Presets, towers/turrets, perches, Texture Scale Override, archways, portholes, columns,
Destruction + Hole Grid, Occlusion, node copy/paste, Alt+drag slide), live rebuild and Lock Generate.

**What was kept:** the Outer Wall tick, now Interior-only and stored as `InteriorDesignerData.outerWallId`
(one id, so only one wall can be the outer wall); the water sizing off it (`WaterFromOuterWall`);
new interior walls still start at height 2 / thickness 0.5. No interior had walls when this changed,
so no data was converted.

Files: `InteriorWallData.cs.txt` (the data classes), `InteriorDesignerWindow.Walls.cs.txt` (the old
tool), `InteriorDesignerWindow.Generate.GenerateWalls.cs.txt` (its wall building).
