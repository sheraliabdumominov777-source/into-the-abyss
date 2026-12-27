using System.Collections.Generic;
using System.Linq;
using IntoTheAbyss.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// Hull integrity, flooding and engine power of the submarine, driven by its <see cref="DamagePoint"/>s.
    /// Crashes (<see cref="OnImpact"/>) and creature attacks (<see cref="CreatureHit"/>) break the damage points
    /// nearest to the hit, inside and out. Open breaches let water in; when the hull gives out the boat is reset.
    /// Debug keys: J = random crash damage, K = creature attack, F8 = repair everything.
    /// </summary>
    public class SubmarineDamage : MonoBehaviour
    {
        public static SubmarineDamage Main;

        public DamagePoint[] points;
        public SubFXLibrary fx;
        [Tooltip("Lights that pulse red when the hull is in trouble.")]
        public Light[] alarmLights;
        public Light[] allInteriorLights;
        public float floodPerBreach = 0.010f;
        public float drainRate = 0.025f;
        public float maxFloodHeight = 0.9f;

        public float Integrity => Mathf.Clamp01(1f - (points.Where(p => p.Broken).Sum(p => p.severity) + structural) / 100f);
        public float Flood01 { get; private set; }
        public float EnginePower
        {
            get
            {
                int faults = points.Count(p => p.Broken && p.type == DamageType.EngineFault);
                return Mathf.Max(0.25f, 1f - 0.3f * faults);
            }
        }
        public int BrokenCount => points.Count(p => p.Broken);

        // ---- network: the host decides what breaks; the other players get the list of broken points
        /// <summary>Network client: show the host's damage instead of simulating it.</summary>
        [System.NonSerialized] public bool puppet;
        /// <summary>The match handles a lost boat (game over) instead of the old reset.</summary>
        [System.NonSerialized] public bool resetOnFail = true;
        /// <summary>Host: the hull gave out.</summary>
        public static event System.Action Failed;
        /// <summary>Host: a warning line (sent to the other players).</summary>
        public static event System.Action<string, float> Said;
        /// <summary>Client: an explosion of ours hit the hull (the host applies it).</summary>
        public static System.Action<Vector3, float> PuppetImpact;
        public float Structural => structural;
        readonly Dictionary<DamagePoint, float> repairedLocally = new Dictionary<DamagePoint, float>();

        float structural, lastHit, failUntil, floodBuiltAt = -1;
        string message; float messageUntil;
        AudioSource alarm;
        Mesh floodMesh;
        MeshRenderer floodRenderer;
        readonly Dictionary<Light, float> baseIntensity = new Dictionary<Light, float>();
        float flickerUntil;
        SubmarineController sub;

        void Awake()
        {
            Main = this;
            sub = GetComponent<SubmarineController>();
            alarm = SubAudio.Source(gameObject, SubAudio.Alarm, true, 0.35f, 3f, 30f, false);
            foreach (var l in alarmLights.Concat(allInteriorLights)) if (l && !baseIntensity.ContainsKey(l)) baseIntensity[l] = l.intensity;
            var go = new GameObject("FloodWater");
            go.transform.SetParent(transform, false);
            floodMesh = new Mesh { name = "FloodWater" };
            go.AddComponent<MeshFilter>().sharedMesh = floodMesh;
            floodRenderer = go.AddComponent<MeshRenderer>();
            floodRenderer.sharedMaterial = fx ? fx.floodWater : null;
            floodRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            floodRenderer.enabled = false;
        }

        // ---------------------------------------------------------------- damage sources
        public void OnImpact(Vector3 worldPoint, float speed)
        {
            if (puppet) { PuppetImpact?.Invoke(worldPoint, speed); return; }
            if (Time.time - lastHit < 0.6f) return;
            lastHit = Time.time;
            int count = speed > 3.2f ? 3 : speed > 1.8f ? 2 : 1;
            SubAudio.PlayAt(SubAudio.Impact, worldPoint, Mathf.Clamp01(0.4f + speed / 4f), Random.Range(0.85f, 1.1f));
            Break(worldPoint, count);
            Say(speed > 2.5f ? "COLLISION! The hull is damaged." : "Scraped something. Check for damage.");
        }

        public void CreatureHit()
        {
            // somewhere along a random side of the hull
            var local = new Vector3(Random.value < 0.5f ? -2.6f : 2.6f, Random.Range(1.2f, 3.2f), Random.Range(-9f, 9f));
            var world = transform.TransformPoint(local);
            SubAudio.PlayAt(SubAudio.Groan, world, 1f, Random.Range(0.8f, 1.05f), 80f);
            SubAudio.PlayAt(SubAudio.Impact, world, 1f, 0.7f, 80f);
            Break(world, Random.Range(2, 4));
            ThirdPersonCamera.Shake(1f);
            flickerUntil = Time.time + 2.5f;
            if (sub) sub.Jolt(-transform.TransformDirection(local.x > 0 ? Vector3.right : Vector3.left) * 1.5f, Random.Range(-12f, 12f));
            Say("Something slammed into the hull!");
        }

        /// <summary>A sea monster bites (severity 1) or rams (2) the hull at a point.</summary>
        public void MonsterBite(Vector3 worldPoint, int severity, string who)
        {
            if (Time.time - lastHit < 0.8f) return;
            lastHit = Time.time;
            SubAudio.PlayAt(SubAudio.Impact, worldPoint, severity > 1 ? 1f : 0.6f, Random.Range(0.9f, 1.2f), 60f);
            Break(worldPoint, Mathf.Max(1, severity));
            ThirdPersonCamera.Shake(severity > 1 ? 0.6f : 0.3f);
            if (severity > 1)
            {
                flickerUntil = Time.time + 1.2f;
                if (sub) sub.Jolt((transform.position - worldPoint).normalized * 0.8f, Random.Range(-5f, 5f));
            }
            Say(severity > 1 ? $"A {who} rammed the hull!" : $"A {who} is biting the hull!");
        }

        /// <summary>Deep in the trench the water pressure finds the weak spots: a creak, then one new leak.</summary>
        public void PressureLeak()
        {
            var local = new Vector3(Random.Range(-2.4f, 2.4f), Random.Range(1.0f, 3.2f), Random.Range(-9f, 9f));
            var world = transform.TransformPoint(local);
            SubAudio.PlayAt(SubAudio.Creak, world, 1f, Random.Range(0.6f, 0.8f), 60f);
            Break(world, 1);
            ThirdPersonCamera.Shake(0.35f);
            Say("The pressure is cracking the hull!");
        }

        void Break(Vector3 worldPoint, int count)
        {
            var free = points.Where(p => !p.Broken).OrderBy(p => (p.transform.position - worldPoint).sqrMagnitude).ToList();
            // nearest outside first, then the nearest inside spot (the hit travels through the hull)
            var ext = free.FirstOrDefault(p => p.exterior);
            var inn = free.FirstOrDefault(p => !p.exterior);
            var picks = new List<DamagePoint>();
            if (ext) picks.Add(ext);
            if (inn && count > 1) picks.Add(inn);
            foreach (var p in free)
            {
                if (picks.Count >= count) break;
                if (!picks.Contains(p) && (p.transform.position - worldPoint).magnitude < 9f) picks.Add(p);
            }
            if (picks.Count == 0) structural += 8f * count;
            foreach (var p in picks) p.Break();
        }

        public void RepairAll()
        {
            foreach (var p in points) p.Repair(true);
            structural = 0f;
            Flood01 = 0f;
        }

        public void Say(string s, float seconds = 3.5f)
        {
            message = s; messageUntil = Time.time + seconds;
            if (!puppet) Said?.Invoke(s, seconds);
        }

        /// <summary>Show a warning without passing it on (received from the host).</summary>
        public void SayLocal(string s, float seconds) { message = s; messageUntil = Time.time + seconds; }

        /// <summary>Client: apply the host's damage state.</summary>
        public void ApplyNet(bool[] broken, float structuralDamage, float flood)
        {
            for (int i = 0; i < points.Length && i < broken.Length; i++)
            {
                var p = points[i];
                if (broken[i] && !p.Broken)
                {
                    // we just fixed it ourselves and the host has not heard yet
                    if (repairedLocally.TryGetValue(p, out float t) && Time.time - t < 2f) continue;
                    p.Break();
                }
                else if (!broken[i] && p.Broken) p.Repair(true);
            }
            structural = structuralDamage;
            Flood01 = flood;
        }

        public void NoteLocalRepair(DamagePoint p) => repairedLocally[p] = Time.time;

        // ---------------------------------------------------------------- update
        void Update()
        {
            var kb = IntoTheAbyss.Net.NetSession.I && IntoTheAbyss.Net.NetSession.I.IsClient ? null : InputGate.Kb;   // debug keys: whoever runs the boat
            if (kb != null)
            {
                if (kb.jKey.wasPressedThisFrame) OnImpact(transform.TransformPoint(new Vector3(Random.Range(-2.5f, 2.5f), 2f, Random.Range(-9f, 11f))), 2.5f);
                if (kb.kKey.wasPressedThisFrame) CreatureHit();
                if (kb.f8Key.wasPressedThisFrame) { RepairAll(); Say("Debug: everything repaired."); }
            }

            if (puppet) { UpdateFloodMesh(); UpdateAlarm(); return; }
            int breaches = points.Count(p => p.Broken && p.type == DamageType.HullBreach && !p.exterior);
            int extBreaches = points.Count(p => p.Broken && p.type == DamageType.HullBreach && p.exterior);
            bool wet = sub && !sub.Docked;     // afloat: breaches below the waterline take on water
            float inflow = wet ? (breaches + extBreaches * 0.5f) * floodPerBreach : 0f;
            Flood01 = inflow > 0 ? Mathf.Clamp01(Flood01 + inflow * Time.deltaTime) : Mathf.Max(0f, Flood01 - drainRate * Time.deltaTime);
            UpdateFloodMesh();
            UpdateAlarm();

            if ((Integrity <= 0f || Flood01 >= 1f) && failUntil <= 0f) Fail();
            if (failUntil > 0f && Time.time > failUntil) Recover();
        }

        void UpdateAlarm()
        {
            float integrity = Integrity;
            bool danger = integrity < 0.5f || Flood01 > 0.45f;
            if (danger && !alarm.isPlaying) alarm.Play();
            if (!danger && alarm.isPlaying) alarm.Stop();
            foreach (var l in alarmLights)
                if (l) l.intensity = baseIntensity[l] * (danger ? 0.6f + 1.4f * Mathf.Abs(Mathf.Sin(Time.time * 3.2f)) : 1f);
            if (Time.time < flickerUntil)
            {
                foreach (var l in allInteriorLights)
                    if (l) l.intensity = baseIntensity[l] * (Random.value < 0.4f ? 0.05f : Random.Range(0.5f, 1.2f));
            }
            else if (flickerUntil > 0)
            {
                foreach (var l in allInteriorLights)
                    if (l && !alarmLights.Contains(l)) l.intensity = baseIntensity[l];
                flickerUntil = 0;
            }
        }

        void Fail()
        {
            SubAudio.PlayAt(SubAudio.Groan, transform.position, 1f, 0.6f, 100f);
            ThirdPersonCamera.Shake(1.5f);
            if (!resetOnFail)
            {
                // the match is lost: the results screen takes over
                failUntil = float.MaxValue;
                Say("HULL FAILURE - the submarine is lost!", 6f);
                Failed?.Invoke();
                return;
            }
            failUntil = Time.time + 3.5f;
            Say("HULL FAILURE - the submarine is lost. Resetting...", 3.5f);
        }

        void Recover()
        {
            failUntil = 0f;
            RepairAll();
            if (sub) sub.ResetTo(sub.respawnPoint);
            var player = FindAnyObjectByType<ThirdPersonDiverController>();
            var spawn = transform.Find("Spawn - Control room") ?? transform;
            if (player) player.ResetInto(spawn);
            Say("You made it back. The boat has been patched up.");
        }

        void UpdateFloodMesh()
        {
            float h = HullShape.FloorY + 0.03f + Flood01 * maxFloodHeight;
            floodRenderer.enabled = Flood01 > 0.002f;
            if (!floodRenderer.enabled || Mathf.Abs(h - floodBuiltAt) < 0.005f) return;
            floodBuiltAt = h;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (float z = HullShape.SternBulkhead + 0.05f; z <= 11.9f; z += 0.4f)
            {
                float w = Mathf.Max(0.05f, HullShape.InnerHalfWidth(z, h) - 0.02f);
                verts.Add(new Vector3(-w, h, z)); verts.Add(new Vector3(w, h, z));
            }
            for (int i = 0; i + 3 < verts.Count; i += 2)
            {
                tris.AddRange(new[] { i, i + 2, i + 1, i + 1, i + 2, i + 3 });
            }
            floodMesh.Clear();
            floodMesh.SetVertices(verts);
            floodMesh.SetTriangles(tris, 0);
            floodMesh.RecalculateNormals();
            floodMesh.RecalculateBounds();
        }

        // ---------------------------------------------------------------- HUD
        void OnGUI()
        {
            int faults = 0;
            foreach (var p in points) if (p && p.Broken) faults++;
            DiveHud.Hull(Integrity, Flood01, faults);

            if (Time.time < messageUntil)
            {
                var big = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                big.normal.textColor = new Color(1f, 0.45f, 0.35f);
                GUI.Label(new Rect(0, Mathf.Max(74, Screen.height * 0.12f), Screen.width, 32), message, big);
            }
            if (failUntil > 0f)
            {
                GUI.color = new Color(0, 0, 0, Mathf.Clamp01(1f - (failUntil - Time.time) / 3.5f));
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }

        static string Short(DamageType t) =>
            t == DamageType.HullBreach ? "breach" : t == DamageType.PipeLeak ? "burst pipe" : t == DamageType.EngineFault ? "engine fault" : "loose plate";
    }
}
