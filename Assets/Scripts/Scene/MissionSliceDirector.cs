using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// Ties the MissionSlice scene to the mission save system.
    ///
    /// It is the scene's IMissionZoneProvider (from the MissionZoneVolume boxes) and
    /// IGroundHeightProvider (a raycast onto the level's colliders), and installs both on
    /// MissionAutosave in Awake, before MissionAutosave loads the save. With them a save made in
    /// mid-air inside a zone is placed by the resume rules instead of falling back to spawn.
    ///
    /// It also starts the load (MissionAutosave.Begin, which is idempotent), notes where the
    /// resume put the player, refreshes what the loot, chests and enemies show, names the safe
    /// resume point the player stands on, and returns to the resume menu on Esc.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class MissionSliceDirector : MonoBehaviour, IMissionZoneProvider, IGroundHeightProvider
    {
        /// <summary>How close to a safe resume point, on the ground plane, counts as standing on it.</summary>
        public const float StandingOnRadius = 0.75f;
        public const float StandingOnHeight = 0.5f;

        public static MissionSliceDirector Current { get; private set; }

        public MissionStateMachine mission;
        public MissionAutosave autosave;
        public MissionPlayerController player;
        public MissionZoneVolume[] zones = new MissionZoneVolume[0];
        public MissionPitVolume[] pits = new MissionPitVolume[0];
        public SafeResumePointMarker[] safeResumePoints = new SafeResumePointMarker[0];
        public MissionLootItem[] loot = new MissionLootItem[0];
        public MissionChest[] chests = new MissionChest[0];
        public MissionEnemy[] enemies = new MissionEnemy[0];

        /// <summary>True once the save has been loaded (or found missing) and the scene objects show it.</summary>
        public bool Ready { get; private set; }

        /// <summary>The player position right after the load was applied, before any movement.</summary>
        public Vector3 AppliedPosition { get; private set; }

        /// <summary>The safe resume point the player is standing on, or null.</summary>
        public SafeResumePointMarker StandingOn { get; private set; }

        /// <summary>E.g. "SRP-03 Pit A near ledge"; "" when the player is not standing on one.</summary>
        public string StandingOnName => StandingOn != null ? StandingOn.DisplayName : "";

        // ---- IMissionZoneProvider ----

        public string ZoneAt(Vector3 position)
        {
            foreach (MissionZoneVolume zone in zones)
            {
                if (zone != null && zone.Contains(position))
                {
                    return zone.zoneName;
                }
            }

            return "";
        }

        // ---- IGroundHeightProvider ----

        public bool TryGetGroundHeight(string missionZone, Vector3 position, out float groundY)
        {
            if (Physics.Raycast(position + Vector3.up * 0.1f, Vector3.down, out RaycastHit hit, 500f, ~0,
                    QueryTriggerInteraction.Ignore))
            {
                groundY = hit.point.y;
                return true;
            }

            // No level geometry below: only what the capture itself establishes (the bridge deck).
            return MissionResume.DefaultGroundHeights.TryGetGroundHeight(missionZone, position, out groundY);
        }

        // ---- Unity ----

        private void Awake()
        {
            Current = this;
            if (autosave != null)
            {
                autosave.ZoneProvider = this;
                autosave.GroundHeights = this;
            }
        }

        private void Start()
        {
            if (autosave == null || mission == null || player == null)
            {
                Debug.LogError("[MissionSlice] MissionSliceDirector is not wired; rebuild the scene.");
                return;
            }

            // Colliders of a freshly loaded scene must be in the physics world before the load
            // asks for the ground height under a mid-jump save.
            Physics.SyncTransforms();
            autosave.Begin();

            AppliedPosition = player.transform.position;
            RefreshSceneObjects();
            UpdateStandingOn();
            Ready = true;

            Debug.Log("[MissionSlice] Mission started: resumed case '" + MissionResumeLauncher.ResumedCaseId
                + "', from save " + autosave.ResumedFromSave + ", position " + AppliedPosition.ToString("F3")
                + ", standing on '" + StandingOnName + "'.");
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                MissionResumeLauncher.ReturnToMenu();
                return;
            }

            UpdateStandingOn();
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        public void RefreshSceneObjects()
        {
            foreach (MissionLootItem item in loot)
            {
                if (item != null) item.Refresh();
            }

            foreach (MissionChest chest in chests)
            {
                if (chest != null) chest.Refresh();
            }

            foreach (MissionEnemy enemy in enemies)
            {
                if (enemy != null) enemy.Refresh();
            }
        }

        private void UpdateStandingOn()
        {
            StandingOn = null;
            if (player == null || !player.IsGrounded)
            {
                return;
            }

            Vector3 feet = player.transform.position;
            float nearest = StandingOnRadius;
            foreach (SafeResumePointMarker point in safeResumePoints)
            {
                if (point == null)
                {
                    continue;
                }

                Vector3 offset = feet - point.Position;
                float flat = new Vector2(offset.x, offset.z).magnitude;
                if (flat <= nearest && Mathf.Abs(offset.y) <= StandingOnHeight)
                {
                    nearest = flat;
                    StandingOn = point;
                }
            }
        }
    }
}
