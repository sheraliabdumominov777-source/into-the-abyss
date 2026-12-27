using System.Collections.Generic;
using IntoTheAbyss.Submarine;
using UnityEngine;

namespace IntoTheAbyss.Weapons
{
    public enum DamageKind { Pierce, Pulse, Blade, Blast, Shock }

    public struct HitInfo
    {
        public float damage;
        public DamageKind kind;
        public Vector3 point, direction;
        [Tooltip("Seconds the target is stunned (shock grenade).")] public float stun;
        public GameObject source;
    }

    /// <summary>Anything a weapon can hurt. The future sea monsters implement this.</summary>
    public interface IDamageable
    {
        void TakeHit(HitInfo hit);
        bool Alive { get; }
    }

    public static class Damage
    {
        /// <summary>Set by the player's weapon holder: a hit landed (for the hit marker).</summary>
        public static System.Action<HitInfo, bool> OnDamaged;

        public static bool Apply(Collider c, HitInfo hit)
        {
            if (!c) return false;
            var d = c.GetComponentInParent<IDamageable>();
            if (d == null || !d.Alive) return false;
            d.TakeHit(hit);
            OnDamaged?.Invoke(hit, !d.Alive);
            return true;
        }

        static readonly Collider[] buf = new Collider[64];

        /// <summary>Damage everything in a radius (falls off to 30% at the edge). Hits the submarine hull too if it is close.</summary>
        public static int Blast(Vector3 centre, float radius, float damage, DamageKind kind, float stun, GameObject source)
        {
            int n = Physics.OverlapSphereNonAlloc(centre, radius, buf, ~0, QueryTriggerInteraction.Collide);
            var done = new HashSet<IDamageable>();
            int hits = 0;
            for (int i = 0; i < n; i++)
            {
                var d = buf[i].GetComponentInParent<IDamageable>();
                if (d == null || !d.Alive || !done.Add(d)) continue;
                Vector3 p = buf[i].ClosestPoint(centre);
                float f = Mathf.Lerp(1f, 0.3f, Mathf.Clamp01((p - centre).magnitude / radius));
                var h = new HitInfo { damage = damage * f, kind = kind, point = p, direction = (p - centre).normalized, stun = stun, source = source };
                d.TakeHit(h);
                OnDamaged?.Invoke(h, !d.Alive);
                hits++;
            }
            // too close to your own boat: it hurts the hull
            var sub = SubmarineController.Main;
            if (kind == DamageKind.Blast && sub && SubmarineDamage.Main)
            {
                // (bounds, not ClosestPoint: that does not work on the hull's concave mesh colliders)
                foreach (var c in sub.GetComponentsInChildren<Collider>())
                {
                    if (c.isTrigger) continue;
                    if (c.bounds.SqrDistance(centre) < radius * radius * 0.25f)
                    {
                        SubmarineDamage.Main.OnImpact(c.bounds.ClosestPoint(centre), 4.5f);
                        break;
                    }
                }
            }
            return hits;
        }
    }
}
