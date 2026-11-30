# Lake island placement nodes (retired 2026-11-11)

What it was: points inside a lake island. Each one raised a hill (Height / Scale / Smoothness /
Rocky Noise, built as landscape hill points) and carried any number of pieces (tree, blob, spike,
tower, sphere) bound to it by `islandNodeId` + `islandOffset` on the piece (`IIslandPiece`), added
with + Tree / + Blob / ... buttons in the island's panel. Pieces followed their node when it or the
island moved.

Why it went: the user said islands don't need placement nodes, as long as pieces placed with
their own tools know the island's height and stand on it. Hills moved into an Island Preset
(Preset Editor window, Add Hill + Scene-view handles) along with Height and Bank Noise.

What was kept: the island ring of nodes + Curve; pieces standing on island ground
(`LakeIslandGroundY` via `LandscapeGroundY`); pieces inside an island now move with it when the
island is dragged (found by position at drag start, nothing stored).

Files: the editor partial, data partial and Select partial as they were just before the change;
the piece-binding field lines from LevelSelectDesignerData.cs.
