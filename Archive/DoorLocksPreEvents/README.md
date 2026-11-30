# Door locks + stop off points before Events (retired 2026-11-12)

How locked arena doors and soul path stop off points hung together before everything went
through the Event system (EventLibrary / EventProgress, built 2026-11-11).

## What it was

- A **locked door** (arena Entrances box → Locked) offered its E "Unlock" point only once the soul
  juice had gone right round a **stop off point** whose Release Criteria → Door picked that door
  (`TravellingSoulFishController.DoorReady`). A Needs Event on the door, once Events existed,
  replaced that rule — empty Needs Event fell back to it.
- The **Unlock** dropdown on the door had one choice, Press E (`DesignerDoorLock.unlock`,
  `DoorUnlock` enum).
- A **stop off point** held the juice and its fish until its Door was unlocked
  (`SoulRoutePoint.releaseCriteria` = DoorUnlock, `releaseDoorArena`, `releaseDoorEntrance`).
  So the stop waited on the door, and the door waited on the stop.
- The locked doors' E points were stood up by the **soul fish controller**
  (`TravellingSoulFishController.SetUpDoorLocks`), from its own entry-trigger search — a scene
  without that controller had no locked doors at all.

## Why it went

The user wants every prerequisite to go through Events: a door's only prerequisite is its Needs
Event, a stop releases on its own Needs Event, and doors no longer depend on the soul fish.

## What replaced it

- Door: Needs Event empty = E unlocks straight away; set = E is offered once it has fired.
- Each `LevelSelectArenaController` stands up its own doors' Unlock points as the map starts
  (its portal links already hold the doors), from the scene's `LevelSelectDataController`.
- Stop off point: **Needs Event** picker in the Souls tool; the juice and fish hold until it has
  fired (empty = hold for good, as an unset Door did).
- Kept as they were: Prompt, Reach, Cinematic on unlock, Triggers Event on the door; the saved
  "door unlocked" record (`SoulJourneyData.UnlockDoor`, `SaveData.unlockedDoors`); the stop's
  ring, its fish circling and its Triggers Event.

## Files

- `LevelSelectDoorUnlockInteract.cs`, `LevelSelectDoorLocks.cs`, `TravellingSoulFishController.Stops.cs`,
  `ExternalEnvironmentDesigner.DoorLocks.cs` — verbatim copies as they stood.
- `LevelSelectDesignerData.DoorLocks.cs.txt` — the `DoorUnlock`/`DesignerDoorLock` and
  `SoulRoutePoint` slices of the shared data file.
- `TravellingSoulFishController.SetUpDoorLocksCall.cs.txt` — where the main controller called it.
