# LevelSelectMapUI (first Tab map)

The level select's first Tab map, archived 2026-11-16 when it was rewritten.

- **What it was:** a uGUI map toggled by Tab. It drew one thin `Image` bar per node-to-node step
  of every Main River and Primary Branch path (straight lines between `designerData.nodes`
  positions, bounds fitted to the nodes), plus a red boat dot from `LevelSelectBoatControl`.
- **Why it went:** it needed a hand-built UI (Canvas Group, Map Container, Boat Dot, Background)
  that was never wired in LevelSelectWorld2, so Tab did nothing. The new version builds its own
  screen overlay and shows the designer canvas's landscape height map instead of node lines.
- **What was kept:** the same component (`LevelSelectMapUI`, same script GUID) and its
  `designerData` and `boatControl` fields, so the scene's existing component and wiring carry
  over. `padding`, `fadeSpeed` and `toggleKey` moved into `MapTunerPreset` (Map Tuner) with the
  same defaults.
