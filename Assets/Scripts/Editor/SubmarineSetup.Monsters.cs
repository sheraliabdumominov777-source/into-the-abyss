using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IntoTheAbyss.Monsters;
using IntoTheAbyss.Weapons;
using IntoTheAbyss.World;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// The sea monsters (Assets/Art/Monsters, built by ArtSource/Monsters/build_monsters.py): one prefab per species in
/// Assets/Prefabs/Monsters, rebuilt from the part tree in Monsters.json; the spawner and the Abyss Maws in the trench floor.
/// </summary>
public static partial class SubmarineSetup
{
    const string MonDir = "Assets/Art/Monsters";
    const string MonFbx = MonDir + "/Monsters.fbx";
    const string MonPrefabDir = "Assets/Prefabs/Monsters";

    static readonly (string name, string hex, float smooth, float emit, bool twoSided)[] MonDefs =
    {
        ("M_Mon_Slate", "8A96A3", 0.45f, 0, false), ("M_Mon_SlateDark", "5E6875", 0.45f, 0, false), ("M_Mon_Rust", "6E4A3C", 0.25f, 0, false),
        ("M_Mon_FinRed", "8A3B3B", 0.2f, 0, true), ("M_Mon_Olive", "5C6648", 0.45f, 0, false), ("M_Mon_Purple", "6A5478", 0.45f, 0, false),
        ("M_Mon_Bone", "BDB8AA", 0.2f, 0, false), ("M_Mon_BoneDark", "6F6A60", 0.2f, 0, false), ("M_Mon_Flesh", "4A161B", 0.5f, 0, true),
        ("M_Mon_Teeth", "DCD2BC", 0.5f, 0, false), ("M_Mon_Jelly", "4E7F98", 0.8f, 0.25f, true), ("M_Mon_Shell", "7F7B72", 0.25f, 0, false),
        ("M_Mon_Iso", "6C3F27", 0.3f, 0, false), ("M_Mon_Kraken", "6E3442", 0.45f, 0, false), ("M_Mon_Ghost", "7E9AA8", 0.2f, 0, true),
        ("M_Mon_Black", "121418", 0.6f, 0, false),
        ("M_Mon_GlowCyan", "4FE6FF", 0.5f, 4f, false), ("M_Mon_GlowOrange", "FFA13A", 0.5f, 4f, false), ("M_Mon_GlowYellow", "FFC93A", 0.5f, 4f, false),
        ("M_Mon_GlowRed", "FF2E2E", 0.5f, 5f, false), ("M_Mon_GlowPurple", "B04CFF", 0.5f, 4f, false), ("M_Mon_GlowEye", "A8F7FF", 0.6f, 5f, false),
    };

#pragma warning disable 0649
    [Serializable] class MonJson { public MonC[] creatures; }
    [Serializable] class MonC
    {
        public string name; public int sheet; public float length;
        public MonPart[] parts; public MonLight[] lights;
        public float[] centre, size, mouth;
        public bool upright, walker, lurker; public float footY;
    }
    [Serializable] class MonPart { public string name, parent, anim; public float[] pivot; public int i, side, k; public float amp = 1f; }
    [Serializable] class MonLight { public string part; public float[] pos, color; public float range, intensity; }
#pragma warning restore 0649

    static Vector3 V3(float[] a) => a == null || a.Length < 3 ? Vector3.zero : new Vector3(a[0], a[1], a[2]);

    /// <summary>Builds (or rebuilds) one prefab per species from the monster FBX + JSON. Returns them by species id.</summary>
    [MenuItem("Into The Abyss/Rebuild Titans")]
    public static void BuildTitans()
    {
        BuildMonsterPrefabs(true);
        AssetDatabase.SaveAssets();
    }

