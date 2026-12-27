using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IntoTheAbyss.Player;
using IntoTheAbyss.Submarine;
using IntoTheAbyss.Weapons;
using IntoTheAbyss.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// The underwater world around the island (Assets/Art/Underwater, built by ArtSource/Underwater/build_underwater.py),
/// the three depth zones, and the hand-held weapons (Assets/Art/Weapons, built by ArtSource/Weapons/build_weapons.py):
/// the weapon cage in the submarine, ammo crates and the practice targets in the shallows.
/// </summary>
public static partial class SubmarineSetup
{
    const string UwDir = "Assets/Art/Underwater";
    const string UwFbx = UwDir + "/Underwater.fbx";
    const string WpnDir = "Assets/Art/Weapons";
    const string WpnFbx = WpnDir + "/Weapons.fbx";
    const float WeaponScale = 1.15f;

    // name, colour, smoothness, emission, double sided
    static readonly (string name, string hex, float smooth, float emit, bool twoSided)[] UwDefs =
    {
        ("M_Uw_Sand", "B9A77C", 0.05f, 0, false), ("M_Uw_Silt", "6F6B5C", 0.05f, 0, false), ("M_Uw_SiltDeep", "3B3C3E", 0.08f, 0, false),
        ("M_Uw_Rock", "6E7176", 0.08f, 0, false), ("M_Uw_RockMoss", "52704A", 0.06f, 0, false), ("M_Uw_RockDeep", "33363C", 0.1f, 0, false),
        ("M_Uw_Kelp", "7C9A32", 0.25f, 0, true), ("M_Uw_KelpDark", "556F24", 0.25f, 0, true),
        ("M_Uw_Sponge", "D9A23A", 0.1f, 0, false), ("M_Uw_CoralOrange", "E2703A", 0.15f, 0, false), ("M_Uw_CoralPink", "E07FA6", 0.15f, 0, false),
        ("M_Uw_CoralPurple", "8B5CC4", 0.15f, 0, false), ("M_Uw_Starfish", "E8573A", 0.2f, 0, false), ("M_Uw_Anemone", "C94F8E", 0.3f, 0.4f, false),
        ("M_Uw_Rust", "7A4A2C", 0.2f, 0, false), ("M_Uw_RustDark", "4A3022", 0.15f, 0, false), ("M_Uw_Metal", "6F767D", 0.4f, 0, false),
        ("M_Uw_MetalDark", "3A3F45", 0.35f, 0, false), ("M_Uw_Hazard", "D6A21E", 0.3f, 0, false), ("M_Uw_Glass", "6FCFDF", 0.9f, 0.6f, false),
        ("M_Uw_RedLight", "FF2A1A", 0.5f, 6f, false), ("M_Uw_Glow", "4FE6FF", 0.5f, 4f, false), ("M_Uw_VentGlow", "FF7A2A", 0.5f, 5f, false),
        ("M_Uw_Bone", "CFC6AE", 0.15f, 0, false),
    };

    static readonly (string name, string hex, float smooth, float emit, bool twoSided)[] WpnDefs =
    {
        ("M_Wpn_Yellow", "E0A41E", 0.4f, 0, false), ("M_Wpn_Grey", "B9B6AC", 0.35f, 0, false), ("M_Wpn_Dark", "33373D", 0.35f, 0, false),
        ("M_Wpn_Black", "17181B", 0.25f, 0, false), ("M_Wpn_Steel", "A3A8AD", 0.7f, 0, false), ("M_Wpn_Glow", "4FE6FF", 0.6f, 3.5f, false),
        ("M_Wpn_Glass", "6FD8E8", 0.9f, 0.8f, false), ("M_Wpn_Rope", "C9A53A", 0.1f, 0, false),
        ("M_Wpn_TargetRed", "D8342A", 0.3f, 0, false), ("M_Wpn_TargetWhite", "EEEAE0", 0.3f, 0, false),
    };

