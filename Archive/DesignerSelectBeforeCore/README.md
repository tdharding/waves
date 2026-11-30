# Designer Select tools — before the shared core (archived 2026-11-05)

The Level Select Designer and the Interior Designer each had their own Select tool. They were
replaced by one Select tool in the designers' shared core
(`Assets/Editor/DesignerCore/DesignerWindow.Select.cs`), so a change to how picking works reaches
both designers.

What's here, verbatim:

- `LevelSelectDesignerWindow.HandleSelectMode.cs.txt` — Level Select's old `HandleSelectMode`,
  cut from `LevelSelectDesignerWindow.cs`: the hand-ordered chain of TryPick… calls, the per-piece
  Delete / D key checks, and the river node, wall node, pipe node and obstacle drags.
- `LevelSelectDesignerWindow.NodeMultiSelect.cs` — Shift+click on river nodes (the node group).
- `LevelSelectDesignerWindow.RiverSelect.cs` — River Select's own click / Shift+click / drag
  (its panel, Raise / Lower and river drag starts are still in the live RiverSelect partial).
- `LevelSelectDesignerWindow.PipeSelect.cs` — Pipe Select's own click / Shift+click / drag and
  its panel list (now the core's `PipeSelectVariant` / `DrawPipeSelectList`).
- `LevelSelectDesignerWindow.NodePing.cs` — just `PipeNodeWorld`, now in the core's Pipes.
- `InteriorDesignerWindow.Selection.cs.txt` — the Interior Designer's SELECTION section and its
  own picking: `PickAt`, `PickKey`/`ReadPickKey`, its group drag, `TryGetPosition`/`SetPosition`,
  `DeleteSelection`.

What was kept: every behaviour each tool had is now a "kind" the core picks — top-most first,
each saying how it's found, shown, moved, rebuilt, deleted and copied (Level Select's in
`LevelSelectDesignerWindow.Select.cs`, the Interior's in `InteriorDesignerWindow.Select.cs`,
walls and pipes in the core). River nodes still drag alone as before (lead-ins locked, an arena's
other doors on its ring, Alt+drag slides), obstacles still slide along their path, a pipe node
still drops into the Pipes tool.

What changed (the user's decisions): Shift+click works on everything in both designers; a whole
wall (or pipe) is picked by its line in plain Select and Delete removes it; D duplicates every
piece that can be copied in both; Delete removes only the one the panel shows.

Pipes moved into the core at the same time (`DesignerCore/DesignerWindow.Pipes.cs`) so the
Interior Designer has them too.
