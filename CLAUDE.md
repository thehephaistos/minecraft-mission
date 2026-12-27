## Mission save list

`MissionStateMachine.cs` (MissionSlice scene) keeps all mission state in memory. This is the
decided list of what is restored when the player comes back. Follow it when implementing
save/restore; do not re-decide it.

The quit-moments capture treats Switch sleep as a quit moment like any other, so this list covers
it too: every case is the game being closed, then relaunched.

### Restore

- `lootPickedUp`: otherwise items respawn or disappear from the player's haul.
- `chestsOpened`: otherwise chests can be looted twice.
- `enemiesDefeated`: drives mission completion; `Score` is recomputed from it.
- `currentHealth`: otherwise quitting and reloading is a free full heal.
- Resume position: a NEW value, not an existing field. It is chosen by what the player was
  doing at the quit, not by the zone, and is never a raw mid-air `playerPosition`:
  - On the ground (walking, fighting, opening a chest): the position at the quit, including
    on a pit ledge or rim.
  - Mid-jump: the same X and Z at the height of the ground below.
  - Mid-fall in a pit (the pit rule): that pit's fixed safe point, Pit A SRP-03 (58, 10, 22)
    or Pit B SRP-05 (132, 4, 62), with health unchanged. The player does not die, because
    the captured quits are phone calls, sleeps and shutdowns, not the player's choice.
  - If no position was recorded yet, use `spawnPosition`.
- `phase`, only when it is `Dead`: nothing re-derives it, so a failed mission would come back alive.

### Do not save

- `phase` when `Combat`, `Falling` or `Complete`: resume in `Exploring` and let
  `EvaluateTransitions()` re-derive it. `Complete` returns on the first frame once all 12
  `enemiesDefeated` are restored.
- `engagedEnemies`: the enemy system must call `EngageEnemy()` again after a load. Not
  verified; this file never re-engages anything itself.
- `isFalling`, `fallVelocity`: set only by `TransitionTo()` and `Update()` from `phase`.
- `isGrounded`, `isNearPit`, `hitPitFloor`: set only through `SetGrounded()`, `SetNearPit()`
  and `ReportPitFloorContact()`. Their callers must report again after a load; until then
  the defaults are grounded and not near the pit.
- `damageFlashTimer`, `cameraShakeAmount`, `combatMusicFadeTimer`: all expire in under two seconds.
- `inputBuffer`, `inputBufferAge`: momentary button presses, meaningless after a restart.
- `Score`: derived from `enemiesDefeated`.

### When restoring

- Run after `Awake()`: it resets `currentHealth`, the player position and every `chestsOpened` entry.
- Apply the saved position to `playerTransform`, not `playerPosition`; `SyncPlayerPosition()`
  overwrites `playerPosition` from the transform every frame.

### When to save

`MissionAutosave` (same GameObject as `MissionStateMachine`) writes on these moments and nowhere
else, at most once per frame:

- Loot picked up, chest opened, enemy defeated: each is permanent progress on the save list.
- Combat ends (`Combat` -> `Exploring`): keeps the health the fight cost.
- Healed: otherwise a crash takes the heal back.
- Player dies: `Dead` is the one saved phase; without it a failed mission comes back alive.
- Every 30 s while grounded and `Exploring`: bounds lost position; waits while airborne, falling or in combat.
- `SavePlatform.OnSuspending`, any reason, any motion state: the last chance before the platform
  closes the game. Synchronous, inside the handler (tightest budget 0.5 s). Skipped only if the
  mission has not started or nothing changed since the last save.

Not on a hit, not every frame.

### Write order

Only through `SavePlatform` (no `System.IO` in gameplay code), always in this order:

1. Build all bytes in memory (`MissionSaveFormat`: version, length, payload, CRC-32).
2. `WriteBytes(TempSaveFileName, bytes)`
3. `Move(TempSaveFileName, LiveSaveFileName, overwrite: true)`
4. `Commit()`

Never `WriteBytes` to the live file. If a step throws, stop there; never delete the live file.

### Load rules

- Read only the live file; delete a leftover temp file, never read or promote it.
- Trust nothing before the version, length and checksum all pass. A missing or invalid save
  means start the mission fresh with a logged warning, never an exception.
