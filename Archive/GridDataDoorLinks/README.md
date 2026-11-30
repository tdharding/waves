# GridData door links (retired 2026-11-29)

Arena doors and wall entrances used to lead into a **GridData** level: pressing E loaded the
world's Door Scene with that GridData and entrance index, and leaving the level brought the boat
back to the door it went in by.

Retired at the user's ask: doors now lead only into other **Level Designer levels** — each door
has a Level drop down (Level Designer levels) and a Door drop down (that level's arena doors and
wall entrances). See `Assets/Editor/LevelDesigner.DoorLinks.cs` and `LevelSelectDoors` in
`LevelSelectEnter.cs`.

Kept here:
- `LevelSelectEnter.cs` — the door script as it was: `CommitSelection` (GridData into
  `LevelSelectionCache`), `CacheBoatState`, `BringInTravellingSouls`, loading `sceneToLoad`.
- `DrawWallEntranceLevel.cs.txt` — the wall entrance's old Level (GridData) + Level Entrance rows.

Arenas still hold their GridData for their size, entrance count and souls; only where the doors
lead changed. `LevelExitController` (leaving a GridData level) is untouched.
