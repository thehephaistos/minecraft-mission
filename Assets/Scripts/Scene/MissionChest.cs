using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// A chest of the mission, keyed by its CHEST id. Press E next to it to open it. What it
    /// shows always follows the mission state: an opened chest has its lid up and reads
    /// "(open)", including right after a resume.
    /// </summary>
    public sealed class MissionChest : MonoBehaviour
    {
        public const float OpenRadius = 2.5f;

        private static readonly Color ClosedColor = new Color(0.55f, 0.33f, 0.12f);
        private static readonly Color OpenColor = new Color(1f, 0.85f, 0.25f);

        public string chestId = "";
        public MissionStateMachine mission;
        public Transform player;
        public Transform lid;
        public GreyboxColor body;
        public MissionLabel label;

        private bool shownOpen;
        private bool shownOnce;

        /// <summary>True when the chest is shown open in the scene (lid up).</summary>
        public bool IsShownOpen => shownOnce && shownOpen;

        public void Refresh()
        {
            if (mission == null)
            {
                return;
            }

            bool open = mission.IsChestOpen(chestId);
            if (shownOnce && open == shownOpen)
            {
                return;
            }

            shownOpen = open;
            shownOnce = true;

            if (lid != null)
            {
                lid.localPosition = open ? new Vector3(0f, 1.25f, 0.45f) : new Vector3(0f, 0.9f, 0f);
                lid.localRotation = open ? Quaternion.Euler(-70f, 0f, 0f) : Quaternion.identity;
            }

            if (body != null)
            {
                body.SetColor(open ? OpenColor : ClosedColor);
            }

            if (label != null)
            {
                label.text = open ? chestId + " (open)" : chestId + " (closed, E to open)";
            }
        }

        private void Update()
        {
            if (mission == null)
            {
                return;
            }

            if (player != null
                && Input.GetKeyDown(KeyCode.E)
                && mission.Phase != MissionPhase.Dead
                && (player.position - transform.position).sqrMagnitude <= OpenRadius * OpenRadius)
            {
                mission.OpenChest(chestId);
            }

            Refresh();
        }
    }
}
