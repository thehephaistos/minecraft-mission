/*
 * MissionStateMachine.Save.cs
 * The save-system half of MissionStateMachine: what a save captures, how a resume state is
 * applied, and the autosave requests raised from the gameplay methods. Kept in its own file so
 * MissionStateMachine.cs (Minecraft Gameplay team) only carries the one-line hooks.
 * The save list and resume rules are in CLAUDE.md.
 */
using System;
using System.Collections.Generic;
using MissionSlice;
using UnityEngine;

/// <summary>The gameplay moments that ask for an autosave. The 30 s timer lives in MissionAutosave.</summary>
public enum MissionAutosaveTrigger
{
    LootPickedUp,
    ChestOpened,
    EnemyDefeated,
    CombatEnded,
    Healed,
    PlayerDied
}

public partial class MissionStateMachine
{
    /// <summary>
    /// Raised at each autosave moment. MissionAutosave only notes the request and writes once at
    /// the end of the frame, so handlers must stay trivial: this runs inside gameplay calls.
    /// </summary>
    public event Action<MissionAutosaveTrigger> AutosaveRequested;

    public Vector3 SpawnPosition => spawnPosition;

    // ---- read-only views for the scene objects, the on-screen state panel and the tests ----

    public int CurrentHealth => currentHealth;

    public int MaxHealth => maxHealth;

    public bool IsGrounded => isGrounded;

    public bool IsNearPit => isNearPit;

    public bool IsFalling => isFalling;

    public bool IsLootPickedUp(string lootId) => lootPickedUp.Contains(lootId);

    public bool IsChestOpen(string chestId) => chestsOpened.TryGetValue(chestId, out bool isOpen) && isOpen;

    public bool IsEnemyDefeated(string enemyId) => enemiesDefeated.Contains(enemyId);

    public bool IsEnemyEngaged(string enemyId) => engagedEnemies.Contains(enemyId);

    /// <summary>Ids of the enemies currently engaged, sorted. Empty right after a load.</summary>
    public string[] EngagedEnemyIds => SortedIds(engagedEnemies);

    /// <summary>
    /// Motion state derived from what the state machine tracks. It has no "Jumping" or
    /// "Opening Chest" state: airborne and not going into a pit counts as Jumping, and
    /// Opening Chest is never produced (OpenChest() is instantaneous).
    /// "!isGrounded &amp;&amp; isNearPit" is the condition EvaluateTransitions() uses to enter Falling,
    /// so a save taken before the next Update() already counts as a pit fall.
    /// </summary>
    public MissionMotionState MotionState
    {
        get
        {
            if (phase == MissionPhase.Falling || (!isGrounded && isNearPit))
            {
                return MissionMotionState.Falling;
            }

            if (!isGrounded)
            {
                return MissionMotionState.Jumping;
            }

            return phase == MissionPhase.Combat ? MissionMotionState.InCombat : MissionMotionState.Grounded;
        }
    }

    /// <summary>
    /// The save list, read at this instant. <paramref name="missionZone"/> comes from outside
    /// (the state machine has no zone concept). Ids are sorted so equal states give equal bytes.
    /// </summary>
    public MissionSaveRecord CaptureSaveRecord(string missionZone)
    {
        var opened = new List<string>();
        foreach (KeyValuePair<string, bool> chest in chestsOpened)
        {
            if (chest.Value)
            {
                opened.Add(chest.Key);
            }
        }

        return new MissionSaveRecord
        {
            LootPickedUp = SortedIds(lootPickedUp),
            ChestsOpened = SortedIds(opened),
            EnemiesDefeated = SortedIds(enemiesDefeated),
            Health = currentHealth,
            // The transform is the live position; playerPosition is only its copy from the last Update().
            Position = playerTransform != null ? playerTransform.position : playerPosition,
            MotionState = MotionState,
            MissionZone = missionZone ?? "",
            IsDead = phase == MissionPhase.Dead,
        };
    }

    /// <summary>
    /// Puts a resolved resume state into the mission. Call after Awake(), which resets health,
    /// position and every chest. Everything on the "Do not save" list keeps its Awake() default;
    /// the phase is Exploring unless the save was Dead.
    /// </summary>
    public void ApplyResumeState(ResumeState state)
    {
        if (state == null) throw new ArgumentNullException(nameof(state));

        lootPickedUp.Clear();
        foreach (string lootId in state.LootPickedUp)
        {
            if (ValidLootIds.Contains(lootId))
            {
                lootPickedUp.Add(lootId);
            }
            else
            {
                Debug.LogWarning($"[{SceneName}] Save has unknown loot id '{lootId}'; ignored.");
            }
        }

        foreach (string chestId in ChestIds)
        {
            chestsOpened[chestId] = false;
        }

        foreach (string chestId in state.ChestsOpened)
        {
            if (chestsOpened.ContainsKey(chestId))
            {
                chestsOpened[chestId] = true;
            }
            else
            {
                Debug.LogWarning($"[{SceneName}] Save has unknown chest id '{chestId}'; ignored.");
            }
        }

        enemiesDefeated.Clear();
        foreach (string enemyId in state.EnemiesDefeated)
        {
            if (ValidEnemyIds.Contains(enemyId))
            {
                enemiesDefeated.Add(enemyId);
            }
            else
            {
                Debug.LogWarning($"[{SceneName}] Save has unknown enemy id '{enemyId}'; ignored.");
            }
        }

        engagedEnemies.Clear();
        currentHealth = Mathf.Clamp(state.Health, 0, maxHealth);

        // Set directly: TransitionTo() would raise an autosave request for the state being loaded.
        phase = state.Phase == MissionPhase.Dead ? MissionPhase.Dead : MissionPhase.Exploring;
        isFalling = false;
        fallVelocity = 0f;
        hitPitFloor = false;

        // The transform is what counts: SyncPlayerPosition() overwrites playerPosition from it every frame.
        playerPosition = state.Position;
        if (playerTransform != null)
        {
            playerTransform.position = state.Position;
        }
    }

    private bool RequestAutosaveIf(bool changed, MissionAutosaveTrigger trigger)
    {
        if (changed)
        {
            AutosaveRequested?.Invoke(trigger);
        }

        return changed;
    }

    private void RequestAutosaveForTransition(MissionPhase previous, MissionPhase next)
    {
        if (next == MissionPhase.Dead)
        {
            AutosaveRequested?.Invoke(MissionAutosaveTrigger.PlayerDied);
        }
        else if (previous == MissionPhase.Combat && next == MissionPhase.Exploring)
        {
            AutosaveRequested?.Invoke(MissionAutosaveTrigger.CombatEnded);
        }
    }

    private static string[] SortedIds(ICollection<string> ids)
    {
        var sorted = new string[ids.Count];
        ids.CopyTo(sorted, 0);
        Array.Sort(sorted, StringComparer.Ordinal);
        return sorted;
    }
}