    static Dictionary<string, Material> SimpleMats(string dir, (string name, string hex, float smooth, float emit, bool twoSided)[] defs)
    {
        Directory.CreateDirectory(dir);
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var res = new Dictionary<string, Material>();
        foreach (var d in defs)
        {
            string path = $"{dir}/{d.name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.shaderKeywords = Array.Empty<string>();
            m.enableInstancing = true;
            ColorUtility.TryParseHtmlString("#" + d.hex, out var c);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", d.smooth);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_BaseMap", null);
            m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            if (d.emit > 0)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * d.emit);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            m.SetFloat("_Cull", d.twoSided ? 0 : 2);
            m.doubleSidedGI = d.twoSided;
            SetOpaque(m);
            EditorUtility.SetDirty(m);
            res[d.name] = m;
        }
        return res;
    }

    static void ConfigureSimpleFbx(string path, Dictionary<string, Material> mats, bool readable)
    {
        var imp = (ModelImporter)AssetImporter.GetAtPath(path);
        if (imp == null) throw new Exception("Missing " + path + " (run its Blender build script)");
        imp.globalScale = 1f;
        imp.useFileScale = true;
        imp.bakeAxisConversion = true;
        imp.importCameras = false;
        imp.importLights = false;
        imp.importVisibility = false;
        imp.animationType = ModelImporterAnimationType.None;
        imp.importAnimation = false;
        imp.addCollider = false;
        imp.isReadable = readable;
        imp.importNormals = ModelImporterNormals.Import;
        imp.importTangents = ModelImporterTangents.CalculateMikk;
        imp.meshCompression = ModelImporterMeshCompression.Off;
        imp.indexFormat = ModelImporterIndexFormat.UInt32;
        imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        foreach (var kv in mats)
            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        imp.SaveAndReimport();
    }

    // ================================================================== underwater world
    public class UwResult
    {
        public Transform root;
        public readonly Dictionary<string, Transform> markers = new Dictionary<string, Transform>();
        public Vector3 lat, fwd, origin;
        public Transform Marker(string n) => markers.TryGetValue(n, out var t) ? t : throw new Exception("Underwater marker missing: " + n);
        public Vector3 C(float x, float y, float z) => origin + lat * x + fwd * y + Vector3.up * z;
    }

    static UwResult BuildUnderwater(Transform island)
    {
        var mats = SimpleMats(UwDir + "/Materials", UwDefs);
        ConfigureSimpleFbx(UwFbx, mats, true);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(UwFbx);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Underwater World";
        // same frame as the island (both are built around the launch pool at the origin)
        go.transform.SetPositionAndRotation(island.position, island.rotation);
        go.transform.localScale = island.localScale;
        Physics.SyncTransforms();
        var res = new UwResult { root = go.transform };

        int colliders = 0, lights = 0, shafts = 0;
        var shaftMat = FxMat("M_Uw_LightShaft", null, true, new Color(0.55f, 0.9f, 0.8f, 0.10f));
        var beam = BeamMesh();
        foreach (var t in go.GetComponentsInChildren<Transform>(true).ToList())
        {
            var mf = t.GetComponent<MeshFilter>();
            if (mf)
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
                var r = t.GetComponent<MeshRenderer>();
                bool big = t.name.StartsWith("Seafloor") || t.name.StartsWith("Rocks") || t.name.StartsWith("NC_");
                r.shadowCastingMode = big ? ShadowCastingMode.Off : ShadowCastingMode.On;
                if (!t.name.StartsWith("NC_"))
                {
                    t.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                    colliders++;
                }
                continue;
            }
            if (t.name.StartsWith("SP_")) { res.markers[t.name] = t; continue; }
            if (t.name.StartsWith("LS_"))
            {
                // a soft shaft of sunlight falling into the shallows
                var g = new GameObject("Light Shaft");
                g.transform.SetParent(t, false);
                g.transform.rotation = Quaternion.LookRotation(Vector3.down + Vector3.right * 0.12f);
                float len = 34f + (shafts % 5) * 4f;
                g.transform.localScale = new Vector3(5f + shafts % 3, 5f + shafts % 3, len);
                g.AddComponent<MeshFilter>().sharedMesh = beam;
                var mr = g.AddComponent<MeshRenderer>();
                mr.sharedMaterial = shaftMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                shafts++;
                continue;
            }
            if (t.name.StartsWith("L_")) { if (MakeUwLight(t)) lights++; }
        }
        res.origin = res.Marker("SP_Axis_O").position;
        res.lat = (res.Marker("SP_Axis_X").position - res.origin) / 100f;
        res.fwd = (res.Marker("SP_Axis_Y").position - res.origin) / 100f;
        Debug.Log($"[Underwater] colliders {colliders}, lights {lights}, shafts {shafts}, markers {res.markers.Count}; lat {res.lat} fwd {res.fwd}");
        return res;
    }

    static bool MakeUwLight(Transform t)
    {
        Light L(Color c, float range, float intensity)
        {
            var l = t.gameObject.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
            return l;
        }
        string n = t.name;
        if (n.StartsWith("L_Red")) { var l = L(new Color(1f, 0.12f, 0.06f), 16f, 8f); if (n.EndsWith("_0") || n.EndsWith("_5")) l.gameObject.AddComponent<LightFlicker>(); }
        else if (n.StartsWith("L_Glow_Trench")) L(new Color(0.25f, 0.85f, 1f), 20f, 5f);
        else if (n.StartsWith("L_Glow")) L(new Color(0.3f, 0.9f, 1f), 20f, 6f);
        else if (n.StartsWith("L_Vent")) L(new Color(1f, 0.45f, 0.15f), 14f, 5f);
        else return false;
        return true;
    }

    static void SetupDepthZones(UwResult uw, GameObject sub, ThirdPersonDiverController player, float sea)
    {
        var dz = new GameObject("Depth Zones").AddComponent<DepthZones>();
        dz.origin = uw.origin; dz.lat = uw.lat; dz.fwd = uw.fwd; dz.surfaceY = sea;
        dz.player = player;
        dz.pilotSeat = sub.GetComponentsInChildren<Seat>(true).First(s => s.pilot);
        // where F10 / F11 / F12 put the sub: looking at the wreck, the station, down the trench
        Transform Spot(string marker, Vector3 lookAt, string name, float lift = 0f)
        {
            var m = uw.Marker(marker);
            var g = new GameObject(name).transform;
            g.SetParent(dz.transform, true);
            Vector3 flat = Vector3.ProjectOnPlane(lookAt - m.position, Vector3.up);
            g.SetPositionAndRotation(m.position + Vector3.up * lift, Quaternion.LookRotation(flat.sqrMagnitude > 0.01f ? flat : uw.fwd));
            return g;
        }
        dz.subSpots = new[]
        {
            Spot("SP_Wreck", uw.C(-70f, 410f, -110f), "Sub spot - Wreck (zone 2)"),
            Spot("SP_Station", uw.C(135f, 470f, -140f), "Sub spot - Station (zone 2/3 edge)", 16f),
            Spot("SP_Trench", uw.Marker("SP_Trench").position + uw.fwd * 50f, "Sub spot - Trench (zone 3)"),
        };
    }

    // ================================================================== weapons
    class WeaponModels
    {
        public Dictionary<string, GameObject> src;
        public Transform templates;
        public GameObject spear, spearLong, torpedo;
    }

    static GameObject ModelCopy(GameObject src, string name, Transform parent, float scale)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        var vis = new GameObject("Model");
        vis.transform.SetParent(g.transform, false);
        vis.transform.localRotation = src.transform.localRotation;
        vis.transform.localScale = src.transform.localScale;
        vis.AddComponent<MeshFilter>().sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
        var mr = vis.AddComponent<MeshRenderer>();
        mr.sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials;
        g.transform.localScale = Vector3.one * scale;
        return g;
    }

    static WeaponModels LoadWeaponModels()
    {
        var mats = SimpleMats(WpnDir + "/Materials", WpnDefs);
        ConfigureSimpleFbx(WpnFbx, mats, false);
        var all = AssetDatabase.LoadAllAssetsAtPath(WpnFbx).OfType<GameObject>().Where(g => g.GetComponent<MeshFilter>()).ToDictionary(g => g.name, g => g);
        var wm = new WeaponModels { src = all };
        wm.templates = new GameObject("Projectile Templates").transform;
        wm.spear = ModelCopy(all["P_Spear"], "Spear", wm.templates, WeaponScale);
        wm.spearLong = ModelCopy(all["P_SpearLong"], "Spear (reel)", wm.templates, WeaponScale);
        wm.torpedo = ModelCopy(all["P_Torpedo"], "Torpedo", wm.templates, WeaponScale);
        wm.templates.gameObject.SetActive(false);
        return wm;
    }

    static readonly Dictionary<WeaponType, (string mesh, Vector3 muzzle, Vector3 off, Vector3 spear)> WeaponPoints = new Dictionary<WeaponType, (string, Vector3, Vector3, Vector3)>
    {
        { WeaponType.HarpoonRifle, ("W_HarpoonRifle", new Vector3(0, 0.06f, 0.66f), new Vector3(0, -0.04f, 0.3f), new Vector3(0, 0.06f, 0.97f)) },
        { WeaponType.PulsePistol, ("W_PulsePistol", new Vector3(0, 0.065f, 0.23f), Vector3.zero, Vector3.zero) },
        { WeaponType.DiveKnife, ("W_DiveKnife", new Vector3(0, 0, 0.27f), Vector3.zero, Vector3.zero) },
        { WeaponType.PulseShotgun, ("W_PulseShotgun", new Vector3(0, 0.055f, 0.71f), new Vector3(0, -0.04f, 0.36f), Vector3.zero) },
        { WeaponType.ReelHarpoon, ("W_ReelHarpoon", new Vector3(0, 0.045f, 1.0f), new Vector3(0, -0.01f, 0.46f), new Vector3(0, 0.045f, 1.02f)) },
        { WeaponType.TorpedoLauncher, ("W_TorpedoLauncher", new Vector3(0, 0.12f, 0.82f), new Vector3(0, -0.03f, 0.32f), Vector3.zero) },
        { WeaponType.ShockGrenade, ("W_ShockGrenade", Vector3.zero, Vector3.zero, Vector3.zero) },
        { WeaponType.SonarGrenade, ("W_SonarGrenade", Vector3.zero, Vector3.zero, Vector3.zero) },
        { WeaponType.SeaMine, ("W_SeaMine", Vector3.zero, Vector3.zero, Vector3.zero) },
    };

    static Weapon MakeWeapon(WeaponModels wm, WeaponType type, Transform parent, Vector3 pos, Quaternion rot, Openable gate)
    {
        var pts = WeaponPoints[type];
        var g = ModelCopy(wm.src[pts.mesh], "Weapon - " + type, parent, WeaponScale);
        g.transform.SetPositionAndRotation(pos, rot);
        var w = g.AddComponent<Weapon>();
        w.type = type;
        w.ApplyDefaults();
        w.muzzleLocal = pts.muzzle;
        w.offHandLocal = pts.off;
                w.gate = gate;
        ((Interactable)w).range = 1.9f;
        if (type == WeaponType.HarpoonRifle || type == WeaponType.ReelHarpoon)
        {
            var tmpl = type == WeaponType.HarpoonRifle ? wm.spear : wm.spearLong;
            var loaded = Object.Instantiate(tmpl, g.transform, false);
            loaded.name = "Loaded Spear";
            loaded.SetActive(true);
            loaded.transform.localPosition = pts.spear;
            loaded.transform.localRotation = Quaternion.identity;
            loaded.transform.localScale = Vector3.one;
            w.loaded = loaded.transform;
            w.projectileModel = tmpl;
        }
        if (type == WeaponType.TorpedoLauncher) w.projectileModel = wm.torpedo;
        g.AddComponent<WeaponHome>().Remember();
        return w;
    }

    static AmmoCrate MakeAmmoCrate(WeaponModels wm, Transform parent, Vector3 pos, Quaternion rot, string name)
    {
        var g = ModelCopy(wm.src["W_AmmoCrate"], name, parent, 1f);
        g.transform.SetPositionAndRotation(pos, rot);
        var c = g.AddComponent<AmmoCrate>();
        c.range = 1.8f;
        var mr = g.GetComponentInChildren<MeshRenderer>();
        var col = g.AddComponent<BoxCollider>();
        col.center = new Vector3(0, 0.18f, 0); col.size = new Vector3(0.67f, 0.36f, 0.47f);
        return c;
    }

    /// <summary>
    /// The weapon cage in the submarine's storage room: long guns upright on a rack board along the hull side,
    /// the small things and an ammo crate on a bench in front. Replaces the old placeholder "Weapons" mesh.
    /// </summary>
    static List<Weapon> FillWeaponCage(GameObject sub, WeaponModels wm)
    {
        var T = sub.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
        if (T.TryGetValue("Weapons", out var placeholder)) placeholder.gameObject.SetActive(false);
        var gate = T["Weapon_Cage_Door"].GetComponent<Openable>();
        // the sub's Blender frame (as in Verify): x across (cage on +x: bars at 1.25, hull at 3.0), y along (-4.45..-2.65), z up (floor 0.6)
        Vector3 hatch = sub.transform.InverseTransformPoint(T["SP_Hatch_Interact"].position);
        Vector3 gangA = sub.transform.InverseTransformPoint(T["SP_GangwayAttach"].position);
        float sy = Mathf.Sign(hatch.z), sx = Mathf.Sign(gangA.x);
        Vector3 BL(float x, float y, float z) => sub.transform.TransformPoint(new Vector3(sx * x, z, sy * y));
        Vector3 inward = sub.transform.TransformDirection(new Vector3(-sx, 0, 0));
        Vector3 fwd = sub.transform.TransformDirection(new Vector3(0, 0, sy));
        const float length = 1.8f;
        Vector3 At(float s, float a, float h) => BL(1.25f + s, -3.55f + a, 0.65f + h);

        var steel = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Sub_HullDark.mat");
        var metal = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Sub_Metal.mat");
        var rack = new GameObject("Weapon Rack").transform;
        rack.SetParent(sub.transform, true);
        Quaternion face = Quaternion.LookRotation(inward);
        Block("Rack_Board", rack, At(1.02f, 0f, 1.1f), face, new Vector3(length - 0.16f, 1.9f, 0.04f), steel, true, false);
        Block("Rack_Bench", rack, At(0.4f, 0f, 0.35f), face, new Vector3(length - 0.16f, 0.7f, 0.42f), steel, true, false);
        Block("Rack_BenchTop", rack, At(0.4f, 0f, 0.71f), face, new Vector3(length - 0.12f, 0.03f, 0.46f), metal, true, false);
        foreach (float h in new[] { 0.4f, 1.55f })
            Block("Rack_Strap", rack, At(0.99f, 0f, h), face, new Vector3(length - 0.2f, 0.05f, 0.03f), metal, false, false);

        var list = new List<Weapon>();
        // long guns upright, barrel up, scope / top facing the door
        var longs = new[] { WeaponType.HarpoonRifle, WeaponType.ReelHarpoon, WeaponType.PulseShotgun, WeaponType.TorpedoLauncher };
        for (int i = 0; i < longs.Length; i++)
        {
            float a = Mathf.Lerp(-length / 2 + 0.3f, length / 2 - 0.3f, i / (float)(longs.Length - 1));
            var w = MakeWeapon(wm, longs[i], rack, At(0.82f, a, 0.78f), Quaternion.LookRotation(Vector3.up, inward), gate);
            list.Add(w);
        }
        float top = 0.725f;
        // the small things on the bench: lying on their side, barrel along the boat
        list.Add(MakeWeapon(wm, WeaponType.PulsePistol, rack, At(0.4f, 0.02f, top + 0.045f), Quaternion.LookRotation(fwd, inward), gate));
        list.Add(MakeWeapon(wm, WeaponType.DiveKnife, rack, At(0.32f, 0.3f, top + 0.03f), Quaternion.LookRotation(fwd, inward), gate));
        list.Add(MakeWeapon(wm, WeaponType.ShockGrenade, rack, At(0.48f, 0.52f, top + 0.09f), Quaternion.LookRotation(inward), gate));
        list.Add(MakeWeapon(wm, WeaponType.SonarGrenade, rack, At(0.3f, 0.52f, top + 0.09f), Quaternion.LookRotation(inward), gate));
        list.Add(MakeWeapon(wm, WeaponType.SeaMine, rack, At(0.4f, 0.76f, top + 0.14f), Quaternion.LookRotation(inward), gate));
        MakeAmmoCrate(wm, rack, At(0.4f, -0.5f, top), Quaternion.LookRotation(inward), "Ammo Crate (sub)").gate = gate;
        // "Take all weapons": a sign on the rack board above the guns
        var allFocus = new GameObject("Take All Focus").transform;
        allFocus.SetParent(rack, true);
        allFocus.position = At(0.95f, 0f, 2.0f);
        var takeAll = rack.gameObject.AddComponent<WeaponRack>();
        takeAll.gate = gate; takeAll.weapons = list.ToArray(); takeAll.focus = allFocus; takeAll.range = 2.3f;
        foreach (var t in rack.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = sub.layer;
        return list;
    }

    /// <summary>An ammo crate (and a spare harpoon rifle) next to the tool table at the gear tent.</summary>
    static void GearTentArmoury(WeaponModels wm, Transform env, Transform toolTable)
    {
        var b = toolTable.GetComponent<Renderer>().bounds;
        bool alongX = b.size.x >= b.size.z;
        Vector3 axis = alongX ? Vector3.right : Vector3.forward;
        Vector3 p = b.center + axis * (b.extents[alongX ? 0 : 2] + 0.55f) + Vector3.up * 2f;
        if (Physics.Raycast(p, Vector3.down, out var hit, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore)) p = hit.point;
        MakeAmmoCrate(wm, env, p, Quaternion.LookRotation(Vector3.Cross(Vector3.up, axis)), "Ammo Crate (gear tent)");
    }

    /// <summary>Practice targets anchored in the shallows either side of the pool exit (zone 1). Not monsters.</summary>
    static List<PracticeTarget> PlacePracticeTargets(UwResult uw)
    {
        var mats = SimpleMats(WpnDir + "/Materials", WpnDefs);
        var root = new GameObject("Practice Targets").transform;
        var list = new List<PracticeTarget>();
        var spots = new[] { (-32f, 55f, -9f), (34f, 66f, -11f), (-42f, 104f, -13f), (44f, 118f, -10f), (-30f, 150f, -14f), (32f, 172f, -12f) };
        int k = 0;
        foreach (var (x, y, z) in spots)
        {
            Vector3 top = uw.C(x, y, z);
            float floorY = top.y - 15f;
            if (Physics.Raycast(top, Vector3.down, out var hit, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore)) floorY = hit.point.y;
            var t = new GameObject($"Practice Target {++k}").transform;
            t.SetParent(root, true);
            t.position = new Vector3(top.x, floorY, top.z);
            // face the lane out of the pool
            Vector3 toLane = Vector3.ProjectOnPlane(uw.C(0f, y + 10f, z) - top, Vector3.up);
            t.rotation = Quaternion.LookRotation(toLane.normalized);
            var body = new GameObject("Body").transform;
            body.SetParent(t, false);
            body.localPosition = Vector3.up * (top.y - floorY);
            GameObject Prim(PrimitiveType pt, string n, Transform parent, Vector3 lp, Quaternion lr, Vector3 ls, Material m, bool col)
            {
                var g = GameObject.CreatePrimitive(pt);
                g.name = n;
                g.transform.SetParent(parent, false);
                g.transform.localPosition = lp; g.transform.localRotation = lr; g.transform.localScale = ls;
                g.GetComponent<Renderer>().sharedMaterial = m;
                if (!col) Object.DestroyImmediate(g.GetComponent<Collider>());
                return g;
            }
            float len = top.y - floorY;
            Prim(PrimitiveType.Cylinder, "Anchor Line", t, Vector3.up * len / 2, Quaternion.identity, new Vector3(0.05f, len / 2, 0.05f), mats["M_Wpn_Dark"], false);
            Prim(PrimitiveType.Cylinder, "Anchor Block", t, Vector3.up * 0.25f, Quaternion.identity, new Vector3(0.9f, 0.25f, 0.9f), mats["M_Wpn_Dark"], false);
            Prim(PrimitiveType.Sphere, "Float", body, Vector3.up * 1.55f, Quaternion.identity, Vector3.one * 0.7f, mats["M_Wpn_Yellow"], true);
            var disc = Prim(PrimitiveType.Cylinder, "Target Disc", body, Vector3.up * 0.7f, Quaternion.Euler(90, 0, 0), new Vector3(1.6f, 0.06f, 1.6f), mats["M_Wpn_TargetWhite"], true);
            Object.DestroyImmediate(disc.GetComponent<Collider>());
            var bc = disc.AddComponent<BoxCollider>(); bc.size = new Vector3(1f, 2f, 1f);
            Prim(PrimitiveType.Cylinder, "Ring", body, Vector3.up * 0.7f + Vector3.forward * 0.035f, Quaternion.Euler(90, 0, 0), new Vector3(1.15f, 0.04f, 1.15f), mats["M_Wpn_TargetRed"], false);
            Prim(PrimitiveType.Cylinder, "Ring2", body, Vector3.up * 0.7f + Vector3.forward * 0.05f, Quaternion.Euler(90, 0, 0), new Vector3(0.7f, 0.04f, 0.7f), mats["M_Wpn_TargetWhite"], false);
            Prim(PrimitiveType.Cylinder, "Bull", body, Vector3.up * 0.7f + Vector3.forward * 0.065f, Quaternion.Euler(90, 0, 0), new Vector3(0.3f, 0.04f, 0.3f), mats["M_Wpn_TargetRed"], false);
            Prim(PrimitiveType.Cylinder, "Back", body, Vector3.up * 0.7f - Vector3.forward * 0.035f, Quaternion.Euler(90, 0, 0), new Vector3(1.62f, 0.03f, 1.62f), mats["M_Wpn_Yellow"], false);
            Prim(PrimitiveType.Cylinder, "Stem", body, Vector3.up * 0.6f, Quaternion.identity, new Vector3(0.06f, 0.6f, 0.06f), mats["M_Wpn_Dark"], false);
            var tg = t.gameObject.AddComponent<Targetable>();
            tg.centre = Vector3.up * (len + 0.7f);
            tg.label = "Practice target";
            var pt2 = t.gameObject.AddComponent<PracticeTarget>();
            pt2.body = body; pt2.face = disc.GetComponent<Renderer>();
            list.Add(pt2);
        }
        return list;
    }
}

