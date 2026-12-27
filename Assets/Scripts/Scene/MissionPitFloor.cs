using UnityEngine;

namespace MissionSlice
{
    /// <summary>Marks a ground collider as the floor of a pit: landing on it is reported with ReportPitFloorContact().</summary>
    public sealed class MissionPitFloor : MonoBehaviour
    {
        public string pitName = "";
    }
}
