## Mission save list

`MissionStateMachine.cs` (MissionSlice scene) keeps all mission state in memory. This is the
decided list of what is restored when the player comes back. Follow it when implementing
save/restore; do not re-decide it.

Switch sleep suspends the game with memory intact, so the case this list covers is the game being closed.

### Restore

- `lootPickedUp`: otherwise items respawn or disappear from the player's haul.
- `chestsOpened`: otherwise chests can be looted twice.
- `enemiesDefeated`: drives mission completion; `Score` is recomputed from it.
- `currentHealth`: otherwise quitting and reloading is a free full heal.
- Last safe grounded position: a NEW value, not an existing field. Save the last position
  where the player was grounded and not near the pit, never the raw `playerPosition`, so
  nobody resumes mid-fall over the pit. If none was recorded yet, use `spawnPosition`.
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

### Not decided yet

- `Dead` has no way out in the code, so a restored `Dead` mission cannot be retried until
  something resets the save.
- Closing the game mid-fall or mid-combat resumes the player safe in `Exploring`, which
  escapes the fall or the fight. Accepted for now; the gameplay team may want to close it.
