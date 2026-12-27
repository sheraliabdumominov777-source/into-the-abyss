using System.Collections.Generic;
using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// An axis-aligned body of water (the sea, or the dry dock once flooded). Anything below <see cref="surfaceY"/>
    /// inside the box is underwater, except the dry interior of a submarine.
    /// </summary>
    public class WaterVolume : MonoBehaviour
    {
        public static readonly List<WaterVolume> All = new List<WaterVolume>();

        [Tooltip("World-space extents of the water (x/z footprint and the bottom).")]
        public Vector3 min = new Vector3(-100, -60, -100);
        public Vector3 max = new Vector3(100, 10, 100);
        [Tooltip("World height of the water surface (can change, e.g. while the dock floods).")]
        public float surfaceY = 5f;
        [Tooltip("Plane that renders the surface; it is moved to surfaceY.")]
        public Transform surfaceVisual;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public bool ContainsXZ(Vector3 p) => p.x >= min.x && p.x <= max.x && p.z >= min.z && p.z <= max.z;

        public bool Contains(Vector3 p) => ContainsXZ(p) && p.y < surfaceY && p.y > min.y;

        public void SetSurface(float y)
        {
            surfaceY = y;
            if (surfaceVisual)
            {
                var pos = surfaceVisual.position; pos.y = y; surfaceVisual.position = pos;
                surfaceVisual.gameObject.SetActive(y > min.y + 0.05f);
            }
        }

        void Start() => SetSurface(surfaceY);

        /// <summary>Is the point in water (ignores submarine interiors; see <see cref="SubmarineController.IsDry"/>).</summary>
        public static bool InWater(Vector3 p)
        {
            for (int i = 0; i < All.Count; i++)
                if (All[i].Contains(p)) return true;
            return false;
        }

        /// <summary>In water and not inside any submarine's dry hull.</summary>
        public static bool IsUnderwater(Vector3 p) => InWater(p) && !SubmarineController.AnyDry(p);

        /// <summary>The surface height above a point (highest volume whose footprint contains it).</summary>
        public static bool SurfaceAt(Vector3 p, out float surface)
        {
            surface = float.NegativeInfinity;
            bool found = false;
            for (int i = 0; i < All.Count; i++)
            {
                var v = All[i];
                if (!v.ContainsXZ(p) || p.y < v.min.y || v.surfaceY <= v.min.y + 0.05f) continue;
                if (v.surfaceY > surface) { surface = v.surfaceY; found = true; }
            }
            return found;
        }
    }
}
