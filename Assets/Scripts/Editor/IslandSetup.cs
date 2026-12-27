using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IntoTheAbyss.Submarine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// The home island (Assets/Art/Island/Island.fbx, built by ArtSource/Island/build_island.py): materials, colliders,
/// lights and marker points. Called by <see cref="SubmarineSetup"/> when it builds the SubmarineTest scene.
/// Writes only under Assets/Art/Island.
/// </summary>
public static class IslandSetup
{
    const string Dir = "Assets/Art/Island";
    const string Fbx = Dir + "/Island.fbx";
    const string MatDir = Dir + "/Materials";
    const string TexDir = Dir + "/Textures";

    public class Result
    {
        public Transform root;
        public readonly Dictionary<string, Transform> markers = new Dictionary<string, Transform>();
        public Transform toolTable;
        public Transform Marker(string n) => markers.TryGetValue(n, out var t) ? t : throw new Exception("Island marker missing: " + n);
    }

    // name, colour, smoothness, emission
    static readonly (string name, string hex, float smooth, float emit)[] Defs =
    {
        ("M_Isl_Paving", "FFFFFF", 0.12f, 0), ("M_Isl_Concrete", "9A9C9E", 0.1f, 0), ("M_Isl_ConcreteDark", "5E6268", 0.12f, 0),
        ("M_Isl_Rock", "6A6875", 0.08f, 0), ("M_Isl_RockDark", "4C4A55", 0.08f, 0), ("M_Isl_Grass", "5E9B3A", 0.05f, 0),
        ("M_Isl_GrassDark", "4A852E", 0.05f, 0), ("M_Isl_Pine", "2E6E37", 0.05f, 0), ("M_Isl_PineDark", "22562B", 0.05f, 0),
        ("M_Isl_Bark", "6B4A2E", 0.05f, 0), ("M_Isl_Yellow", "E3A91F", 0.35f, 0), ("M_Isl_Metal", "3B4048", 0.35f, 0),
        ("M_Isl_MetalLight", "9EA4AB", 0.4f, 0), ("M_Isl_Wall", "C8C3B6", 0.1f, 0), ("M_Isl_Roof", "727985", 0.25f, 0),
        ("M_Isl_Emblem", "3A3F48", 0.1f, 0), ("M_Isl_Red", "C7372C", 0.3f, 0), ("M_Isl_White", "EDEBE3", 0.2f, 0),
        ("M_Isl_Fabric", "4C525B", 0.05f, 0), ("M_Isl_Wood", "8C6641", 0.1f, 0), ("M_Isl_Suit", "25282E", 0.3f, 0),
        ("M_Isl_Seabed", "6F6A55", 0.05f, 0), ("M_Isl_Black", "1C1D20", 0.2f, 0),
        ("M_Isl_Lamp", "FFD27A", 0.5f, 5f), ("M_Isl_Window", "FFC45E", 0.5f, 2.5f), ("M_Isl_RedLight", "FF3524", 0.5f, 6f),
        ("M_Isl_Lantern", "FFE9A8", 0.5f, 5f),
    };

