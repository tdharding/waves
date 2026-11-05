# Gate Puzzle Stone Shader (retired 2026-11-02)

**What it was:** the gate puzzle on a rim node screen built its own parts at runtime (never saved)
and drew them with a hand-written shader, `Waves/GatePuzzleStone`. That shader included
RiverRunShading.hlsl but only copied some of RiverRunShader's steps. Each part (Backdrop,
Pathways, Nodes, Sphere, Rod) picked a stone type, Stone Scale and Brightness through a property
block. The backdrop was always shown. The rest showed only while the puzzle was up, or while the
tuner's Show Puzzle was on. The backdrop had an Offset, and the pathways and nodes had Edge
Softness (drawn see-through).

**Why it went:** the lighting on it never matched the stone around it. The user asked for the
puzzle to be always present and to go through the same process as every other river run stone
piece.

**What replaced it:**
- Generate builds the puzzle as saved meshes, run through `RiverMeshBuilder.ShadeAsStone`
  and drawn with the river run material.
- The pathways are real grooves and the nodes are real cups cut into a backdrop slab.
- Stones are picked in the Run Shading Tuner's Gate Puzzles Designation.

**Dropped:** per-part Brightness, Backdrop Offset, Edge Softness, Show Puzzle, and the per-part
stone and Stone Scale (now the Designation's parts and its Scale).

**Files here:**
- `GatePuzzleStone.shader` and `GatePuzzleStoneMat.mat`, verbatim.
- `.cs.txt` copies of the interact, the preset, the tuner, and the designer slice that made the
  material, as they were before the change.
