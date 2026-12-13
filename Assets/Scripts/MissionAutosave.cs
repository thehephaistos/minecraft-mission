using System;
using System.Diagnostics;
using Minecraft.Mission.Platform;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MissionSlice
{
    /// <summary>
    /// Loads the mission save when the mission starts and decides when to write it.
    /// Sits on the same GameObject as MissionStateMachine.
    ///
    /// Autosave moments (and nowhere else): loot picked up, chest opened, enemy defeated, combat
    /// ends, healed, player dies, and every 30 s while grounded and Exploring. Requests are only
    /// noted when they happen; Tick() writes at most once per frame. A platform suspend
    /// (SavePlatform.OnSuspending) writes immediately, inside the handler.
    ///
    /// Unity calls Start/LateUpdate/OnDestroy; they only forward to Begin/Tick/End, which are
    /// public so EditMode tests can drive the component without a running game loop.
    /// </summary>
    [RequireComponent(typeof(MissionStateMachine))]
    public sealed class MissionAutosave : MonoBehaviour
    {
        public const float AutosaveIntervalSeconds = 30f;

        /// <summary>Level-supplied. Null means every save records an empty mission zone.</summary>
        public IMissionZoneProvider ZoneProvider;

        /// <summary>Level-supplied. Defaults to the one height the capture establishes (rope bridge deck).</summary>
        public IGroundHeightProvider GroundHeights = MissionResume.DefaultGroundHeights;

        private MissionStateMachine mission;
        private bool started;
        private bool saveRequested;
        private float secondsSinceSave;
        private byte[] lastSavedBytes;

        /// <summary>Number of saves written successfully since Begin().</summary>
        public int SaveCount { get; private set; }

        /// <summary>True once Begin() has loaded (or found no) save. No save is written before that.</summary>
        public bool HasStarted => started;

        /// <summary>True if Begin() resumed from a save, false if the mission started fresh.</summary>
        public bool ResumedFromSave { get; private set; }

        /// <summary>Wall-clock duration of the most recent suspend save, in seconds.</summary>
        public double LastSuspendSaveSeconds { get; private set; }

        private void Start()
        {
            Begin();
        }

        private void LateUpdate()
        {
            Tick(Time.deltaTime);
        }

        private void OnDestroy()
        {
            End();
        }

        /// <summary>
        /// Loads the live save, if there is a valid one, and applies it; then starts listening for
        /// autosave requests and platform suspends. Must run after MissionStateMachine.Awake()
        /// (Start() does), because Awake() resets what the load restores.
        /// </summary>
        public void Begin()
        {
            if (started)
            {
                return;
            }

            mission = GetComponent<MissionStateMachine>();
            if (mission == null)
            {
                Debug.LogError("[MissionSave] MissionAutosave needs a MissionStateMachine on the same GameObject.");
                return;
            }

            ResumedFromSave = false;
            if (MissionSaveStore.TryLoad(out MissionSaveRecord save))
            {
                ResumeState resume = MissionResume.Resolve(save, GroundHeights, mission.SpawnPosition, out string warning);
                if (warning != null)
                {
                    Debug.LogWarning("[MissionSave] Resume position cannot be placed (" + warning
                        + "); using the spawn position.");
                }

                mission.ApplyResumeState(resume);
                ResumedFromSave = true;
            }

            // What is in memory now is what a load would give back; a suspend before anything
            // changes has nothing to write.
            lastSavedBytes = TryBuildSaveBytes();
            saveRequested = false;
            secondsSinceSave = 0f;
            SaveCount = 0;

            mission.AutosaveRequested += HandleAutosaveRequested;
            SavePlatform.OnSuspending += HandleSuspending;
            started = true;
        }

        /// <summary>Stops listening. Called when the object is destroyed.</summary>
        public void End()
        {
            SavePlatform.OnSuspending -= HandleSuspending;
            if (mission != null)
            {
                mission.AutosaveRequested -= HandleAutosaveRequested;
            }

            started = false;
        }

        /// <summary>
        /// Once per frame, after gameplay has run. Writes one save if any autosave moment happened
        /// this frame, or if 30 s have passed since the last save and the player is grounded and
        /// Exploring (the timer waits while airborne, falling or in combat).
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!started)
            {
                return;
            }

            secondsSinceSave += deltaTime;

            bool timerDue = secondsSinceSave >= AutosaveIntervalSeconds
                && mission.Phase == MissionPhase.Exploring
                && mission.MotionState == MissionMotionState.Grounded;

            if (saveRequested || timerDue)
            {
                WriteSave(TryBuildSaveBytes());
            }
        }

        private void HandleAutosaveRequested(MissionAutosaveTrigger trigger)
        {
            saveRequested = true;
        }

        // Runs inside the platform's suspend callback with a budget as low as 0.5 s. Everything
        // here is synchronous: write, move and commit have finished when this returns.
        private void HandleSuspending(SuspendReason reason, float budgetSeconds)
        {
            if (!started)
            {
                return; // the mission has not started: memory holds Awake() defaults, not progress
            }

            Stopwatch stopwatch = Stopwatch.StartNew();
            try
            {
                byte[] bytes = TryBuildSaveBytes();
                if (bytes != null && SameBytes(bytes, lastSavedBytes))
                {
                    return; // nothing changed since the last save
                }

                WriteSave(bytes);
            }
            catch (Exception e)
            {
                Debug.LogError("[MissionSave] Suspend save failed. " + e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                stopwatch.Stop();
                LastSuspendSaveSeconds = stopwatch.Elapsed.TotalSeconds;
                if (LastSuspendSaveSeconds > budgetSeconds)
                {
                    Debug.LogWarning("[MissionSave] Suspend save for " + reason + " took "
                        + LastSuspendSaveSeconds.ToString("0.000") + " s, over the "
                        + budgetSeconds.ToString("0.00") + " s budget.");
                }
            }
        }

        private byte[] TryBuildSaveBytes()
        {
            try
            {
                MissionSaveRecord record = mission.CaptureSaveRecord(null);
                if (ZoneProvider != null)
                {
                    record.MissionZone = ZoneProvider.ZoneAt(record.Position) ?? "";
                }

                return MissionSaveFormat.Serialize(record);
            }
            catch (Exception e)
            {
                Debug.LogError("[MissionSave] Could not build the save bytes; nothing was written. "
                    + e.GetType().Name + ": " + e.Message);
                return null;
            }
        }

        // One attempt, whatever the outcome: a failed save is not retried every frame. The next
        // autosave moment, the timer or a suspend tries again.
        private void WriteSave(byte[] bytes)
        {
            saveRequested = false;
            secondsSinceSave = 0f;

            if (bytes != null && MissionSaveStore.TrySave(bytes))
            {
                lastSavedBytes = bytes;
                SaveCount++;
            }
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
            {
                return false;
            }

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
