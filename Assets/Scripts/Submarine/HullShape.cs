using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// The pressure hull's cross-section, mirrored from ArtSource/Submarine/build_submarine.py (keep the constants in
    /// sync). Works in the submarine's local space: x = starboard, y = up, z = towards the bow.
    /// Used to tell "inside the dry hull" from "in the water", and to shape the flood water surface.
    /// </summary>
    public static class HullShape
    {
        const float P = 2.5f, TH = 0.15f, DB = 1.4f;
        const float BOW0 = 5.0f + DB, BOW1 = 10.8f + DB, ST0 = -7.0f, ST1 = -11.3f;
        public const float FloorY = 0.6f, SternBulkhead = -9.45f, BowInterior = 12.0f;
        static readonly Vector2 Shaft = new Vector2(0f, 6.0f);
        const float ShaftR = 0.48f, ShaftBottom = 3.3f, ShaftTop = 5.35f;

        /// <summary>Half width, centre height and half height of the (outer or inner) section at local z.</summary>
        public static void Section(float z, bool inner, out float w, out float zc, out float hh)
        {
            float y = Mathf.Clamp(z, ST1, BOW1);
            if (y > BOW0)
            {
                float t = Mathf.Min((y - BOW0) / (BOW1 - BOW0), 1f);
                w = 2.7f - 0.8f * t * t;
                float zt = 4.2f - 1.7f * Mathf.Pow(t, 1.4f), zb = 0.55f * Mathf.Pow(t, 2.4f);
                zc = (zt + zb) / 2f; hh = (zt - zb) / 2f;
            }
            else if (y < ST0)
            {
                float t = Mathf.Min((ST0 - y) / (ST0 - ST1), 1f);
                float e = Mathf.Sqrt(Mathf.Max(0f, 1f - t * t));
                w = 0.6f + 2.1f * e; hh = 0.55f + 1.55f * e; zc = 2.1f + 0.2f * (1f - e);
            }
            else { w = 2.7f; zc = 2.1f; hh = 2.1f; }
            if (inner) { w -= TH; hh -= TH; }
        }

        /// <summary>Half width of the inner hull at local height y and station z (0 outside the section).</summary>
        public static float InnerHalfWidth(float z, float y)
        {
            Section(z, true, out float w, out float zc, out float hh);
            float q = 1f - Mathf.Pow(Mathf.Abs(y - zc) / hh, P);
            return q > 0f ? w * Mathf.Pow(q, 1f / P) : 0f;
        }

        /// <summary>True when a local point is inside the dry, pressurised interior (rooms + hatch shaft).</summary>
        public static bool InsideDry(Vector3 local)
        {
            if (local.z > SternBulkhead && local.z < BowInterior)
            {
                Section(local.z, true, out float w, out float zc, out float hh);
                if (Mathf.Pow(Mathf.Abs(local.x) / w, P) + Mathf.Pow(Mathf.Abs(local.y - zc) / hh, P) <= 1f) return true;
            }
            var d = new Vector2(local.x - Shaft.x, local.z - Shaft.y);
            return local.y > ShaftBottom && local.y < ShaftTop && d.sqrMagnitude < ShaftR * ShaftR;
        }
    }
}
