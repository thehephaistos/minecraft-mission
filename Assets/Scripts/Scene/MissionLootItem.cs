using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// A loot item of the mission, keyed by its LOOT id. Walking onto it picks it up. What it
    /// shows always follows the mission state: once the id is in the picked-up list the item is
    /// gone, including right after a resume.
    /// </summary>
    public sealed class MissionLootItem : MonoBehaviour
    {
        public const float PickUpRadius = 1.2f;

        public string lootId = "";
        public MissionStateMachine mission;
        public Transform player;
        public GameObject visual;

        /// <summary>True when the item is not shown in the scene any more.</summary>
        public bool IsShownGone => visual == null || !visual.activeSelf;

        public void Refresh()
        {
            if (mission != null && visual != null)
            {
                visual.SetActive(!mission.IsLootPickedUp(lootId));
            }
        }

        private void Update()
        {
            if (mission == null)
            {
                return;
            }

            if (player != null
                && !mission.IsLootPickedUp(lootId)
                && mission.Phase != MissionPhase.Dead
                && (player.position - transform.position).sqrMagnitude <= PickUpRadius * PickUpRadius)
            {
                mission.PickUpLoot(lootId);
            }

            Refresh();
        }
    }
}
