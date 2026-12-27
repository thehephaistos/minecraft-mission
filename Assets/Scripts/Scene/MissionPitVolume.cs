using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// The open drop of a pit: the box over the pit mouth, from the pit floor to well above the
    /// rim. While the player is inside it the player controller reports SetNearPit(true), so
    /// leaving the ground here is a pit fall and not a jump. Centred on the transform, no collider.
    /// </summary>
    public sealed class MissionPitVolume : MonoBehaviour
    {
        public string pitName = "";
        public Vector3 size = Vector3.one;

        public bool Contains(Vector3 position)
        {
            return new Bounds(transform.position, size).Contains(position);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.6f);
            Gizmos.DrawWireCube(transform.position, size);
        }
    }
}
