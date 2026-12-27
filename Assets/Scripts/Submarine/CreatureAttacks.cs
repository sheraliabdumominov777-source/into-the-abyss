using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// Placeholder for the deep-sea monsters: once the submarine is in zone 2 or 3, something unseen rams the hull
    /// every so often (thud, groan, lights flicker, the boat is shoved, things break). K triggers one at any time.
    /// Replace with real creature AI later; it only needs to call <see cref="SubmarineDamage.CreatureHit"/>.
    /// </summary>
    public class CreatureAttacks : MonoBehaviour
    {
        public float minDepth = 14f;
        public Vector2 interval = new Vector2(35f, 75f);
        public float warningSeconds = 4f;

        float next = -1f;
        bool warned;

        void Update()
        {
            var sub = SubmarineController.Main;
            var dmg = SubmarineDamage.Main;
            if (!sub || !dmg) return;
            // the real sea monsters (Monsters.MonsterSpawner) do the attacking now; this stays as the K test key's fallback
            if (Monsters.MonsterSpawner.Main && Monsters.MonsterSpawner.Main.isActiveAndEnabled) { next = -1f; return; }
            // nothing attacks in the shallows; the deeper zones get busier (see World.DepthZones)
            int zone = World.DepthZones.Main ? World.DepthZones.ZoneAt(sub.transform.position) : 2;
            if (sub.Docked || sub.Depth < minDepth || zone < 2) { next = -1f; return; }
            if (next < 0f)
            {
                Vector2 iv = zone >= 3 ? interval * 0.4f : interval * 1.3f;
                next = Time.time + Random.Range(iv.x, iv.y); warned = false;
            }
            if (!warned && Time.time > next - warningSeconds)
            {
                warned = true;
                // something circles the boat first
                var p = sub.transform.TransformPoint(new Vector3(Random.value < 0.5f ? -12f : 12f, 2f, Random.Range(-10f, 10f)));
                SubAudio.PlayAt(SubAudio.Groan, p, 0.8f, Random.Range(0.6f, 0.8f), 90f);
            }
            if (Time.time > next)
            {
                dmg.CreatureHit();
                next = -1f;
            }
        }
    }
}
