using UnityEngine;

namespace MissionSlice
{
    /// <summary>Follows the player from a fixed angle, high enough to keep nearby markers and the pits in view.</summary>
    public sealed class MissionFollowCamera : MonoBehaviour
    {
        public Transform target;
        public Vector3 offset = new Vector3(-5f, 11f, -11.5f);
        public float lookHeight = 1f;
        public float followSharpness = 8f;

        private bool placed;

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            Vector3 wanted = target.position + offset;
            transform.position = placed
                ? Vector3.Lerp(transform.position, wanted, 1f - Mathf.Exp(-followSharpness * Time.deltaTime))
                : wanted;
            placed = true;
            transform.rotation = Quaternion.LookRotation(target.position + Vector3.up * lookHeight - transform.position);
        }
    }
}
