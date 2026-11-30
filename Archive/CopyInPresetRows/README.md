# Copy-in preset rows (retired 2026-11-12)

Two preset slots in the External Environment Designer used to copy a preset's settings onto
the placed piece. Once copied, the piece and the preset were separate. Each row had a dropdown
plus Load / Save / Save as New:

- **Rim Node Preset** (`DrawRimNodePresetRow`, `SaveRimNodePreset`, `SaveRimNodePresetAsNew`):
  picking or Load put the preset on the node, Save wrote the node's settings over the preset,
  and Save as New made a new preset from the node.
- **Arena Door Preset** (`DrawDoorPresetRow(ref preset, profile)`): picking copied the shape onto
  the arena's door profile, Save overwrote the preset with the door's shape, and Save as New made
  a new preset from it.

## Why they went

The user asked for every preset slot to follow one route (2026-11-12): the core preset row in
`Assets/Editor/DesignerCore/PresetRowCoreModule.cs`. That row is a dropdown, **Edit** and
**New**, and its presets are linked to the pieces wearing them. Both kinds are now linked:

- Each has a page in the Preset Editor (`LevelSelectPresetEditorWindow.DrawRimNode` /
  `DrawArenaDoor`), and Save / Save as New live there.
- A preset edit reaches every piece wearing it (`TakeRimNodePreset` / `TakeArenaDoorPreset` in
  `OnPresetEdited`).
- A linked rim node's panel keeps only what stays with that node: its Side (None removes it),
  each screen's poster, and the gate a gate puzzle opens.
- A linked door's panel keeps only its heading and Use default.

## What was kept

- `RimNodePreset.CopyFrom` / `ApplyTo` are unchanged. A node still keeps its own posters and
  gates.
- `ArenaDoorPreset` is unchanged.
- The default door still follows the first preset in the ArenaDoorPresets folder.

The `.cs.txt` files here are the old code, word for word.
