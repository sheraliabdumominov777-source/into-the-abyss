using System.Collections.Generic;
using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    public enum DamageType { HullBreach, PipeLeak, EngineFault, LoosePlate }

    public enum ToolType { Wrench, Welder, Hammer }

    /// <summary>
    /// One spot on the submarine that can break: a hull breach (weld it), a burst pipe or an engine fault (wrench),
    /// or a buckled plate (hammer). Inactive until <see cref="SubmarineDamage"/> breaks it. The forward axis points
    /// out of the surface. Visuals and sounds are built at runtime.
    /// </summary>
    public class DamagePoint : MonoBehaviour
    {
        public static readonly List<DamagePoint> All = new List<DamagePoint>();
        /// <summary>A player finished repairing this point (the network passes it on).</summary>
        public static event System.Action<DamagePoint> RepairedByPlayer;

        public DamageType type;
        public bool exterior;
        [Tooltip("Hull integrity lost while this is broken.")]
        public float severity = 12f;
        public float repairSeconds = 4f;
        public SubFXLibrary fx;

        public bool Broken { get; private set; }
        public float Progress { get; private set; }

        public ToolType Tool => type == DamageType.HullBreach ? ToolType.Welder : type == DamageType.LoosePlate ? ToolType.Hammer : ToolType.Wrench;

        public string Label
        {
            get
            {
                switch (type)
                {
                    case DamageType.HullBreach: return exterior ? "Hull breach (outside)" : "Hull breach, water coming in";
                    case DamageType.PipeLeak: return "Burst pipe";
                    case DamageType.EngineFault: return exterior ? "Damaged engine pod" : "Engine fault";
                    default: return "Buckled hull plate";
                }
            }
        }

        public string Verb => Tool == ToolType.Welder ? "Weld" : Tool == ToolType.Hammer ? "Hammer back" : "Tighten / fix";

        public Vector3 WorkPoint => transform.position + transform.forward * 0.04f;

        GameObject brokenVis, fixedVis;
        ParticleSystem[] loops;
        AudioSource loopAudio;
        Transform plate;
        float plateAngle, wobble;
        bool built;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Awake() => Build();

        // ---------------------------------------------------------------- state
        public void Break()
        {
            Build();
            if (Broken) return;
            Broken = true;
            Progress = 0f;
            if (fixedVis) fixedVis.SetActive(false);
            brokenVis.SetActive(true);
            foreach (var p in loops) p.Play();
            if (loopAudio) loopAudio.Play();
            plateAngle = 32f;
        }

        public void Repair(bool silent = false)
        {
            Build();
            if (!Broken) return;
            Broken = false;
            Progress = 0f;
            brokenVis.SetActive(false);
            foreach (var p in loops) p.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (loopAudio) loopAudio.Stop();
            if (fixedVis) fixedVis.SetActive(true);
            if (!silent) SubAudio.PlayAt(SubAudio.Clank, transform.position, 0.5f, 0.8f);
        }

        /// <summary>Called every frame while a player works on it with the right tool. Returns true when done.</summary>
        public bool Work(float dt)
        {
            if (!Broken) return false;
            Progress += dt / repairSeconds;
            if (Progress >= 1f) { Repair(); RepairedByPlayer?.Invoke(this); return true; }
            return false;
        }

        void Update()
        {
            if (!plate) return;
            float target = Broken ? 28f + Mathf.Sin(Time.time * 2.3f + wobble) * 4f * (1f - Progress) : 0f;
            target *= 1f - Progress * 0.85f;
            plateAngle = Mathf.MoveTowards(plateAngle, target, 60f * Time.deltaTime);
            plate.localRotation = Quaternion.Euler(-plateAngle, 0, 0);
            if (!Broken && plateAngle < 0.01f && brokenVis.activeSelf) brokenVis.SetActive(false);
        }

        static void Kill(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }

        /// <summary>Advance the particle effects (for editor preview renders).</summary>
        public void PreviewSimulate(float seconds)
        {
            Build();
            foreach (var p in loops) p.Simulate(seconds, true, true);
        }

        // ---------------------------------------------------------------- visuals
        void Build()
        {
            if (built) return;
            built = true;
            wobble = Random.value * 10f;
            brokenVis = new GameObject("Broken");
            brokenVis.transform.SetParent(transform, false);
            var list = new List<ParticleSystem>();
            Quaternion outward = Quaternion.identity;                   // particles' cone axis = local +Z = outward
            Quaternion inward = Quaternion.Euler(0, 180, 0);
            switch (type)
            {
                case DamageType.HullBreach:
                    Decal(brokenVis.transform, fx ? fx.crack : null, 0.75f);
                    Shards(brokenVis.transform, 5, 0.22f);
                    if (exterior)
                    {
                        // seen from outside: torn metal, air escaping
                        list.Add(SubFX.Make(brokenVis.transform, SubFX.Kind.Bubbles, fx, new Vector3(0, 0, 0.05f), outward));
                        loopAudio = SubAudio.Source(gameObject, SubAudio.Bubbles, true, 0.5f, 1.5f, 18f, false);
                    }
                    else
                    {
                        // seen from inside: sea water jetting in (the point's forward faces into the room)
                        list.Add(SubFX.Make(brokenVis.transform, SubFX.Kind.WaterSpray, fx, new Vector3(0, 0, 0.03f), outward * Quaternion.Euler(-12, 0, 0)));
                        loopAudio = SubAudio.Source(gameObject, SubAudio.Spray, true, 0.6f, 1.5f, 16f, false);
                    }
                    fixedVis = Patch(transform, 0.55f);
                    break;
                case DamageType.PipeLeak:
                    list.Add(SubFX.Make(brokenVis.transform, SubFX.Kind.Steam, fx, Vector3.zero, outward));
                    Shards(brokenVis.transform, 3, 0.08f);
                    loopAudio = SubAudio.Source(gameObject, SubAudio.Hiss, true, 0.55f, 1.5f, 16f, false);
                    fixedVis = Clamp(transform);
                    break;
                case DamageType.EngineFault:
                    list.Add(SubFX.Make(brokenVis.transform, SubFX.Kind.Sparks, fx, Vector3.zero, outward));
                    list.Add(SubFX.Make(brokenVis.transform, exterior ? SubFX.Kind.Bubbles : SubFX.Kind.Smoke, fx, Vector3.zero, outward));
                    loopAudio = SubAudio.Source(gameObject, SubAudio.Sparks, true, 0.5f, 1.5f, 16f, false);
                    break;
                case DamageType.LoosePlate:
                    // a hull plate torn loose along its top edge, flapping; hammered back flush when repaired
                    var hinge = new GameObject("PlateHinge").transform;
                    hinge.SetParent(brokenVis.transform, false);
                    hinge.localPosition = new Vector3(0, 0.22f, 0.02f);
                    var pl = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Kill(pl.GetComponent<Collider>());
                    pl.name = "Plate";
                    pl.transform.SetParent(hinge, false);
                    pl.transform.localPosition = new Vector3(0, -0.22f, 0.012f);
                    pl.transform.localScale = new Vector3(0.62f, 0.44f, 0.025f);
                    if (fx) pl.GetComponent<Renderer>().sharedMaterial = fx.hullPlate;
                    plate = hinge;
                    Decal(brokenVis.transform, fx ? fx.crack : null, 0.45f);
                    loopAudio = SubAudio.Source(gameObject, SubAudio.Creak, true, 0.35f, 1.5f, 14f, false);
                    if (exterior) list.Add(SubFX.Make(brokenVis.transform, SubFX.Kind.Bubbles, fx, new Vector3(0, -0.1f, 0.05f), outward));
                    fixedVis = Patch(transform, 0.5f);
                    break;
            }
            loops = list.ToArray();
            brokenVis.SetActive(false);
            if (fixedVis) fixedVis.SetActive(false);
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (!(r is ParticleSystemRenderer)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void Decal(Transform parent, Material m, float size)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Kill(q.GetComponent<Collider>());
            q.name = "Crack";
            q.transform.SetParent(parent, false);
            q.transform.localPosition = new Vector3(0, 0, 0.012f);
            q.transform.localRotation = Quaternion.Euler(0, 180, Random.Range(0f, 360f));   // quad faces -Z; flip it outward
            q.transform.localScale = Vector3.one * size;
            if (m) q.GetComponent<Renderer>().sharedMaterial = m;
        }

        void Shards(Transform parent, int n, float size)
        {
            for (int i = 0; i < n; i++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Kill(s.GetComponent<Collider>());
                s.name = "Shard";
                s.transform.SetParent(parent, false);
                float a = i / (float)n * 360f + Random.Range(-20f, 20f);
                var dir = Quaternion.Euler(0, 0, a) * Vector3.right;
                s.transform.localPosition = dir * size * 0.25f + Vector3.forward * 0.02f;
                s.transform.localRotation = Quaternion.LookRotation(Vector3.forward, dir) * Quaternion.Euler(Random.Range(25f, 55f), 0, 0);
                s.transform.localScale = new Vector3(size * Random.Range(0.4f, 0.7f), size * Random.Range(0.5f, 0.9f), 0.012f);
                if (fx) s.GetComponent<Renderer>().sharedMaterial = fx.darkMetal;
            }
        }

        GameObject Patch(Transform parent, float size)
        {
            var root = new GameObject("WeldedPatch");
            root.transform.SetParent(parent, false);
            var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Kill(p.GetComponent<Collider>());
            p.transform.SetParent(root.transform, false);
            p.transform.localPosition = new Vector3(0, 0, 0.01f);
            p.transform.localRotation = Quaternion.Euler(0, 0, Random.Range(-15f, 15f));
            p.transform.localScale = new Vector3(size, size * 0.8f, 0.018f);
            if (fx) p.GetComponent<Renderer>().sharedMaterial = fx.patch;
            for (int i = 0; i < 6; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Kill(b.GetComponent<Collider>());
                b.transform.SetParent(p.transform, false);
                float x = (i % 3 - 1) * 0.4f, y = i < 3 ? -0.38f : 0.38f;
                b.transform.localPosition = new Vector3(x, y, 0.6f);
                b.transform.localRotation = Quaternion.Euler(90, 0, 0);
                b.transform.localScale = new Vector3(0.05f, 0.5f, 0.05f * 1.25f);
                if (fx) b.GetComponent<Renderer>().sharedMaterial = fx.steel;
            }
            return root;
        }

        GameObject Clamp(Transform parent)
        {
            var root = new GameObject("PipeClamp");
            root.transform.SetParent(parent, false);
            var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Kill(c.GetComponent<Collider>());
            c.transform.SetParent(root.transform, false);
            c.transform.localPosition = new Vector3(0, 0, -0.02f);
            c.transform.localScale = new Vector3(0.13f, 0.06f, 0.13f);
            if (fx) c.GetComponent<Renderer>().sharedMaterial = fx.steel;
            return root;
        }
    }
}
