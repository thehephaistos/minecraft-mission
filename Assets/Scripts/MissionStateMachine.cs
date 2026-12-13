/*
 * MissionStateMachine.cs
 * Runs the MissionSlice scene's mission state machine from Update() and holds
 * everything the mission tracks during play. All values live in memory.
 * Loot, chest and enemy systems by Priya Raman (Senior Gameplay Engineer, Minecraft Gameplay).
 * Owned by the Minecraft Gameplay team (Tobias Lindqvist).
 */
using System.Collections.Generic;
using UnityEngine;

public enum MissionPhase
{
    Exploring,
    Combat,
    Falling,
    Dead,
    Complete
}

public partial class MissionStateMachine : MonoBehaviour
{
    public const string SceneName = "MissionSlice";

    public static readonly string[] LootIds =
    {
        "LOOT-01", "LOOT-02", "LOOT-03", "LOOT-04", "LOOT-05",
        "LOOT-06", "LOOT-07", "LOOT-08", "LOOT-09", "LOOT-10"
    };

    public static readonly string[] ChestIds =
    {
        "CHEST-01", "CHEST-02", "CHEST-03", "CHEST-04",
        "CHEST-05", "CHEST-06", "CHEST-07", "CHEST-08"
    };

    public static readonly string[] EnemyIds =
    {
        "ENEMY-01", "ENEMY-02", "ENEMY-03", "ENEMY-04", "ENEMY-05", "ENEMY-06",
        "ENEMY-07", "ENEMY-08", "ENEMY-09", "ENEMY-10", "ENEMY-11", "ENEMY-12"
    };

    private static readonly HashSet<string> ValidLootIds = new HashSet<string>(LootIds);
    private static readonly HashSet<string> ValidEnemyIds = new HashSet<string>(EnemyIds);

    private const int PointsPerEnemy = 100;
    private const float Gravity = -24f;
    private const float TerminalFallSpeed = -40f;
    private const float DamageFlashDuration = 0.25f;
    private const float ShakePerDamagePoint = 0.05f;
    private const float MaxCameraShake = 1f;
    private const float ShakeDecayPerSecond = 2f;
    private const float InputBufferWindow = 0.15f;
    private const int MaxBufferedInputs = 4;
    private const float CombatMusicFadeDuration = 1.5f;

    [SerializeField] private Transform playerTransform;
    [SerializeField] private Vector3 spawnPosition = new Vector3(12f, 64f, -8f);
    [SerializeField] private int maxHealth = 20;

    #region Phase
    private MissionPhase phase = MissionPhase.Exploring;
    public MissionPhase Phase => phase;
    #endregion

    #region Player
    private Vector3 playerPosition;
    private int currentHealth;
    private bool isGrounded = true;
    private bool isNearPit;
    private bool hitPitFloor;
    private float fallVelocity;
    private bool isFalling;
    #endregion

    #region Loot (Priya Raman)
    private readonly HashSet<string> lootPickedUp = new HashSet<string>();
    #endregion

    #region Chests (Priya Raman)
    private readonly Dictionary<string, bool> chestsOpened = new Dictionary<string, bool>();
    #endregion

    #region Enemies (Priya Raman)
    private readonly HashSet<string> enemiesDefeated = new HashSet<string>();
    private readonly HashSet<string> engagedEnemies = new HashSet<string>();
    public int Score => enemiesDefeated.Count * PointsPerEnemy;
    #endregion

    #region Feedback and input
    private float damageFlashTimer;
    private float cameraShakeAmount;
    private readonly Queue<string> inputBuffer = new Queue<string>();
    private float inputBufferAge;
    private float combatMusicFadeTimer;
    #endregion

