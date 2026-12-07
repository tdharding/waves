# Pipe Select (retired 2026-11-30)

**What it was:** the third tool under the Select button's ▾ arrow, in both the Level Designer and the
Interior Designer. Clicking a pipe picked the whole pipe, Shift+click added or took pipes away, and
dragging moved every picked pipe together. While it was on, the left panel only showed "Selected
Pipes (N)".

**Why it went:** the user asked for clicking a pipe's line, between its nodes, in plain Select to do
the same job, so a separate tool wasn't needed.

**What was kept:** the whole-pipe pick (`PipeSelectKind` in DesignerCore/SelectCoreModule.cs). It is
now always movable in plain Select: a drag on the line moves the whole pipe, and Shift+click groups
pipes with anything else. Delete and D (duplicate) work the same as before. Clicking a node still
picks that node.

**What's here:** `PipeSelect.cs.txt` holds verbatim slices of the removed code: the variant, its
left-panel list, and the hooks in both designers.
