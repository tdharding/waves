# Lake Point Basin (retired 2026-11-21)

The lake floor's basin as first built (2026-11-09), cut verbatim from
`Assets/ScriptsData/LevelSelectScripts/RiverMeshBuilder.Lakes.cs`:
`BuildLakeBasin`, `BasinMiddle`, `ZipByArc`.

**What it did:** every basin ring was the foot of the bank slid a fraction of the way toward
ONE middle point (the point furthest from the shore), deeper each ring, then fanned to that point.

**Why it went:** on long or bent lakes (Lake_01) the far ends travel much further than the sides,
so the floor stretched and gathered at the middle, and rings could cross the bank on a bend.

**Replaced by:** an EVEN shrink — each ring is the foot of the bank moved in the same distance
all round (traced off a distance-from-shore map), so narrow arms close up first and shallower,
and the deepest ring closes flat along the lake's spine. Basin Rings / Basin Depth kept.
