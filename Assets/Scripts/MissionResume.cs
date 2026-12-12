using System;
using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// One captured moment where the player quit the MissionSlice mission.
    /// One field per column of the "Quit Moments" sheet; text columns are kept verbatim.
    /// </summary>
    public sealed class QuitMoment
    {
        public string Id;                  // Resume Case ID, e.g. "RC-01"
        public string InterruptionType;    // e.g. "ios_phone_call", "switch_sleep_suspend"
        public string Platform;
        public string MissionBeat;
        public int TimeIntoMissionSeconds;
        public string MotionState;         // "Grounded", "In Combat", "Opening Chest", "Jumping", "Falling"
        public Vector3 Position;           // raw recorded position, may be mid-air
        public int Health;
        public string[] LootPickedUp;
        public string[] ChestsOpened;
        public string[] EnemiesDefeated;
        public string MissionZone;         // e.g. "Pit A", "Pit B"
        public string CapturedOn;          // yyyy-MM-dd, as written in the capture
    }

    /// <summary>
    /// Stand-in for MissionStateMachine's MissionPhase, which is not in this repo.
    /// Same phase names as the save list in CLAUDE.md; map it to MissionPhase when that exists.
    /// </summary>
    public enum ResumePhase
    {
        Exploring,
        Combat,
        Falling,
        Complete,
        Dead,
    }

    /// <summary>What the player gets back on relaunch.</summary>
    public sealed class ResumeState
    {
        public string[] LootPickedUp;
        public string[] ChestsOpened;
        public string[] EnemiesDefeated;
        public int Health;
        public Vector3 Position;
        public bool IsAlive;
        public ResumePhase Phase;
        public string[] EngagedEnemies;
        public bool IsFalling;
    }

    public static class MissionResume
    {
        /// <summary>The state to resume in after the game was closed at <paramref name="quit"/> and relaunched.</summary>
        public static ResumeState Resolve(QuitMoment quit)
        {
            throw new NotImplementedException();
        }
    }
}