    static Dictionary<string, Monster> BuildMonsterPrefabs(bool titans = false)
    {
        var folder = titans ? MonDir + "/Titans" : MonDir;
        var fbx = titans ? folder + "/Titans.fbx" : MonFbx;
        var output = titans ? "Assets/Resources/Titans" : MonPrefabDir;
        var palette = titans ? new (string, string, float, float, bool)[] {
            ("M_Mon_SlateDark","16273C",.52f,0,false), ("M_Mon_Slate","304B67",.48f,0,false),
            ("M_Mon_Ghost","567697",.56f,0,false), ("M_Mon_Jelly","84B9D4",.62f,.12f,false),
            ("M_Mon_Teeth","D6EAF3",.44f,.05f,false), ("M_Mon_Black","060C19",.4f,0,false),
            ("M_Mon_GlowCyan","39DEFF",.5f,3,false), ("M_Mon_GlowEye","AEFAFF",.5f,6,false)
        } : MonDefs;
        var mats = SimpleMats(folder + "/Materials", palette);
        ConfigureSimpleFbx(fbx, mats, false);
        var src = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<GameObject>().Where(g => g.GetComponent<MeshFilter>()).ToDictionary(g => g.name, g => g);
        var data = JsonUtility.FromJson<MonJson>(File.ReadAllText(Path.ChangeExtension(fbx, ".json")));
        Directory.CreateDirectory(output);
        var result = new Dictionary<string, Monster>();
        foreach (var c in data.creatures)
        {
            var root = new GameObject(c.name);
            var parts = new Dictionary<string, Transform>();
            var pivots = new Dictionary<string, Vector3>();
            var joints = new List<MonsterJoint>();
            var renderers = new List<Renderer>();
            foreach (var p in c.parts)
            {
                var pv = V3(p.pivot);
                var parent = string.IsNullOrEmpty(p.parent) ? root.transform : parts[p.parent];
                Vector3 parentPivot = string.IsNullOrEmpty(p.parent) ? Vector3.zero : pivots[p.parent];
                var g = new GameObject(p.name);
                g.transform.SetParent(parent, false);
                g.transform.localPosition = pv - parentPivot;
                parts[p.name] = g.transform; pivots[p.name] = pv;
                if (src.TryGetValue($"{c.name}__{p.name}", out var mesh))
                {
                    var vis = new GameObject("Model");
                    vis.transform.SetParent(g.transform, false);
                    vis.transform.localRotation = mesh.transform.localRotation;
                    vis.transform.localScale = mesh.transform.localScale;
                    vis.AddComponent<MeshFilter>().sharedMesh = mesh.GetComponent<MeshFilter>().sharedMesh;
                    var mr = vis.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = mesh.GetComponent<MeshRenderer>().sharedMaterials;
                    mr.shadowCastingMode = c.sheet == 2 ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderers.Add(mr);
                    var b = mesh.GetComponent<MeshFilter>().sharedMesh.bounds;
                    if (b.size.magnitude > 0.08f) vis.AddComponent<BoxCollider>();
                }
                if (p.anim != "body" && p.anim != "static")
                    joints.Add(new MonsterJoint { t = g.transform, anim = p.anim, i = p.i, side = p.side, k = p.k, amp = p.amp <= 0 ? 1f : p.amp,
                                                  restPos = g.transform.localPosition, restRot = Quaternion.identity, restScale = Vector3.one });
            }
            var glows = new List<Light>();
            foreach (var l in c.lights ?? Array.Empty<MonLight>())
            {
                var lg = new GameObject("Glow Light");
                lg.transform.SetParent(parts[l.part], false);
                lg.transform.localPosition = V3(l.pos);
                var li = lg.AddComponent<Light>();
                li.type = LightType.Point;
                li.color = new Color(l.color[0], l.color[1], l.color[2]);
                li.range = l.range; li.intensity = l.intensity * 2.2f;
                li.shadows = LightShadows.None;
                glows.Add(li);
            }
            var mouth = new GameObject("Mouth").transform;
            mouth.SetParent(root.transform, false);
            mouth.localPosition = V3(c.mouth);
            Vector3 size = V3(c.size);
            var m = root.AddComponent<Monster>();
            m.species = c.name;
            m.joints = joints.ToArray();
            m.mouth = mouth;
            m.glows = glows.ToArray();
            m.renderers = renderers.ToArray();
            m.upright = c.upright;
            m.length = c.upright ? size.y : size.z;
            m.radius = c.lurker ? size.x * 0.5f : c.upright ? Mathf.Max(size.x, size.z) * 0.4f : Mathf.Max(size.x, size.y) * 0.42f;
            if (c.walker) m.radius = Mathf.Min(size.x, size.z) * 0.4f;
            if (titans && renderers.Count != c.parts.Length) throw new Exception($"Missing meshes for {c.name}");
            m.footDepth = c.walker ? -c.footY : 0f;
            var tg = root.AddComponent<Targetable>();
            tg.centre = V3(c.centre);
            tg.label = SpeciesInfo.Get(c.name)?.display ?? c.name;
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.None;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Monster.Layer;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{output}/{c.name}.prefab");
            Object.DestroyImmediate(root);
            result[c.name] = prefab.GetComponent<Monster>();
        }
        return result;
    }