public static partial class SubmarineSetup
{
    static void VerifyWorld()
    {
        int problems = 0;
        var dz = Object.FindFirstObjectByType<DepthZones>();
        DepthZones.Main = dz;
        var subRoot = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).First(t => t.name == "Submarine" && t.parent == null);
        var sc = subRoot.GetComponent<SubmarineController>();
        Vector3 home = subRoot.position; Quaternion homeRot = subRoot.rotation;
        var uwRoot = GameObject.Find("Underwater World").transform;
        Transform M(string n) => uwRoot.GetComponentsInChildren<Transform>(true).First(t => t.name == n);

        void Zone(string label, Vector3 p, int want)
        {
            int z = DepthZones.ZoneAt(p);
            var look = DepthZones.LookAt(p);
            Debug.Log($"[VerifyWorld] {label}: zone {z} (danger {DepthZones.DangerAt(p):F2}, gloom {DepthZones.GloomAt(p):F2}, fog density {look.fogDensity:F3}, ambient {look.ambient:F2}) depth {dz.surfaceY - p.y:F0} m");
            if (want > 0 && z != want) { Debug.LogWarning($"[VerifyWorld] {label}: expected zone {want}"); problems++; }
        }
        Zone("pool exit at 13 m", dz.origin + dz.fwd * 40f + Vector3.up * (dz.surfaceY - 13f), 1);
        Zone("shallows", M("SP_Shallows").position, 1);
        Zone("wreck", M("SP_Wreck").position, 2);
        Zone("station", M("SP_Station").position, 0);
        Zone("trench", M("SP_Trench").position, 3);