    private void Awake()
    {
        foreach (string chestId in ChestIds)
        {
            chestsOpened[chestId] = false;
        }

        currentHealth = maxHealth;
        playerPosition = spawnPosition;

        if (playerTransform != null)
        {
            playerTransform.position = spawnPosition;
        }
        else
        {
            Debug.LogWarning($"[{SceneName}] Player Transform is not assigned on MissionStateMachine.");
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        SyncPlayerPosition();
        BufferInput(dt);
        TickFeedback(dt);

        if (phase == MissionPhase.Falling)
        {
            fallVelocity = Mathf.Max(fallVelocity + Gravity * dt, TerminalFallSpeed);
        }

        EvaluateTransitions();
    }

    private void SyncPlayerPosition()
    {
        if (playerTransform != null)
        {
            playerPosition = playerTransform.position;
        }
    }

    private void EvaluateTransitions()
    {
        switch (phase)
        {
            case MissionPhase.Exploring:
                if (!isGrounded && isNearPit)
                {
                    TransitionTo(MissionPhase.Falling);
                }
                else if (enemiesDefeated.Count == EnemyIds.Length)
                {
                    TransitionTo(MissionPhase.Complete);
                }
                else if (engagedEnemies.Count > 0)
                {
                    TransitionTo(MissionPhase.Combat);
                }
                break;

            case MissionPhase.Combat:
                if (!isGrounded && isNearPit)
                {
                    TransitionTo(MissionPhase.Falling);
                }
                else if (engagedEnemies.Count == 0)
                {
                    TransitionTo(enemiesDefeated.Count == EnemyIds.Length
                        ? MissionPhase.Complete
                        : MissionPhase.Exploring);
                }
                break;

            case MissionPhase.Falling:
                if (hitPitFloor)
                {
                    hitPitFloor = false;
                    ApplyDamage(currentHealth);
                }
                else if (isGrounded)
                {
                    TransitionTo(engagedEnemies.Count > 0 ? MissionPhase.Combat : MissionPhase.Exploring);
                }
                break;

            case MissionPhase.Dead:
            case MissionPhase.Complete:
                break;
        }
    }

    public void TransitionTo(MissionPhase next)
    {
        if (next == phase)
        {
            return;
        }

        MissionPhase previous = phase;

        if (previous == MissionPhase.Falling)
        {
            isFalling = false;
            fallVelocity = 0f;
        }

        if (previous == MissionPhase.Combat || next == MissionPhase.Combat)
        {
            combatMusicFadeTimer = CombatMusicFadeDuration;
        }

        if (next == MissionPhase.Falling)
        {
            isFalling = true;
            fallVelocity = 0f;
        }
        else if (next == MissionPhase.Dead)
        {
            inputBuffer.Clear();
            engagedEnemies.Clear();
        }

        phase = next;
        RequestAutosaveForTransition(previous, next);
        Debug.Log($"[{SceneName}] {previous} -> {next}");
    }

    public void SetGrounded(bool grounded) => isGrounded = grounded;

    public void SetNearPit(bool nearPit) => isNearPit = nearPit;

    public void ReportPitFloorContact()
    {
        if (phase == MissionPhase.Falling)
        {
            hitPitFloor = true;
        }
    }

    public void ApplyDamage(int amount)
    {
        if (amount <= 0 || phase == MissionPhase.Dead)
        {
            return;
        }

        currentHealth = Mathf.Max(0, currentHealth - amount);
        damageFlashTimer = DamageFlashDuration;
        cameraShakeAmount = Mathf.Min(MaxCameraShake, cameraShakeAmount + amount * ShakePerDamagePoint);

        if (currentHealth == 0)
        {
            TransitionTo(MissionPhase.Dead);
        }
    }

    public void Heal(int amount)
    {
        if (amount <= 0 || phase == MissionPhase.Dead)
        {
            return;
        }

        int healthBeforeHeal = currentHealth;
        currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        RequestAutosaveIf(currentHealth != healthBeforeHeal, MissionAutosaveTrigger.Healed);
    }

    public bool PickUpLoot(string lootId)
    {
        if (!ValidLootIds.Contains(lootId))
        {
            Debug.LogWarning($"[{SceneName}] Unknown loot id '{lootId}'.");
            return false;
        }

        return RequestAutosaveIf(lootPickedUp.Add(lootId), MissionAutosaveTrigger.LootPickedUp);
    }

    public bool OpenChest(string chestId)
    {
        if (!chestsOpened.TryGetValue(chestId, out bool isOpen))
        {
            Debug.LogWarning($"[{SceneName}] Unknown chest id '{chestId}'.");
            return false;
        }

        if (isOpen)
        {
            return false;
        }

        chestsOpened[chestId] = true;
        return RequestAutosaveIf(true, MissionAutosaveTrigger.ChestOpened);
    }

    public void EngageEnemy(string enemyId)
    {
        if (ValidEnemyIds.Contains(enemyId) && !enemiesDefeated.Contains(enemyId))
        {
            engagedEnemies.Add(enemyId);
        }
    }

    public bool DefeatEnemy(string enemyId)
    {
        if (!ValidEnemyIds.Contains(enemyId))
        {
            Debug.LogWarning($"[{SceneName}] Unknown enemy id '{enemyId}'.");
            return false;
        }

        engagedEnemies.Remove(enemyId);
        return RequestAutosaveIf(enemiesDefeated.Add(enemyId), MissionAutosaveTrigger.EnemyDefeated);
    }

    public bool ConsumeBufferedInput(string action)
    {
        if (inputBuffer.Count > 0 && inputBuffer.Peek() == action)
        {
            inputBuffer.Dequeue();
            return true;
        }

        return false;
    }

    private void BufferInput(float dt)
    {
        if (phase == MissionPhase.Dead || phase == MissionPhase.Complete)
        {
            return;
        }

        if (Input.GetButtonDown("Jump"))
        {
            EnqueueInput("Jump");
        }

        if (Input.GetButtonDown("Fire1"))
        {
            EnqueueInput("Attack");
        }

        if (inputBuffer.Count > 0)
        {
            inputBufferAge += dt;
            if (inputBufferAge > InputBufferWindow)
            {
                inputBuffer.Clear();
                inputBufferAge = 0f;
            }
        }
    }

    private void EnqueueInput(string action)
    {
        if (inputBuffer.Count >= MaxBufferedInputs)
        {
            inputBuffer.Dequeue();
        }

        inputBuffer.Enqueue(action);
        inputBufferAge = 0f;
    }

    private void TickFeedback(float dt)
    {
        damageFlashTimer = Mathf.Max(0f, damageFlashTimer - dt);
        cameraShakeAmount = Mathf.Max(0f, cameraShakeAmount - ShakeDecayPerSecond * dt);
        combatMusicFadeTimer = Mathf.Max(0f, combatMusicFadeTimer - dt);
    }
}