    /// <summary>The spawner, plus the Abyss Maws waiting in the trench floor (they never move, so they are placed, not spawned).</summary>
    static void SetupMonsters(UwResult uw)
    {
        var prefabs = BuildMonsterPrefabs();
        DepthZones.Main = Object.FindFirstObjectByType<DepthZones>();
        Physics.SyncTransforms();
        var sp = new GameObject("Monster Spawner").AddComponent<MonsterSpawner>();
        sp.prefabs = prefabs.Values.OrderBy(p => p.species).ToArray();
        var lair = new GameObject("Trench Lairs").transform;
        var trench = uw.Marker("SP_Trench").position;
        int n = 0;
        foreach (float d in new[] { 70f, 190f, 320f })
        {
            Vector3 p = trench + uw.fwd * d + uw.lat * (n % 2 == 0 ? -12f : 14f);
            if (!Physics.Raycast(new Vector3(p.x, 0f, p.z), Vector3.down, out var hit, 800f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
            p = hit.point + Vector3.down * 0.6f;
            if (DepthZones.Main && DepthZones.ZoneAt(p) < 3) continue;
            var maw = (Monster)PrefabUtility.InstantiatePrefab(prefabs["AbyssMaw"], lair);
            maw.transform.SetPositionAndRotation(p, Quaternion.LookRotation(uw.fwd));
            maw.name = $"Abyss Maw {++n}";
        }
    }

    static int VerifyMonsters()
    {
        int problems = 0;
        void Bad(string s) { Debug.LogError("[VerifyMonsters] " + s); problems++; }
        var sp = Object.FindFirstObjectByType<MonsterSpawner>();
        if (!sp) Bad("no spawner");
        else
        {
            foreach (var id in SpeciesInfo.All.Keys)
                if (!sp.prefabs.Any(p => p && p.species == id)) Bad("no prefab for " + id);
            foreach (var p in sp.prefabs)
            {
                if (SpeciesInfo.Get(p.species) == null) Bad("unknown species " + p.species);
                int cols = p.GetComponentsInChildren<Collider>(true).Length;
                int moving = p.joints.Count(j => j.t);
                if (cols == 0) Bad(p.species + " has no colliders");
                if (moving == 0 && p.species != "AbyssMaw") Bad(p.species + " has no animated joints");
                if (!p.GetComponent<Targetable>()) Bad(p.species + " is not sonar targetable");
                Debug.Log($"[VerifyMonsters] {p.species,-13} sheet {SpeciesInfo.Get(p.species)?.sheet} joints {moving,3} colliders {cols,3} radius {p.radius:0.0} length {p.length:0.0} lights {p.glows.Length}");
            }
        }
        var maws = Object.FindObjectsByType<Monster>(FindObjectsSortMode.None).Where(m => m.species == "AbyssMaw").ToList();
        foreach (var m in maws) Debug.Log($"[VerifyMonsters] {m.name} at depth {5.2f - m.transform.position.y:0} m, zone {DepthZones.ZoneAt(m.transform.position)}");
        if (maws.Count == 0) Bad("no Abyss Maw in the trench");
        var player = Object.FindFirstObjectByType<IntoTheAbyss.Player.ThirdPersonDiverController>();
        if (!player || !player.GetComponent<IntoTheAbyss.Player.DiverHealth>()) Bad("player has no DiverHealth");
        Debug.Log($"[VerifyMonsters] Monster problems: {problems}");
        return problems;
    }
}
