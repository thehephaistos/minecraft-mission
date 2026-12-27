using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// An axis-aligned box of the level that belongs to one mission zone, named as in the capture
    /// ("Spawn Meadow", "Rope Bridge", "Pit A", "Mineshaft", "Pit B", "Boss Cavern"). The box is
    /// centred on the transform. It has no collider: it is asked by position.
    /// </summary>
    public sealed class MissionZoneVolume : MonoBehaviour
    {
        public string zoneName = "";
        public Vector3 size = Vector3.one;

        public bool Contains(Vector3 position)
        {
            return new Bounds(transform.position, size).Contains(position);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.6f);
            Gizmos.DrawWireCube(transform.position, size);
        }
    }
}
