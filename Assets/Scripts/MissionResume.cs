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

    /// <summary>What the player gets back on relaunch.</summary>
    public sealed class ResumeState
    {
        public string[] LootPickedUp;
        public string[] ChestsOpened;
        public string[] EnemiesDefeated;
        public int Health;
        public Vector3 Position;
        public bool IsAlive;
        public MissionPhase Phase;
        public string[] EngagedEnemies;
        public bool IsFalling;
    }

    /// <summary>
    /// Supplied by the level: the mission zone a position is in, using the capture's zone names
    /// ("Spawn Meadow", "Rope Bridge", "Pit A", "Mineshaft", "Pit B", "Boss Cavern").
    /// MissionStateMachine has no zone concept, so this is asked once per save. The zone is how
    /// a save knows which pit the player was falling into.
    /// </summary>
    public interface IMissionZoneProvider
    {
        string ZoneAt(Vector3 position);
    }

    /// <summary>
    /// Supplied by the level: the height of the ground under a position, for resuming a save
    /// made mid-jump. Asked at resume time, never at save time.
    /// </summary>
    public interface IGroundHeightProvider
    {
        bool TryGetGroundHeight(string missionZone, Vector3 position, out float groundY);
    }

    /// <summary>
    /// The only ground height the quit-moments capture establishes: the rope bridge deck, Y = 18
    /// (RC-05 to RC-08). Everywhere else it reports "unknown". The scene should install a real
    /// provider (a raycast, say) on MissionAutosave.GroundHeights.
    /// </summary>
    public sealed class CapturedGroundHeights : IGroundHeightProvider
    {
        public const string RopeBridgeZone = "Rope Bridge";
        public const float RopeBridgeDeckY = 18f;

        public bool TryGetGroundHeight(string missionZone, Vector3 position, out float groundY)
        {
            if (missionZone == RopeBridgeZone)
            {
                groundY = RopeBridgeDeckY;
                return true;
            }

            groundY = 0f;
            return false;
        }
    }

    /// <summary>
    /// The resume rules from CLAUDE.md, as pure functions. Used both for captured quit moments
    /// (the RC cases) and for a real save loaded from disk.
    /// </summary>
    public static class MissionResume
    {
        public const string PitAZone = "Pit A";
        public const string PitBZone = "Pit B";

        /// <summary>SRP-03 "Pit A near ledge".</summary>
        public static readonly Vector3 PitASafePoint = new Vector3(58f, 10f, 22f);

        /// <summary>SRP-05 "Pit B rim ledge".</summary>
        public static readonly Vector3 PitBSafePoint = new Vector3(132f, 4f, 62f);

        public static readonly IGroundHeightProvider DefaultGroundHeights = new CapturedGroundHeights();

        /// <summary>The state to resume in after the game was closed at <paramref name="quit"/> and relaunched.</summary>
        public static ResumeState Resolve(QuitMoment quit)
        {
            return Resolve(quit, DefaultGroundHeights);
        }

        /// <summary>
        /// As <see cref="Resolve(QuitMoment)"/>, with the ground heights supplied by the caller.
        /// Throws ArgumentException for a quit moment the rules cannot place (an unknown motion
        /// state, a fall outside Pit A and Pit B, a jump over ground of unknown height).
        /// </summary>
        public static ResumeState Resolve(QuitMoment quit, IGroundHeightProvider groundHeights)
        {
            if (quit == null) throw new ArgumentNullException(nameof(quit));

            if (!TryParseMotionState(quit.MotionState, out MissionMotionState motion))
            {
                throw new ArgumentException(quit.Id + ": unknown motion state '" + quit.MotionState + "'.");
            }

            if (!TryResolvePosition(motion, quit.MissionZone, quit.Position, groundHeights,
                    out Vector3 position, out string problem))
            {
                throw new ArgumentException(quit.Id + ": " + problem);
            }

            return BuildState(quit.LootPickedUp, quit.ChestsOpened, quit.EnemiesDefeated, quit.Health,
                position, isDead: false);
        }

        /// <summary>
        /// The state to resume in from a loaded save. Same rules as for a quit moment, plus the one
        /// saved phase: a Dead save comes back Dead. If the position cannot be placed (see
        /// <see cref="TryResolvePosition"/>), <paramref name="fallbackPosition"/> is used and
        /// <paramref name="warning"/> says why; otherwise <paramref name="warning"/> is null.
        /// </summary>
        public static ResumeState Resolve(MissionSaveRecord save, IGroundHeightProvider groundHeights,
            Vector3 fallbackPosition, out string warning)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));

            warning = null;
            if (!TryResolvePosition(save.MotionState, save.MissionZone, save.Position, groundHeights,
                    out Vector3 position, out string problem))
            {
                position = fallbackPosition;
                warning = problem;
            }

            return BuildState(save.LootPickedUp, save.ChestsOpened, save.EnemiesDefeated, save.Health,
                position, save.IsDead);
        }

        /// <summary>
        /// Resume position by motion state:
        ///   Grounded, In Combat, Opening Chest: the recorded position.
        ///   Falling: the fixed safe point of the pit named by the zone.
        ///   Jumping: recorded X and Z at the ground height below.
        /// False when the inputs do not settle it; a raw mid-air position is never returned.
        /// </summary>
        public static bool TryResolvePosition(MissionMotionState motion, string missionZone, Vector3 recorded,
            IGroundHeightProvider groundHeights, out Vector3 resumePosition, out string problem)
        {
            problem = null;

            switch (motion)
            {
                case MissionMotionState.Grounded:
                case MissionMotionState.InCombat:
                case MissionMotionState.OpeningChest:
                    resumePosition = recorded;
                    return true;

                case MissionMotionState.Falling:
                    if (missionZone == PitAZone)
                    {
                        resumePosition = PitASafePoint;
                        return true;
                    }

                    if (missionZone == PitBZone)
                    {
                        resumePosition = PitBSafePoint;
                        return true;
                    }

                    resumePosition = default(Vector3);
                    problem = "falling, but mission zone '" + missionZone
                        + "' is neither '" + PitAZone + "' nor '" + PitBZone + "', so the pit safe point is unknown";
                    return false;

                case MissionMotionState.Jumping:
                    if (groundHeights != null
                        && groundHeights.TryGetGroundHeight(missionZone, recorded, out float groundY))
                    {
                        resumePosition = new Vector3(recorded.x, groundY, recorded.z);
                        return true;
                    }

                    resumePosition = default(Vector3);
                    problem = "jumping, but the ground height below is unknown in mission zone '" + missionZone + "'";
                    return false;

                default:
                    resumePosition = default(Vector3);
                    problem = "unknown motion state " + (int)motion;
                    return false;
            }
        }

        /// <summary>Maps the capture's Motion State column to the enum.</summary>
        public static bool TryParseMotionState(string text, out MissionMotionState motion)
        {
            switch (text)
            {
                case "Grounded": motion = MissionMotionState.Grounded; return true;
                case "In Combat": motion = MissionMotionState.InCombat; return true;
                case "Opening Chest": motion = MissionMotionState.OpeningChest; return true;
                case "Jumping": motion = MissionMotionState.Jumping; return true;
                case "Falling": motion = MissionMotionState.Falling; return true;
                default: motion = MissionMotionState.Grounded; return false;
            }
        }

        // Loot, chests, enemies defeated and health come back unchanged. State is always alive,
        // Exploring, nothing engaged, not falling; the one exception is a saved Dead phase.
        private static ResumeState BuildState(string[] loot, string[] chests, string[] enemies, int health,
            Vector3 position, bool isDead)
        {
            return new ResumeState
            {
                LootPickedUp = Copy(loot),
                ChestsOpened = Copy(chests),
                EnemiesDefeated = Copy(enemies),
                Health = health,
                Position = position,
                IsAlive = !isDead,
                Phase = isDead ? MissionPhase.Dead : MissionPhase.Exploring,
                EngagedEnemies = new string[0],
                IsFalling = false,
            };
        }

        private static string[] Copy(string[] ids)
        {
            return ids == null ? new string[0] : (string[])ids.Clone();
        }
    }
}
