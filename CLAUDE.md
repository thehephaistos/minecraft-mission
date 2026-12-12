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

### Resume cases

`Assets/Tests/EditMode/ResumeCaseTests.cs` holds 20 EditMode tests, RC-01 to RC-20, one per
captured quit moment. Each checks loot, chests, enemies defeated, health, position and state.
They call `MissionResume.Resolve()` in `Assets/Scripts/MissionResume.cs`, a stub that throws
`NotImplementedException`, so all 20 fail until the save code exists. Do not change an
expected value to make a test pass.

### Not decided yet

- Nine cases carry the category `OpenQuestion` (RC-01, 02, 05, 06, 07, 08, 14, 19, 20): the
  capture cannot show whether a zone safe point (SRP-01, 02, 04 or 06) applies, so they
  expect the default position until the gameplay team answers.

- `Dead` has no way out in the code, so a restored `Dead` mission cannot be retried until
  something resets the save.
- Closing the game mid-combat resumes the player safe in `Exploring`, which escapes the
  fight. Accepted for now; the gameplay team may want to close it.
