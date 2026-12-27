using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// One of the six safe resume points of the capture ("Safe Resume Points" sheet). The
    /// transform sits exactly on the point. The marker is only a sign: which point a resume uses
    /// is decided by MissionResume, never by this object.
    /// </summary>
    public sealed class SafeResumePointMarker : MonoBehaviour
    {
        public string pointId = "";      // "SRP-01" to "SRP-06"
        public string pointName = "";    // e.g. "Pit A near ledge"
        public string missionZone = "";

        /// <summary>How the state panel names it, e.g. "SRP-03 Pit A near ledge".</summary>
        public string DisplayName => pointId + " " + pointName;

        public Vector3 Position => transform.position;
    }
}
