using System.Collections.Generic;
using UnityEngine;

namespace MissionSlice
{
    /// <summary>A text label drawn on screen above this object by MissionHud while it is near the player.</summary>
    public sealed class MissionLabel : MonoBehaviour
    {
        private static readonly List<MissionLabel> active = new List<MissionLabel>();

        public static IReadOnlyList<MissionLabel> Active => active;

        public string text = "";
        public float height = 2f;
        public Color color = Color.white;

        public Vector3 WorldPosition => transform.position + Vector3.up * height;

        private void OnEnable()
        {
            active.Add(this);
        }

        private void OnDisable()
        {
            active.Remove(this);
        }
    }
}