- The save holds the raw position plus motion state and mission zone; `MissionResume` turns
  them into the resume position at load. A mid-air save it cannot place (no zone, or no ground
  height) resumes at `spawnPosition`.
- The zone and the ground height under a jump come from outside: `IMissionZoneProvider` and
  `IGroundHeightProvider` on `MissionAutosave`. In the MissionSlice scene `MissionSliceDirector`
  is both (zone boxes, and a raycast onto the level). Without a scene, the built-in ground
  heights know only the rope bridge deck, Y = 18.

### Resume cases

`Assets/Scripts/ResumeCases.cs` (`ResumeCases.All`) is the one copy of the 20 captured quit
moments, RC-01 to RC-20, and of the state each must resume in. The resume menu and both test
suites read it. Do not change a value in it to make a test pass.

- EditMode, `Assets/Tests/EditMode`: `ResumeCaseTests.cs` runs RC-01 to RC-20 through
  `MissionResume.Resolve()`; `MissionSaveTests.cs` covers saving, cut-off writes, corrupt files,
  the autosave moments and suspend; `ResumeMenuDataTests.cs` fails if the menu's data differs
  from the cases in any field.
- PlayMode, `Assets/Tests/PlayMode`: `ResumeCasePlayTests.cs` runs RC-01 to RC-20 on the live
  scene (menu, Continue, then all five fields, the scene objects by id, the state, the position
  as applied and again after one second). `MissionSlicePlayTests.cs` covers the menu, a cut-off
  write followed by a relaunch, and the greybox play. Tests point `SavePlatform.SaveDirectory`
  at a temp folder and restore it.

### Scene, menu and builds

- `Assets/Scenes/MissionSlice.unity` is a greybox generated by
  `Assets/Editor/MissionSliceSceneBuilder.cs`; do not edit it by hand. Regenerate with the menu
  MissionSlice > Rebuild Scenes, or
  `Unity -batchmode -quit -projectPath . -executeMethod MissionSliceSceneBuilder.BuildScenes`.
  Ground is under every recorded position and SRP-01 to SRP-06 (the builder checks). Loot, chest
  and enemy positions are placeholders. `spawnPosition` is set in the scene: (-52, 12, 4.5).
- `Assets/Scenes/ResumeMenu.unity` (build index 0) lists the 20 quit moments. Continue goes
  through the real path, `MissionResumeLauncher.ContinueCase`: the quit moment becomes a save
  record (raw position, motion state, zone), `MissionSaveStore` writes it, the MissionSlice scene
  loads, and `MissionAutosave` loads and resolves it. The menu has no teleport and no resume
  rules. "Continue last save" loads the scene on whatever `mission_save.dat` holds. Esc in the
  mission returns to the menu without saving.
- Builds go to `Builds/` (ignored by git):
  `-executeMethod MissionSliceBuild.BuildWindows` (needs the Windows Build Support module) and
  `-executeMethod MissionSliceBuild.BuildMac`. Windowed run:
  `-screen-fullscreen 0 -screen-width 1280 -screen-height 720`. F12 saves a screenshot.
- Test evidence is run from a neutral path, because Unity writes absolute paths into the
  results files and the repo is public: rsync the tree (without Library, Temp, Logs,
  UserSettings, Builds, .git) to `/Users/Shared/minecraft-mission`, run there
  `Unity -batchmode -projectPath /Users/Shared/minecraft-mission -runTests -testPlatform PlayMode -testResults results.xml`
  then the same with `-testPlatform EditMode -testResults results-editmode.xml`, and copy both
  files unedited into `qa-evidence/`. Rerun both after any code change.

### Not decided yet

- Nine cases carry the category `OpenQuestion` (RC-01, 02, 05, 06, 07, 08, 14, 19, 20): the
  capture cannot show whether a zone safe point (SRP-01, 02, 04 or 06) applies, so they
  expect the default position until the gameplay team answers.

- `Dead` has no way out in the code, so a restored `Dead` mission cannot be retried until
  something resets the save.
- Closing the game mid-combat resumes the player safe in `Exploring`, which escapes the
  fight. Accepted for now; the gameplay team may want to close it.