        // the sub fits at each test spot (F10-F12) without being inside the rock
        foreach (var spot in dz.subSpots)
        {
            subRoot.SetPositionAndRotation(spot.position, Quaternion.Euler(0, spot.eulerAngles.y, 0));
            Physics.SyncTransforms();
            if (sc.TestOverlap(out var ov)) { Debug.LogWarning($"[VerifyWorld] sub at {spot.name} overlaps {PathOf(ov.transform)}"); problems++; }
            else
            {
                string ahead = sc.TestSweep(subRoot.forward, 60f, out var sh) ? $"{sh.collider.name} after {sh.distance:F0} m" : "clear 60 m";
                string below = sc.TestSweep(Vector3.down, 200f, out var sd) ? $"{sd.collider.name} {sd.distance:F0} m below" : "nothing within 200 m below";
                Debug.Log($"[VerifyWorld] sub at {spot.name}: fits; ahead {ahead}; {below}");
            }
        }
        subRoot.SetPositionAndRotation(home, homeRot);
        Physics.SyncTransforms();

        // weapons: all present, the cage ones reachable from the storage room floor (door open)
        var weapons = Object.FindObjectsByType<Weapon>(FindObjectsSortMode.None);
        Debug.Log($"[VerifyWorld] weapons {weapons.Length}: " + string.Join(", ", weapons.Select(w => w.displayName)));
        if (weapons.Length < 9) problems++;
        var cc = Object.FindFirstObjectByType<CharacterController>();
        var T = subRoot.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
        var bars = T["Weapon_Cage_Door"].GetComponent<Renderer>().bounds.center;
        Vector3 inward = (Vector3.ProjectOnPlane(subRoot.position - bars, subRoot.forward)); inward.y = 0; inward.Normalize();
        float floorY = T["Weapon_Cage_Frame"].GetComponent<Renderer>().bounds.min.y + 0.05f;
        Vector3 stand = new Vector3(bars.x, floorY, bars.z) + inward * 0.45f;
        Vector3 eye = stand + Vector3.up * (cc.height * 0.7f);
        foreach (var w in weapons)
        {
            if (!w.transform.IsChildOf(subRoot)) continue;
            float d = (w.FocusPoint - eye).magnitude, reach = ((Interactable)w).range;
            bool ok = d <= reach;
            Debug.Log($"[VerifyWorld] cage {w.displayName}: {d:F2} m from the player's eye at the cage door (reach {reach:F1}){(ok ? "" : "  OUT OF REACH")}");
            if (!ok) problems++;
            if ((w.mode == FireMode.Projectile || w.mode == FireMode.Reel) && !w.projectileModel) { Debug.LogWarning($"[VerifyWorld] {w.displayName} has no projectile"); problems++; }
        }
        var targets = Object.FindObjectsByType<PracticeTarget>(FindObjectsSortMode.None);
        foreach (var t in targets)
            Debug.Log($"[VerifyWorld] {t.name}: depth {dz.surfaceY - t.body.position.y:F1} m, zone {DepthZones.ZoneAt(t.body.position)}, line {t.body.localPosition.y:F1} m");
        Debug.Log($"[VerifyWorld] ammo crates {Object.FindObjectsByType<AmmoCrate>(FindObjectsSortMode.None).Length}, practice targets {targets.Length}. World problems: {problems}");
    }
}
