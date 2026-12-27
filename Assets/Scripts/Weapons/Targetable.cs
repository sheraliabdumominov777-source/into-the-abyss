using System.Collections.Generic;
using UnityEngine;

namespace IntoTheAbyss.Weapons
{
    /// <summary>
    /// Something a sonar ping can reveal and a sea mine can sense: add it to a creature (or a practice target).
    /// While marked, the player's HUD draws a marker on it through walls and murk.
    /// </summary>
    public class Targetable : MonoBehaviour
    {
        public static readonly List<Targetable> All = new List<Targetable>();
        [Tooltip("Where the marker is drawn, relative to the transform.")] public Vector3 centre;
        public string label = "Target";
        public float MarkedUntil { get; private set; }
        public bool Marked => Time.time < MarkedUntil;
        public Vector3 Centre => transform.TransformPoint(centre);

        public void Mark(float seconds) => MarkedUntil = Mathf.Max(MarkedUntil, Time.time + seconds);

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);
    }

}
