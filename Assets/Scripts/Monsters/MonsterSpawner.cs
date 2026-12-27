using System.Collections.Generic;
using System.Linq;
using IntoTheAbyss.Player;
using IntoTheAbyss.Submarine;
using IntoTheAbyss.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IntoTheAbyss.Monsters
{
    /// <summary>
    /// Keeps the sea populated around the players: first-sheet creatures in zones 1 and 2 (bigger and faster in zone 2),
    /// the giants in zone 3. Monsters spawn out of sight, some distance away, and are removed again far behind you.
    /// Also keeps the hunt log (top left). Test key: N brings a monster of the current zone close to you.
    /// </summary>
    public class MonsterSpawner : MonoBehaviour
    {
        public static MonsterSpawner Main;

        public Monster[] prefabs;
        [Tooltip("How many monsters to keep around the players in zone 1, 2 and 3.")]
        public int[] budget = { 0, 6, 7, 3 };
        public float despawnDistance = 240f;
        public bool spawning = true;

        static readonly (string id, float w)[] Zone1 =
        {
            ("Slatefin", 30), ("Rustjaw", 16), ("GlowEel", 9), ("LanternJelly", 14), ("LampSquid", 8), ("LureAngler", 8), ("Shellcrab", 11), ("Gillshark", 3), ("Gulper", 1),
        };
        static readonly (string id, float w)[] Zone2 =
        {
            ("Slatefin", 12), ("Rustjaw", 14), ("GlowEel", 12), ("LanternJelly", 8), ("LampSquid", 12), ("LureAngler", 12), ("Shellcrab", 10), ("Gillshark", 12), ("Gulper", 8),
        };
        static readonly (string id, float w)[] Zone3 =
        {
            ("Rimejaw", 2), ("Veilreaper", 2), ("BoneWhale", 1), ("HollowWarden", 1), ("AbyssIsopod", 1), ("ThornLamprey", 1), ("DeepKraken", 1), ("GraveAngler", 1), ("RibSerpent", 1),
        };

        readonly List<Monster> live = new List<Monster>();
        float next;
        public int Kills { get; private set; }
        public float Bounty { get; private set; }
        /// <summary>Network client: the host spawns everything; this copy only shows the score.</summary>
        [System.NonSerialized] public bool puppet;
        /// <summary>Client: test key N asks the host for a monster near this point.</summary>
        public static System.Action<Vector3> SummonRequest;
        /// <summary>Host: a monster was hunted (monster, bounty it was worth).</summary>
        public static event System.Action<Monster, float> Scored;
        int focusRound;
        string lastKill; float lastKillTime;
        static readonly int envMask = ~((1 << 2) | (1 << Monster.Layer));

        void Awake()
        {
            Main = this;
            // Include the same species on the host and every client, including existing scenes.
            prefabs = (prefabs ?? System.Array.Empty<Monster>()).Concat(
                Resources.LoadAll<GameObject>("Titans").Select(g => g.GetComponent<Monster>()))
                .Where(m => m).Distinct().ToArray();
            // monsters move themselves: their colliders are only for weapons and sonar, never pushing the boat or the diver
            for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(Monster.Layer, i, true);
        }

        void OnEnable() => Monster.Killed += OnKilled;
        void OnDisable() => Monster.Killed -= OnKilled;

        void OnKilled(Monster m)
        {
            if (puppet) return;
            float worth = m.Info.bounty * (m.transform.lossyScale.x > 1.2f && m.Info.sheet == 1 ? 1.5f : 1f);
            Kills++;
            Bounty += worth;
            lastKill = m.Display; lastKillTime = Time.time;
            Scored?.Invoke(m, worth);
        }

        /// <summary>Client: the host's team score (a new kill shows the banner).</summary>
        public void SetScore(int kills, float bounty, string killName)
        {
            if (kills > Kills && !string.IsNullOrEmpty(killName)) { lastKill = killName; lastKillTime = Time.time; }
            Kills = kills; Bounty = bounty;
        }

        Monster Prefab(string id) => prefabs.FirstOrDefault(p => p && p.species == id);

        /// <summary>Where the action is: every diver in the water (all players) and the submarine out at sea.</summary>
        readonly List<Vector3> focusPoints = new List<Vector3>();
        List<Vector3> FocusPoints()
        {
            focusPoints.Clear();
            foreach (var d in DiverHealth.All) if (d.Exposed) focusPoints.Add(d.transform.position);
            var s = SubmarineController.Main;
            if (s && !s.Docked && s.Depth > 2f) focusPoints.Add(s.transform.position);
            return focusPoints;
        }

        /// <summary>One focus point (the players take turns, so monsters turn up around everyone).</summary>
        Vector3? Focus()
        {
            var f = FocusPoints();
            if (f.Count == 0) return null;
            return f[(focusRound++) % f.Count];
        }

        float NearestFocus(Vector3 p)
        {
            float best = float.MaxValue;
            foreach (var f in focusPoints) best = Mathf.Min(best, Vector3.Distance(p, f));
            return best;
        }

        void Update()
        {
            var kb = InputGate.Kb;
            if (kb != null && kb.nKey.wasPressedThisFrame)
            {
                if (puppet) { if (DiverHealth.All.Count > 0) SummonRequest?.Invoke(LocalFocus()); }
                else Summon();
            }
            if (puppet) return;
            if (Time.time < next || !DepthZones.Main) return;
            next = Time.time + 1.2f;
            live.RemoveAll(m => !m);
            var focus = Focus();
            var cam = Camera.main;
            foreach (var m in live.ToArray())
            {
                float far = despawnDistance * (m.Info != null && m.Info.sheet == 2 ? 1.5f : 1f);
                float dist = focus == null ? 0f : NearestFocus(m.transform.position);
                if (dist > far || (focus == null && m.Alive))
                {
                    if (focus != null && cam && Visible(cam, m.transform.position)) continue;
                    live.Remove(m);
                    Destroy(m.gameObject);
                }
            }
            if (!spawning || focus == null) return;
            int zone = DepthZones.ZoneAt(focus.Value);
            int sheet = zone >= 3 ? 2 : 1;
            int near = live.Count(m => m && m.Info != null && m.Info.sheet == sheet && Vector3.Distance(m.transform.position, focus.Value) < 200f);
            if (near < budget[Mathf.Clamp(zone, 1, 3)]) TrySpawn(focus.Value, zone, false);
        }

        static bool Visible(Camera cam, Vector3 p)
        {
            var v = cam.WorldToViewportPoint(p);
            return v.z > 0 && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f && v.z < 90f;
        }

        static string Pick((string id, float w)[] table)
        {
            float t = Random.value * table.Sum(e => e.w);
            foreach (var e in table) { t -= e.w; if (t <= 0f) return e.id; }
            return table[0].id;
        }

        /// <summary>Spawn one monster (or a school) for the zone, somewhere out of view around the focus point.</summary>
        public Monster TrySpawn(Vector3 focus, int zone, bool close)
        {
            string id = Pick(zone >= 3 ? Zone3 : zone == 2 ? Zone2 : Zone1);
            var prefab = Prefab(id);
            if (!prefab) return null;
            var info = SpeciesInfo.Get(id);
            var cam = Camera.main;
            float scale = (info.sheet == 1 && zone >= 2) ? SpeciesInfo.Zone2Scale : 1f;
            float r = prefab.radius * scale;
            for (int k = 0; k < 16; k++)
            {
                Vector2 c = Random.insideUnitCircle.normalized;
                Vector3 dir = new Vector3(c.x, 0, c.y);
                if (!close && cam && k < 10 && Vector3.Dot(dir, Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized) > 0.2f) continue;
                float dist = close ? Random.Range(14f, 22f) + r : zone >= 3 ? Random.Range(70f, 130f) : Random.Range(40f, 75f);
                Vector3 p = focus + dir * dist + Vector3.up * Random.Range(-12f, 8f);
                int pz = DepthZones.ZoneAt(p);
                if (info.sheet == 2 ? pz < 3 : pz > 2) continue;
                float surface = DepthZones.Main.surfaceY;
                if (p.y > surface - 4f - r) p.y = surface - 4f - r;
                if (!Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var floor, 600f, envMask, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Raycast(p, Vector3.up, surface - p.y, envMask, QueryTriggerInteraction.Ignore)) continue;   // under an overhang / inside rock
                if (info.behaviour == Behaviour.Walker) p.y = floor.point.y + prefab.footDepth * scale;
                else if (p.y - floor.point.y < r + 2f) p.y = floor.point.y + r + 2f + Random.Range(0f, 6f);
                if (p.y > surface - 3f) continue;
                pz = DepthZones.ZoneAt(p);
                if (info.sheet == 2 ? pz < 3 : pz > 2) continue;
                if (info.behaviour != Behaviour.Walker && Physics.CheckSphere(p, r * 0.8f, envMask, QueryTriggerInteraction.Ignore)) continue;
                if (!close && cam && Visible(cam, p)) continue;
                int count = id == "Slatefin" ? Random.Range(3, 6) : 1;
                Monster first = null;
                for (int q = 0; q < count; q++)
                {
                    Vector3 pp = p + (q == 0 ? Vector3.zero : Random.insideUnitSphere * 2.5f);
                    var m = Instantiate(prefab, pp, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
                    m.name = prefab.name;
                    m.spawned = true;
                    m.Init(pz);
                    m.leader = first;
                    if (!first) first = m;
                    live.Add(m);
                }
                return first;
            }
            return null;
        }

        /// <summary>Where the local player is (their diver, or the boat when piloting).</summary>
        static Vector3 LocalFocus()
        {
            foreach (var d in DiverHealth.All) if (!d.remote) return d.Exposed || !SubmarineController.Main ? d.transform.position : SubmarineController.Main.transform.position;
            return SubmarineController.Main ? SubmarineController.Main.transform.position : Vector3.zero;
        }

        /// <summary>Test key N: a monster of the current zone turns up close by, facing you.</summary>
        void Summon() => SummonAt(LocalFocus());

        /// <summary>Host: bring a monster of that zone close to a point (test key N, also for remote players).</summary>
        public void SummonAt(Vector3 at)
        {
            Vector3? focus = at;
            if (!DepthZones.Main) return;
            int zone = DepthZones.ZoneAt(focus.Value);
            var m = TrySpawn(focus.Value, zone, true);
            if (m) m.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(focus.Value - m.transform.position, Vector3.up).normalized + Vector3.up * 0.001f);
        }

        void OnGUI()
        {
            if (Kills == 0) return;
            if (Time.time - lastKillTime < 4f && lastKill != null)
            {
                var big = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                float a = Mathf.Clamp01(4f - (Time.time - lastKillTime));
                GUI.color = new Color(0, 0, 0, 0.6f * a);
                GUI.Label(new Rect(2, Screen.height * 0.22f + 2, Screen.width, 40), $"{lastKill} hunted!", big);
                GUI.color = new Color(1f, 0.85f, 0.45f, a);
                GUI.Label(new Rect(0, Screen.height * 0.22f, Screen.width, 40), $"{lastKill} hunted!", big);
            }
            GUI.color = Color.white;
        }
    }
}