    static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }

    static Dictionary<string, Material> CreateMaterials(Material hazard)
    {
        Directory.CreateDirectory(MatDir);
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var paving = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/T_Isl_Paving_A.png");
        var result = new Dictionary<string, Material>();
        foreach (var d in Defs)
        {
            string path = $"{MatDir}/{d.name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.shaderKeywords = Array.Empty<string>();
            m.enableInstancing = true;
            m.SetColor("_BaseColor", Hex(d.hex));
            m.SetFloat("_Smoothness", d.smooth);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_BaseMap", null);
            m.SetTextureScale("_BaseMap", Vector2.one);
            m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            if (d.name == "M_Isl_Paving" && paving)
            {
                m.SetTexture("_BaseMap", paving);
                m.SetColor("_BaseColor", new Color(0.66f, 0.67f, 0.69f));
                m.SetTextureScale("_BaseMap", Vector2.one / 8f);        // the texture covers 8 x 8 m
            }
            if (d.emit > 0)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Hex(d.hex) * d.emit);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            m.SetFloat("_Surface", 0);
            m.SetOverrideTag("RenderType", "Opaque");
            m.renderQueue = (int)RenderQueue.Geometry;
            EditorUtility.SetDirty(m);
            result[d.name] = m;
        }
        if (hazard) result["M_Sub_Hazard"] = hazard;
        return result;
    }

    static void ConfigureModel(Dictionary<string, Material> mats)
    {
        var imp = (ModelImporter)AssetImporter.GetAtPath(Fbx);
        if (imp == null) throw new Exception("Missing " + Fbx + " (run ArtSource/Island/build_island.py in Blender)");
        imp.globalScale = 1f;
        imp.useFileScale = true;
        imp.bakeAxisConversion = true;
        imp.importCameras = false;
        imp.importLights = false;
        imp.importVisibility = false;
        imp.animationType = ModelImporterAnimationType.None;
        imp.importAnimation = false;
        imp.addCollider = false;
        imp.isReadable = true;                      // mesh colliders
        imp.importNormals = ModelImporterNormals.Import;
        imp.importTangents = ModelImporterTangents.CalculateMikk;
        imp.meshCompression = ModelImporterMeshCompression.Off;
        imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        foreach (var kv in mats)
            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        imp.SaveAndReimport();
    }

    /// <summary>
    /// Place the island so that its launch pool holds the submarine at the origin: island +X (canonical) on the
    /// side the sub's gangway faces (<paramref name="lat"/>), island +Y (out to sea) along the sub's bow (<paramref name="fwd"/>).
    /// </summary>
    public static Result Build(Vector3 fwd, Vector3 lat, Material hazard)
    {
        var mats = CreateMaterials(hazard);
        ConfigureModel(mats);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Island";
        var res = new Result { root = go.transform };

        // work out how the canonical axes came through the import, then orient the island to the boat
        Transform Find(string n) => go.GetComponentsInChildren<Transform>(true).First(t => t.name == n);
        Vector3 edge = Find("SP_Pool_Edge_E").position;        // canonical (+5.9, 0, deck)
        Vector3 back = Find("SP_Stairs_Top").position;         // canonical (y -38.5)
        Vector3 cx = Mathf.Abs(edge.x) > Mathf.Abs(edge.z) ? Vector3.right * Mathf.Sign(edge.x) : Vector3.forward * Mathf.Sign(edge.z);
        Vector3 cy = Mathf.Abs(back.z) > Mathf.Abs(back.x) ? Vector3.forward * -Mathf.Sign(back.z) : Vector3.right * -Mathf.Sign(back.x);
        // matrix that maps the imported canonical axes onto lat / fwd
        var from = new Matrix4x4(cx, Vector3.up, cy, new Vector4(0, 0, 0, 1));
        var to = new Matrix4x4(lat, Vector3.up, fwd, new Vector4(0, 0, 0, 1));
        var m = to * from.inverse;
        Vector3 ax = m.GetColumn(0), az = m.GetColumn(2);
        go.transform.rotation = Quaternion.LookRotation(az, Vector3.up);
        float mirror = Mathf.Sign(Vector3.Dot(Vector3.Cross(Vector3.up, az), ax));
        go.transform.localScale = new Vector3(mirror, 1, 1);
        Physics.SyncTransforms();
        Debug.Log($"[Island] canonical X -> {cx}, Y -> {cy}; placed with yaw {go.transform.eulerAngles.y:F0} mirror {mirror}. " +
                  $"pool edge now {Find("SP_Pool_Edge_E").position}, stairs top {Find("SP_Stairs_Top").position}");

        int colliders = 0, lights = 0;
        foreach (var t in go.GetComponentsInChildren<Transform>(true).ToList())
        {
            var mf = t.GetComponent<MeshFilter>();
            if (mf)
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                var r = t.GetComponent<MeshRenderer>();
                if (t.name == "Seabed" || t.name == "Seabed_Rocks") r.shadowCastingMode = ShadowCastingMode.Off;
                if (!t.name.StartsWith("NC_"))
                {
                    t.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                    colliders++;
                }
                else r.shadowCastingMode = t.name.Contains("Lights") || t.name.Contains("Lamps") ? ShadowCastingMode.Off : r.shadowCastingMode;
                if (t.name == "Tool_Table") res.toolTable = t;
                continue;
            }
            if (t.name.StartsWith("SP_")) { res.markers[t.name] = t; continue; }
            if (t.name.StartsWith("L_")) { if (MakeLight(t)) lights++; }
        }
        Debug.Log($"[Island] colliders {colliders}, lights {lights}, markers {res.markers.Count}");
        return res;
    }

    static bool MakeLight(Transform t)
    {
        Light L(LightType type, Color c, float range, float intensity)
        {
            var l = t.gameObject.AddComponent<Light>();
            l.type = type; l.color = c; l.range = range; l.intensity = intensity;
            l.shadows = LightShadows.None;
            return l;
        }
        string n = t.name;
        if (n.StartsWith("L_Lamp_Post")) { var l = L(LightType.Point, new Color(1f, 0.78f, 0.5f), 13f, 9f); if (n.EndsWith("_0") || n.EndsWith("_3")) l.shadows = LightShadows.Soft; }
        else if (n.StartsWith("L_Lamp")) L(LightType.Point, new Color(1f, 0.8f, 0.55f), 9f, 6f);
        else if (n.StartsWith("L_Inner")) L(LightType.Point, new Color(1f, 0.86f, 0.66f), 12f, 7f);
        else if (n.StartsWith("L_Window")) L(LightType.Point, new Color(1f, 0.75f, 0.4f), 5f, 2.5f);
        else if (n.StartsWith("L_Red")) L(LightType.Point, new Color(1f, 0.15f, 0.08f), 6f, 3f);
        else if (n.StartsWith("L_Green")) L(LightType.Point, new Color(0.3f, 1f, 0.4f), 6f, 3f);
        else if (n.StartsWith("L_Beacon"))
        {
            // the lighthouse lamp: a glow plus a slow sweeping beam
            L(LightType.Point, new Color(1f, 0.88f, 0.6f), 14f, 8f);
            var pivot = new GameObject("Beacon_Sweep").transform;
            pivot.SetParent(t, false);
            pivot.rotation = Quaternion.identity;
            var spin = pivot.gameObject.AddComponent<Spinner>();
            spin.localAxis = Vector3.up; spin.degreesPerSecond = 36f;
            foreach (float yaw in new[] { 0f, 180f })
            {
                var b = new GameObject("Beam").AddComponent<Light>();
                b.transform.SetParent(pivot, false);
                b.transform.localRotation = Quaternion.Euler(4f, yaw, 0f);
                b.type = LightType.Spot; b.spotAngle = 14f; b.innerSpotAngle = 4f; b.range = 220f; b.intensity = 900f;
                b.color = new Color(1f, 0.9f, 0.65f); b.shadows = LightShadows.None;
            }
        }
        else return false;
        return true;
    }
}
