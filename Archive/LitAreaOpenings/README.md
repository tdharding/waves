# Lit Area openings (retired 2026-11-03)

The Lit Areas tool in the Level Select Lighting window used to offer, for a wall or river run
in the light's way, an opening made for you in the designer: Add/Widen Porthole, Add/Widen
Destruction, Add Hole — with a "Changes made" list (Revert / Forget) saved on each Lit Area.

Removed on the user's ask: not ready (it put a hole 170 units from its node, on
Wall_e2ecc0d8…_Chunk5). The Lit Areas lines, circles and "blocked by …" stay; openings are
made by hand.

- `LevelSelectDesignerWindow.LitAreas.cs.txt` — PlanLitAreaFix, porthole/hole sizing, Revert.
- `LevelSelectLightingWindow.LitAreas.cs.txt` — the window section as it was, with fix buttons
  and the Changes made list.
- `LevelSelectLight.LitAreaChange.cs.txt` — LitArea with `changes`, LitAreaOpening, LitAreaChange.
