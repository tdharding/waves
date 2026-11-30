# Lake island nodes (retired 2026-11-11)

What it was: a lake island was banked ground gathered round one or more free nodes
(`DesignerIslandNode`: position + Height). Each node reached the island's Scale out, the reaches
smooth-min blended, Bank Noise on the shore, and each node's Height raised a hill. The island's
ground was built inside the lake's own object and cut into the lake's water and banks.

Why it went: nothing kept island nodes inside their lake (drag/add were unclamped, moving the
shoreline left islands behind), and the design wanted something else — an island as an AREA
(a ring of nodes, like the lake's shoreline) holding placement nodes that features stand on.

Kept: the island's ground builder (`RiverMeshBuilder.BuildLakeIsland`) and its bank falloff,
the Lake Islands designation/shading, island ground under spikes/trees/blobs/structures/spheres.

Files: whole copies of LakeShape.cs, LevelSelectDesignerData.Lakes.cs,
ExternalEnvironmentDesigner.Lakes.cs as they were, plus BuildLakeBanks (islands inside it).
