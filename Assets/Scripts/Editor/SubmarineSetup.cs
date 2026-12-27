using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IntoTheAbyss.Player;
using IntoTheAbyss.Submarine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

/// <summary>
/// Imports Assets/Art/Submarine/Submarine.fbx (built by ArtSource/Submarine/build_submarine.py) and sets up
/// textures, URP materials, colliders, lights, interactive parts, the Submarine prefab, a PlayerDiver prefab
/// (the existing Diver with a third-person controller) and the SubmarineTest scene.
/// Menu: Into The Abyss/Setup Submarine.  Batch: -executeMethod SubmarineSetup.RunBatch (Unity closed).
/// Also: the hand tools (Tools/SubTools.fbx), the home island with the launch pool (IslandSetup, Assets/Art/Island),
/// damage points, seats and the FX library. Built by ArtSource/Submarine/build_props.py and make_fx_textures.py.
/// Nothing outside Assets/Art/Submarine, Assets/Art/Island, Assets/Prefabs/Player and Assets/Scenes/SubmarineTest.unity is written.
/// </summary>
public static partial class SubmarineSetup
{
    const string Root = "Assets/Art/Submarine";
    const string Fbx = Root + "/Submarine.fbx";
    const string MatDir = Root + "/Materials";
    const string TexDir = Root + "/Textures";
    const string EnvDir = Root + "/TestScene";
    const string PrefabPath = Root + "/Submarine.prefab";
    const string PlayerDir = "Assets/Prefabs/Player";
    const string PlayerPrefabPath = PlayerDir + "/PlayerDiver.prefab";
    const string DiverPrefab = "Assets/Art/Characters/Diver/Diver.prefab";
    const string DiverFbx = "Assets/Art/Characters/Diver/Diver.fbx";
    const string ScenePath = "Assets/Scenes/SubmarineTest.unity";
    const string ToolsFbx = Root + "/Tools/SubTools.fbx";
    const string FxLibPath = Root + "/FX/SubFXLibrary.asset";

    [MenuItem("Into The Abyss/Setup Submarine")]
    public static void Setup()
    {
        ConfigureTextures();
        var mats = CreateMaterials();
        ConfigureModel(mats);
        var lib = CreateFxLibrary(mats);
        ConfigureExtraModel(ToolsFbx, mats, false);
        var sub = CreateSubmarinePrefab(lib, mats);
        var player = CreatePlayerPrefab(lib);
        CreateTestScene(sub, player, lib);
        AssetDatabase.SaveAssets();
        Debug.Log("[SubSetup] Done.");
    }

    public static void RunBatch()
    {
        try
        {
            Setup();
            Verify();
            VerifyWorld();
            VerifyMonsters();
            RenderPreviews();
        }
        catch (Exception e)
        {
            Debug.LogError("[SubSetup] FAILED " + e);
            EditorApplication.Exit(1);
        }
    }

    // ================================================================== textures
    static void ConfigureTextures()
    {
        foreach (var path in Directory.GetFiles(TexDir, "*.png").Select(p => p.Replace('\\', '/')))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) continue;
            string n = Path.GetFileNameWithoutExtension(path);
            ti.textureType = n.EndsWith("_N") ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !(n.EndsWith("_N") || n.EndsWith("_M"));
            bool clamp = n.Contains("Screen") || n.StartsWith("T_FX_") || n.Contains("Crack");
            ti.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            if (n.StartsWith("T_FX_") || n.Contains("Crack_A")) ti.alphaIsTransparency = true;
            ti.anisoLevel = 4;
            ti.mipmapEnabled = true;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }
    }

    static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{name}.png");

    // ================================================================== materials
    enum Kind { Opaque, Glass, Emissive, Screen, Trigger }

    struct MatDef
    {
        public string name, hex, tex; public float smooth, metal, tile, emission; public Kind kind; public Color tint;
        public MatDef(string name, string hex, float smooth, float metal, string tex, float tile, Kind kind = Kind.Opaque, float emission = 0, Color? tint = null)
        { this.name = name; this.hex = hex; this.smooth = smooth; this.metal = metal; this.tex = tex; this.tile = tile; this.kind = kind; this.emission = emission; this.tint = tint ?? Color.white; }
    }

    static readonly MatDef[] Defs =
    {
        new MatDef("M_Sub_Hull",        "3F4529", 1.0f, 1.0f, "Hull",      2.0f),
        new MatDef("M_Sub_HullDark",    "2B2D2A", 1.0f, 1.0f, "DarkMetal", 1.0f, tint: new Color(0.85f, 0.85f, 0.85f)),
        new MatDef("M_Sub_Interior",    "7E8A78", 1.0f, 1.0f, "Interior",  2.0f),
        new MatDef("M_Sub_Floor",       "4A4C48", 1.0f, 1.0f, "Floor",     1.0f),
        new MatDef("M_Sub_Metal",       "6E716C", 1.0f, 1.0f, "DarkMetal", 1.0f, tint: new Color(1.9f, 1.95f, 1.85f)),
        new MatDef("M_Sub_Glass",       "18262C", 0.96f, 0.0f, null,       1.0f, Kind.Glass),
        new MatDef("M_Sub_Rubber",      "151513", 0.15f, 0.0f, "Rubber",   0.5f),
        new MatDef("M_Sub_Fabric",      "3E4636", 0.08f, 0.0f, "Fabric",   0.5f),
        new MatDef("M_Sub_Crate",       "3B4127", 0.3f, 0.0f, "Crate",     1.0f),
        new MatDef("M_Sub_Hazard",      "C9A018", 0.35f, 0.2f, "Hazard",   0.5f),
        new MatDef("M_Sub_PaintRed",    "7A1712", 0.5f, 0.2f, null,        1.0f),
        new MatDef("M_Sub_PaintYellow", "B08A14", 0.5f, 0.2f, null,        1.0f),
        new MatDef("M_Sub_Appliance",   "A9ABA3", 0.6f, 0.1f, null,        1.0f),
        new MatDef("M_Sub_Steel",       "A0A39F", 0.75f, 0.95f, null,      1.0f),
        new MatDef("M_Sub_Copper",      "8A5A32", 0.6f, 0.9f, null,        1.0f),
        new MatDef("M_Sub_Gauge",       "D8D4C4", 0.6f, 0.0f, null,        1.0f, Kind.Emissive, 0.25f),
        new MatDef("M_Sub_LightWarm",   "FFD9A0", 0.6f, 0.0f, null,        1.0f, Kind.Emissive, 4f),
        new MatDef("M_Sub_LightCool",   "CFE6FF", 0.6f, 0.0f, null,        1.0f, Kind.Emissive, 4f),
        new MatDef("M_Sub_LightRed",    "FF2A1A", 0.6f, 0.0f, null,        1.0f, Kind.Emissive, 4f),
        new MatDef("M_Sub_LightGreen",  "2AFF5A", 0.6f, 0.0f, null,        1.0f, Kind.Emissive, 4f),
        new MatDef("M_Sub_LightAmber",  "FF8A1A", 0.6f, 0.0f, null,        1.0f, Kind.Emissive, 6f),
        new MatDef("M_Sub_Trigger",     "FF00FF", 0f, 0f, null,            1.0f, Kind.Trigger),
        new MatDef("M_Sub_Screen_Depth",  "FFFFFF", 0.85f, 0f, "Screen_Depth",  1f, Kind.Screen, 1.6f),
        new MatDef("M_Sub_Screen_Oxygen", "FFFFFF", 0.85f, 0f, "Screen_Oxygen", 1f, Kind.Screen, 1.6f),
        new MatDef("M_Sub_Screen_Sonar",  "FFFFFF", 0.85f, 0f, "Screen_Sonar",  1f, Kind.Screen, 1.6f),
        new MatDef("M_Sub_Screen_Nav",    "FFFFFF", 0.85f, 0f, "Screen_Nav",    1f, Kind.Screen, 1.6f),
        new MatDef("M_Sub_Screen_Engine", "FFFFFF", 0.85f, 0f, "Screen_Engine", 1f, Kind.Screen, 1.6f),
        new MatDef("M_Sub_Screen_Status", "FFFFFF", 0.85f, 0f, "Screen_Status", 1f, Kind.Screen, 1.6f),
    };

    static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }

    static Dictionary<string, Material> CreateMaterials()
    {
        Directory.CreateDirectory(MatDir);
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var result = new Dictionary<string, Material>();
        foreach (var d in Defs)
        {
            string path = $"{MatDir}/{d.name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.shaderKeywords = Array.Empty<string>();
            m.enableInstancing = true;
            m.SetFloat("_WorkflowMode", 1);
            Color col = Hex(d.hex);
            bool textured = d.tex != null && d.kind != Kind.Screen && Tex($"T_Sub_{d.tex}_A") != null;
            m.SetColor("_BaseColor", textured ? d.tint : col);
            m.SetTexture("_BaseMap", textured ? Tex($"T_Sub_{d.tex}_A") : null);
            m.SetTextureScale("_BaseMap", Vector2.one / d.tile);
            m.SetFloat("_Smoothness", d.smooth);
            m.SetFloat("_Metallic", d.metal);
            m.SetTexture("_BumpMap", null);
            m.SetTexture("_MetallicGlossMap", null);
            m.SetTexture("_OcclusionMap", null);
            m.SetTexture("_EmissionMap", null);
            m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;

            if (textured)
            {
                var n = Tex($"T_Sub_{d.tex}_N");
                if (n) { m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
                var mask = Tex($"T_Sub_{d.tex}_M");
                if (mask)
                {
                    m.SetTexture("_MetallicGlossMap", mask);
                    m.SetFloat("_SmoothnessTextureChannel", 0);
                    m.EnableKeyword("_METALLICSPECGLOSSMAP");
                    m.SetTexture("_OcclusionMap", mask);
                    m.SetFloat("_OcclusionStrength", 1f);
                    m.EnableKeyword("_OCCLUSIONMAP");
                }
                else
                {
                    m.SetFloat("_Smoothness", Mathf.Min(d.smooth, 0.45f));
                    m.SetFloat("_Metallic", d.name.Contains("Hazard") ? 0.2f : 0f);
                }
            }

            SetOpaque(m);
            switch (d.kind)
            {
                case Kind.Glass:
                    m.SetColor("_BaseColor", new Color(0.45f, 0.62f, 0.68f, 0.1f));     // nearly clear: you can see out of the bow window
                    m.SetFloat("_Smoothness", 0.7f);
                    SetTransparent(m);
                    break;
                case Kind.Emissive:
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", col * d.emission);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    break;
                case Kind.Screen:
                    var st = Tex($"T_Sub_{d.tex}");
                    m.SetTexture("_BaseMap", st);
                    m.SetTextureScale("_BaseMap", Vector2.one);
                    m.SetColor("_BaseColor", new Color(0.15f, 0.15f, 0.15f));
                    m.SetTexture("_EmissionMap", st);
                    m.SetColor("_EmissionColor", Color.white * d.emission);
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    break;
                case Kind.Trigger:
                    m.SetColor("_BaseColor", new Color(1, 0, 1, 0.2f));
                    SetTransparent(m);
                    break;
            }
            EditorUtility.SetDirty(m);
            result[d.name] = m;
        }
        return result;
    }

    static void SetOpaque(Material m)
    {
        m.SetFloat("_Surface", 0);
        m.SetFloat("_Blend", 0);
        m.SetOverrideTag("RenderType", "Opaque");
        m.SetFloat("_SrcBlend", (float)BlendMode.One);
        m.SetFloat("_DstBlend", (float)BlendMode.Zero);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.Zero);
        m.SetFloat("_ZWrite", 1);
        m.SetFloat("_Cull", (float)CullMode.Back);
        m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Geometry;
    }

    static void SetTransparent(Material m)
    {
        m.SetFloat("_Surface", 1);
        m.SetFloat("_Blend", 0);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
    }

    // ================================================================== model import
    static void ConfigureModel(Dictionary<string, Material> mats)
    {
        var imp = (ModelImporter)AssetImporter.GetAtPath(Fbx);
        imp.globalScale = 1f;
        imp.useFileScale = true;
        imp.bakeAxisConversion = true;   // with the Blender exporter defaults this yields +Z = bow, +Y = up
        imp.importCameras = false;
        imp.importLights = false;
        imp.importBlendShapes = false;
        imp.importVisibility = false;
        imp.animationType = ModelImporterAnimationType.None;
        imp.importAnimation = false;
        imp.addCollider = false;
        imp.isReadable = false;
        imp.meshCompression = ModelImporterMeshCompression.Off;
        imp.meshOptimizationFlags = MeshOptimizationFlags.Everything;
        imp.importNormals = ModelImporterNormals.Import;
        imp.importTangents = ModelImporterTangents.CalculateMikk;
        imp.generateSecondaryUV = false;
        imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        foreach (var kv in mats)
            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        imp.SaveAndReimport();
    }

    // ================================================================== FX / environment materials
    static Material MatAt(string path, string shader)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var sh = Shader.Find(shader);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        m.shaderKeywords = Array.Empty<string>();
        return m;
    }

    /// <summary>A unit light cone along +Z (radius 1 at z 1), vertex alpha fading from the lamp to the tip.</summary>
    static Mesh BeamMesh()
    {
        const string path = Root + "/Generated/LightBeam.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!mesh) { Directory.CreateDirectory(Root + "/Generated"); mesh = new Mesh { name = "LightBeam" }; AssetDatabase.CreateAsset(mesh, path); }
        const int seg = 24, rings = 8;
        var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
        for (int r = 0; r <= rings; r++)
        {
            float t = r / (float)rings, rad = Mathf.Lerp(0.06f, 1f, t);
            float a = Mathf.Pow(1f - t, 1.6f) * Mathf.Clamp01(t * 6f);
            for (int k = 0; k < seg; k++)
            {
                float ang = k * Mathf.PI * 2f / seg;
                v.Add(new Vector3(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad, t));
                c.Add(new Color(1, 1, 1, a));
            }
        }
        for (int r = 0; r < rings; r++)
            for (int k = 0; k < seg; k++)
            {
                int a0 = r * seg + k, a1 = r * seg + (k + 1) % seg, b0 = a0 + seg, b1 = a1 + seg;
                tri.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
            }
        mesh.Clear();
        mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(tri, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    static Material FxMat(string name, string tex, bool additive, Color tint)
    {
        var m = MatAt($"{MatDir}/{name}.mat", "Universal Render Pipeline/Particles/Unlit");
        m.SetTexture("_BaseMap", tex != null ? Tex(tex) : null);
        m.SetColor("_BaseColor", tint);
        m.SetFloat("_Surface", 1);
        m.SetFloat("_Blend", additive ? 2 : 0);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0);
        m.SetFloat("_Cull", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material LitMat(string path, Color c, float smooth, float metal, string albedo = null, string normal = null, float tile = 1f)
    {
        var m = MatAt(path, "Universal Render Pipeline/Lit");
        m.SetFloat("_WorkflowMode", 1);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        m.SetTexture("_BaseMap", albedo != null ? Tex(albedo) : null);
        m.SetTextureScale("_BaseMap", Vector2.one * tile);
        m.SetTexture("_BumpMap", null);
        if (normal != null && Tex(normal)) { m.SetTexture("_BumpMap", Tex(normal)); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
        SetOpaque(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static SubFXLibrary CreateFxLibrary(Dictionary<string, Material> mats)
    {
        Directory.CreateDirectory(Root + "/FX");
        var lib = AssetDatabase.LoadAssetAtPath<SubFXLibrary>(FxLibPath);
        if (!lib) { lib = ScriptableObject.CreateInstance<SubFXLibrary>(); AssetDatabase.CreateAsset(lib, FxLibPath); }
        lib.soft = FxMat("M_FX_Soft", "T_FX_Soft", true, new Color(1f, 0.85f, 0.6f, 1f));
        lib.smoke = FxMat("M_FX_Smoke", "T_FX_Smoke", false, Color.white);
        lib.spark = FxMat("M_FX_Spark", "T_FX_Spark", true, new Color(1f, 0.8f, 0.45f, 1f));
        lib.bubble = FxMat("M_FX_Bubble", "T_FX_Bubble", false, Color.white);
        lib.snow = FxMat("M_FX_Snow", "T_FX_Soft", false, new Color(0.8f, 0.9f, 0.85f, 0.7f));

        var crack = LitMat($"{MatDir}/M_Sub_Crack.mat", Color.white, 0.35f, 0.4f, "T_Sub_Crack_A", "T_Sub_Crack_N");
        crack.SetFloat("_AlphaClip", 1); crack.SetFloat("_Cutoff", 0.35f); crack.EnableKeyword("_ALPHATEST_ON");
        crack.renderQueue = (int)RenderQueue.AlphaTest;
        crack.SetOverrideTag("RenderType", "TransparentCutout");
        lib.crack = crack;
        lib.patch = LitMat($"{MatDir}/M_Sub_Patch.mat", new Color(0.62f, 0.6f, 0.52f), 0.5f, 0.9f, "T_Sub_DarkMetal_A", "T_Sub_DarkMetal_N");
        lib.hullPlate = mats["M_Sub_Hull"];
        lib.darkMetal = mats["M_Sub_HullDark"];
        lib.steel = mats["M_Sub_Steel"];
        var flood = LitMat($"{MatDir}/M_Sub_FloodWater.mat", new Color(0.05f, 0.13f, 0.14f, 0.78f), 0.93f, 0f);
        SetTransparent(flood);
        lib.floodWater = flood;
        EditorUtility.SetDirty(lib);
        return lib;
    }

    static void ConfigureExtraModel(string path, Dictionary<string, Material> mats, bool readable)
    {
        var imp = (ModelImporter)AssetImporter.GetAtPath(path);
        if (imp == null) throw new Exception("Missing model " + path);
        imp.globalScale = 1f;
        imp.useFileScale = true;
        imp.bakeAxisConversion = true;
        imp.importCameras = false;
        imp.importLights = false;
        imp.animationType = ModelImporterAnimationType.None;
        imp.importAnimation = false;
        imp.isReadable = readable;
        imp.importNormals = ModelImporterNormals.Import;
        imp.importTangents = ModelImporterTangents.CalculateMikk;
        imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        foreach (var kv in mats)
            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        imp.SaveAndReimport();
    }

    // ================================================================== submarine prefab
    static readonly string[] NoCollider =
    {
        "Screen", "Light_Fixtures", "Glow", "Propeller", "Exterior_Lights", "Ladder_Shaft", "Hatch_Hinge", "Pipes_Overhead",
    };

    static readonly string[] Movable =
    {
        "Door_Bulkhead_Fwd", "Door_Bulkhead_Aft", "Hatch_Top_Lid", "Fridge_Door", "Weapon_Cage_Door", "Steering_Wheel",
        "Depth_Lever", "Engine_L_Propeller", "Engine_R_Propeller",
    };

    static Bounds WorldBounds(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static float ScoreAfterRotation(Transform t, Vector3 localAxis, float angle, Func<Vector3, float> score)
    {
        var r0 = t.localRotation;
        t.localRotation = r0 * Quaternion.AngleAxis(angle, localAxis);
        float s = score(WorldBounds(t).center);
        t.localRotation = r0;
        return s;
    }

    static Openable MakeOpenable(Transform t, Vector3 worldAxis, float angle, Func<Vector3, float> score,
                                 string open, string close, bool startOpen, float range = 2.0f, Transform focus = null)
    {
        var o = t.gameObject.AddComponent<Openable>();
        o.localAxis = t.InverseTransformDirection(worldAxis).normalized;
        if (score != null && ScoreAfterRotation(t, o.localAxis, -angle, score) > ScoreAfterRotation(t, o.localAxis, angle, score))
            angle = -angle;
        o.openAngle = angle;
        o.openPrompt = open;
        o.closePrompt = close;
        o.startOpen = startOpen;
        o.range = range;
        o.focus = focus;
        return o;
    }

    static GameObject CreateSubmarinePrefab(SubFXLibrary lib, Dictionary<string, Material> mats)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        go.name = "Submarine";
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var all = go.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
        Transform T(string n) => all.TryGetValue(n, out var t) ? t : throw new Exception("Missing object " + n);

        // rebuild the Blender collections as child groups (ControlRoom, Kitchen, ...)
        var groupsFile = "ArtSource/Submarine/Submarine_groups.json";
        var groups = new Dictionary<string, Transform>();
        if (File.Exists(groupsFile))
        {
            foreach (var line in File.ReadAllLines(groupsFile))
            {
                var parts = line.Split(':');
                if (parts.Length != 2) continue;
                string obj = parts[0].Trim().Trim('"'), grp = parts[1].Trim().TrimEnd(',').Trim('"');
                if (!all.TryGetValue(obj, out var ot) || ot == go.transform) continue;
                if (!groups.TryGetValue(grp, out var gt))
                {
                    gt = new GameObject(grp).transform;
                    gt.SetParent(go.transform, false);
                    groups[grp] = gt;
                }
                ot.SetParent(gt, true);
            }
        }
        Transform Group(string n)
        {
            if (groups.TryGetValue(n, out var g)) return g;
            g = new GameObject(n).transform; g.SetParent(go.transform, false); groups[n] = g; return g;
        }

        // orientation of the imported model
        Vector3 fwd = Vector3.forward * Mathf.Sign(T("Window_Glass").GetComponent<Renderer>().bounds.center.z - T("Engine_L").GetComponent<Renderer>().bounds.center.z);
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        Vector3 center = WorldBounds(T("Hull_Outer")).center;
        float sy = Mathf.Sign(T("SP_Hatch_Interact").position.z), sx = Mathf.Sign(T("SP_GangwayAttach").position.x);
        Vector3 BL(float x, float y, float z) => new Vector3(sx * x, z, sy * y);
        Debug.Log($"[SubSetup] forward {fwd} sx {sx} sy {sy} bounds {WorldBounds(go.transform)}");
        if (sx < 0 || sy < 0) Debug.LogWarning("[SubSetup] unexpected model axes: HullShape assumes Blender x->Unity x, Blender y->Unity z");

        // renderers, colliders (no static flags: the whole boat moves)
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            var t = mf.transform;
            string n = t.name;
            var mr = t.GetComponent<MeshRenderer>();
            if (n.StartsWith("Trigger_")) continue;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            bool emissiveOnly = n.Contains("Light") || n.Contains("Screen") || n.Contains("Glow");
            mr.shadowCastingMode = emissiveOnly || n == "Window_Glass" ? ShadowCastingMode.Off : ShadowCastingMode.On;
            if (NoCollider.Any(k => n.Contains(k))) continue;
            var mc = t.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
        }
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.None;

        // ladder trigger
        var trig = T("Trigger_Ladder_Shaft");
        var tb = trig.GetComponent<Renderer>().bounds;
        Object.DestroyImmediate(trig.GetComponent<MeshRenderer>());
        Object.DestroyImmediate(trig.GetComponent<MeshFilter>());
        var box = trig.gameObject.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = trig.InverseTransformPoint(tb.center);
        var ls = trig.InverseTransformVector(tb.size);
        box.size = new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z));
        var ladder = trig.gameObject.AddComponent<Ladder>();
        var rails = T("Ladder_Shaft").GetComponent<Renderer>().bounds.center;
        var face = rails - tb.center; face.y = 0;
        ladder.faceDirection = face.normalized;
        var exitTop = T("SP_LadderExit_Top");
        exitTop.rotation = Quaternion.LookRotation(-fwd);
        ladder.topExit = exitTop;

        // doors and hatches
        Func<Vector3, float> intoBow = c => Vector3.Dot(c, fwd);
        Func<Vector3, float> towardCentre = c => -Mathf.Abs(Vector3.Dot(c - center, right));
        MakeOpenable(T("Door_Bulkhead_Fwd"), Vector3.up, 100, intoBow, "Close watertight door", "Open watertight door", false).startOpen = true;
        MakeOpenable(T("Door_Bulkhead_Aft"), Vector3.up, 100, intoBow, "Close watertight door", "Open watertight door", false).startOpen = true;
        FixDoorPrompts(T("Door_Bulkhead_Fwd")); FixDoorPrompts(T("Door_Bulkhead_Aft"));
        MakeOpenable(T("Hatch_Top_Lid"), right, 115, c => c.y, "Open hatch", "Close hatch", false, 2.2f, T("SP_Hatch_Interact"));
        MakeOpenable(T("Fridge_Door"), Vector3.up, 105, towardCentre, "Open fridge", "Close fridge", false, 1.6f);
        MakeOpenable(T("Weapon_Cage_Door"), Vector3.up, 100, towardCentre, "Unlock weapon storage", "Lock weapon storage", false, 1.8f);
        var spinners = new List<Spinner>();
        foreach (var p in new[] { "Engine_L_Propeller", "Engine_R_Propeller" })
        {
            var sp = T(p).gameObject.AddComponent<Spinner>();
            sp.localAxis = T(p).InverseTransformDirection(fwd);
            sp.degreesPerSecond = p.EndsWith("L_Propeller") ? 160f : -160f;
            spinners.Add(sp);
        }

        // lights from the LP_* markers
        foreach (var t in all.Values.Where(t => t.name.StartsWith("LP_")).ToList())
            SetupLight(t, fwd);

        // ---------------------------------------------------------------- driving
        var sc = go.AddComponent<SubmarineController>();
        sc.wheel = T("Steering_Wheel");
        sc.wheelLocalAxis = sc.wheel.InverseTransformDirection(fwd).normalized;
        sc.lever = T("Depth_Lever");
        sc.leverLocalAxis = sc.lever.InverseTransformDirection(right).normalized;
        sc.propellers = spinners.ToArray();
        // the two front flood lamps: one on the left of the bow, one on the right
        var floodL = T("LP_Flood_L").GetComponent<Light>(); var floodR = T("LP_Flood_R").GetComponent<Light>();
        sc.floodLights = new[] { floodL, floodR };
        // soft visible beams in front of the lamps (shown while submerged)
        var beamMat = FxMat("M_Sub_LightBeam", null, true, new Color(0.6f, 0.88f, 1f, 0.42f));
        var beamMesh = BeamMesh();
        var beams = new List<Renderer>();
        foreach (var (lamp, len, ang) in new[] { (floodL, 40f, 26f), (floodR, 40f, 26f) })
        {
            var b = new GameObject("Beam", typeof(MeshFilter), typeof(MeshRenderer));
            b.transform.SetParent(lamp.transform, false);
            float r = len * Mathf.Tan(ang * Mathf.Deg2Rad);
            b.transform.localScale = new Vector3(r, r, len);
            b.GetComponent<MeshFilter>().sharedMesh = beamMesh;
            var mr = b.GetComponent<MeshRenderer>();
            mr.enabled = false;   // SubmarineController shows them underwater
            mr.sharedMaterial = beamMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            beams.Add(mr);
        }
        sc.beams = beams.ToArray();
        sc.engineGlows = new[] { T("Engine_L_Glow").GetComponent<Renderer>(), T("Engine_R_Glow").GetComponent<Renderer>() };
        sc.engineSoundPoint = T("Engine_Motors");
        // collision proxies (local space): hull body, its flanks, the conning tower, the two engine pods
        var ca = new List<Vector3>(); var cb = new List<Vector3>(); var cr = new List<float>();
        void Cap(Vector3 a, Vector3 b, float r) { ca.Add(a); cb.Add(b); cr.Add(r); }
        Cap(BL(0, -8.2f, 2.1f), BL(0, 10.1f, 2.1f), 2.1f);
        Cap(BL(-0.85f, -6.8f, 2.1f), BL(-0.85f, 9.6f, 2.1f), 1.85f);
        Cap(BL(0.85f, -6.8f, 2.1f), BL(0.85f, 9.6f, 2.1f), 1.85f);
        Cap(BL(0, 4.9f, 4.55f), BL(0, 7.1f, 4.55f), 0.8f);
        foreach (var e in new[] { "Engine_L", "Engine_R" })
        {
            var b = T(e).GetComponent<Renderer>().bounds;
            float r = Mathf.Max(b.extents.x, b.extents.y);
            float half = Mathf.Max(0f, b.extents.z - r);
            Cap(b.center - fwd * half, b.center + fwd * half, r);
        }
        sc.capsuleA = ca.ToArray(); sc.capsuleB = cb.ToArray(); sc.capsuleR = cr.ToArray();

        // ---------------------------------------------------------------- seats
        var gp = Group("Gameplay");
        Seat MakeSeat(string chair, string anchor, Vector3 faceDir, bool pilot)
        {
            var an = T(anchor);
            an.rotation = Quaternion.LookRotation(faceDir);
            var s = T(chair).gameObject.AddComponent<Seat>();
            s.anchor = an;
            s.focus = an;
            s.range = 1.6f;
            s.pilot = pilot;
            s.submarine = sc;
            return s;
        }
        var pilotSeat = MakeSeat("Chair_Pilot", "SP_Seat_Pilot", fwd, true);
        pilotSeat.gripLeft = T("SP_Wheel_Grip_L"); pilotSeat.gripRight = T("SP_Wheel_Grip_R");
        // which grip is on the pilot's left? (left = -right)
        if (Vector3.Dot(pilotSeat.gripLeft.position - pilotSeat.gripRight.position, right) > 0)
            (pilotSeat.gripLeft, pilotSeat.gripRight) = (pilotSeat.gripRight, pilotSeat.gripLeft);
        pilotSeat.gripLeft.SetParent(sc.wheel, true);
        pilotSeat.gripRight.SetParent(sc.wheel, true);
        pilotSeat.cockpitView = T("SP_Cockpit_View");
        pilotSeat.cockpitView.rotation = Quaternion.LookRotation(fwd);
        foreach (var (chair, anchor) in new[] { ("Chair_Sonar", "SP_Seat_Sonar"), ("Chair_Engineer", "SP_Seat_Engineer") })
        {
            float side = Mathf.Sign(Vector3.Dot(T(anchor).position, right));
            MakeSeat(chair, anchor, right * side, false);
        }

        // spawn points that ride with the boat
        Transform Spawn(string n, Vector3 pos, Vector3 look)
        {
            var t = new GameObject(n).transform;
            t.SetParent(go.transform, false);
            t.SetPositionAndRotation(pos, Quaternion.LookRotation(look));
            return t;
        }
        Spawn("Spawn - Control room", T("SP_Spawn_Interior").position + Vector3.up * 0.05f, fwd);
        var eng = T("Engine_Motors").GetComponent<Renderer>().bounds.center;
        Spawn("Spawn - Engine room", new Vector3(eng.x, T("SP_Spawn_Interior").position.y + 0.05f, eng.z) + fwd * 2.2f, -fwd);
        Spawn("Spawn - Deck", T("SP_GangwayAttach").position + Vector3.up * 0.1f + fwd * 2.0f - right * sx * 0.62f, fwd);

        // ---------------------------------------------------------------- tools on the workbench
        PlaceToolSet(Group("Storage"), T("Workbench"), "Workbench_");

        // ---------------------------------------------------------------- damage points
        Physics.SyncTransforms();
        var dmgRoot = new GameObject("DamagePoints").transform;
        dmgRoot.SetParent(go.transform, false);
        var points = new List<DamagePoint>();
        DamagePoint AddPoint(string n, DamageType type, bool exterior, Vector3 pos, Quaternion rot, float severity, float seconds)
        {
            var g = new GameObject(n);
            g.transform.SetParent(dmgRoot, false);
            g.transform.SetPositionAndRotation(pos, rot);
            var d = g.AddComponent<DamagePoint>();
            d.type = type; d.exterior = exterior; d.severity = severity; d.repairSeconds = seconds; d.fx = lib;
            points.Add(d);
            return d;
        }
        Quaternion Facing(Vector3 normal) =>
            Quaternion.LookRotation(normal, Mathf.Abs(normal.y) > 0.9f ? fwd : Vector3.up);
        bool FarFrom(Vector3 p, float d, bool exterior) => points.Where(q => q.exterior == exterior).All(q => (q.transform.position - p).sqrMagnitude > d * d);

        // interior breaches: rays from the centre line out to the hull plating, kept only where the hull is exposed
        int nIn = 0;
        foreach (float y in new[] { 10.6f, 9.4f, 8.2f, 7.0f, 5.8f, 4.6f, 3.0f, 1.8f, 0.4f, -1.0f, -2.4f, -3.8f, -5.0f, -6.0f, -7.4f, -8.8f })
            foreach (float z in new[] { 1.45f, 2.25f })
                foreach (float s in new[] { -1f, 1f })
                {
                    if (nIn >= 12) break;
                    Vector3 o = BL(0, y, z);
                    Vector3 dir = (BL(s, 0, 0.35f) - BL(0, 0, 0)).normalized;
                    if (!Physics.Raycast(o, dir, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.collider.name != "Hull_Inner" || Vector3.Dot(hit.normal, -dir) < 0.5f || !FarFrom(hit.point, 1.6f, false)) continue;
                    AddPoint($"Breach_In_{nIn++:00}", DamageType.HullBreach, false, hit.point + hit.normal * 0.012f, Facing(hit.normal), 12f, 5f);
                }
        // exterior: breaches and loose plates, rays from outside in to the outer hull
        int nOut = 0;
        foreach (float y in new[] { 10.8f, 9.0f, 7.2f, 5.4f, 3.6f, 1.8f, 0f, -1.8f, -3.6f, -5.4f, -7.0f, -8.6f })
            foreach (float z in new[] { 1.0f, 2.2f, 3.3f })
                foreach (float s in new[] { -1f, 1f })
                {
                    if (nOut >= 22) break;
                    Vector3 o = BL(s * 7f, y, z);
                    Vector3 dir = (BL(0, y, 2.1f) - o).normalized;
                    var along = Physics.RaycastAll(o, dir, 9f, ~0, QueryTriggerInteraction.Ignore);
                    var hull = along.Where(x => x.collider.name == "Hull_Outer").OrderBy(x => x.distance).ToList();
                    if (hull.Count == 0) continue;
                    var hit = hull[0];
                    // vents, rivet strips and other surface details are fine; a fin, the deck or an engine in front is not
                    if (along.Any(x => x.distance < hit.distance - 0.3f)) continue;
                    if (Vector3.Dot(hit.normal, -dir) < 0.4f || !FarFrom(hit.point, 2.1f, true)) continue;
                    bool plate = nOut % 3 == 1;
                    AddPoint(plate ? $"Plate_Out_{nOut++:00}" : $"Breach_Out_{nOut++:00}", plate ? DamageType.LoosePlate : DamageType.HullBreach, true,
                             hit.point + hit.normal * 0.015f, Facing(hit.normal), plate ? 6f : 10f, plate ? 3.5f : 5f);
                }
        // burst pipes: the red line valves along the corridor, the control room copper line, the engine coolant loops
        int nLeak = 0;
        void Leak(float x, float y, float z)
        {
            Vector3 p = BL(x, y, z);
            Vector3 toCentre = (BL(0, y, z - 0.35f) - p).normalized;
            AddPoint($"Leak_{nLeak++:00}", DamageType.PipeLeak, false, p, Quaternion.LookRotation(toCentre, fwd), 7f, 4f);
        }
        foreach (var (s, y) in new[] { (-1f, -7.5f), (1f, -6.0f), (-1f, -2.0f), (1f, 3.0f) })
            Leak(s * (HullShape.InnerHalfWidth(y, 2.82f) - 0.22f), y + 0.3f, 2.82f);
        foreach (var (s, y) in new[] { (-1f, 6.0f), (1f, 9.0f) })
            Leak(s * (HullShape.InnerHalfWidth(y, 3.0f) - 0.1f), y, 3.0f);
        float xw = HullShape.InnerHalfWidth(-7.0f, 1.6f) - 0.2f;
        foreach (float s in new[] { -1f, 1f }) Leak(s * xw, -8.1f, 2.2f);
        // engine faults: motor junction boxes inside, the engine pods outside
        foreach (float s in new[] { -1f, 1f })
            AddPoint($"Fault_In_{(s < 0 ? "L" : "R")}", DamageType.EngineFault, false, BL(s * 0.84f, -7.2f, 1.75f),
                     Quaternion.LookRotation((BL(-s, 0, 0) - BL(0, 0, 0)).normalized, Vector3.up), 9f, 4.5f);
        foreach (var e in new[] { "Engine_L", "Engine_R" })
        {
            var b = T(e).GetComponent<Renderer>().bounds;
            float s = Mathf.Sign(Vector3.Dot(b.center, right));
            Vector3 o = b.center + right * s * 4f + fwd * 0.3f;
            if (Physics.Raycast(o, -right * s, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.transform.IsChildOf(T(e).parent))
                AddPoint($"Fault_Out_{e.Substring(7)}", DamageType.EngineFault, true, hit.point + hit.normal * 0.02f, Facing(hit.normal), 9f, 4.5f);
            else Debug.LogWarning("[SubSetup] no engine pod surface found for " + e);
        }
        Debug.Log($"[SubSetup] damage points: {points.Count(p => !p.exterior && p.type == DamageType.HullBreach)} interior breaches, " +
                  $"{points.Count(p => p.exterior && p.type == DamageType.HullBreach)} exterior breaches, {points.Count(p => p.type == DamageType.LoosePlate)} plates, " +
                  $"{points.Count(p => p.type == DamageType.PipeLeak)} leaks, {points.Count(p => p.type == DamageType.EngineFault)} engine faults");

        var dmg = go.AddComponent<SubmarineDamage>();
        dmg.points = points.ToArray();
        dmg.fx = lib;
        var lights = go.GetComponentsInChildren<Light>(true);
        string[] outside = { "LP_Flood", "LP_Nav", "LP_Mast", "LP_Tower", "LP_Engine" };
        dmg.allInteriorLights = lights.Where(l => !outside.Any(o => l.name.StartsWith(o))).ToArray();
        dmg.alarmLights = lights.Where(l => l.name.StartsWith("LP_Red")).ToArray();

        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        Object.DestroyImmediate(go);
        return prefab;
    }

    /// <summary>Lay a wrench, a welding torch and a hammer on top of a surface (workbench, crate).</summary>
    static List<RepairTool> PlaceToolSet(Transform parent, Transform surface, string prefix)
    {
        var b = WorldBounds(surface);
        bool alongX = b.size.x >= b.size.z;
        Vector3 axis = alongX ? Vector3.right : Vector3.forward;       // long side of the surface
        Vector3 across = alongX ? Vector3.forward : Vector3.right;
        float top = b.max.y;
        // highest point near the middle (benches have things on them: use a ray)
        Vector3 c = b.center;
        if (Physics.Raycast(new Vector3(c.x, b.max.y + 0.5f, c.z), Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore)) top = hit.point.y;
        var result = new List<RepairTool>();
        var types = new[] { ToolType.Wrench, ToolType.Welder, ToolType.Hammer };
        var names = new[] { "Tool_Wrench", "Tool_Welder", "Tool_Hammer" };
        var tips = new[] { new Vector3(0.03f, 0.39f, 0f), new Vector3(0f, 0.115f, 0.205f), new Vector3(0f, 0.29f, 0.075f) };
        const float toolScale = 1.5f;     // chunky cartoon gloves: tools sized to read in the diver's hand
        var lift = new[] { 0.016f * toolScale, 0.03f * toolScale, 0.025f * toolScale };
        var model = AssetDatabase.LoadAllAssetsAtPath(ToolsFbx).OfType<GameObject>().ToList();
        for (int k = 0; k < 3; k++)
        {
            var src = model.FirstOrDefault(g => g.name == names[k]);
            if (!src) throw new Exception("Missing tool mesh " + names[k]);
            var g = new GameObject($"{prefix}{names[k]}");
            g.transform.SetParent(parent, false);
            // the FBX node carries the Blender->Unity axis rotation: keep it on a child so the tool root is
            // "grip at the origin, handle along +Y, working end along +Z"
            var vis = new GameObject("Model");
            vis.transform.SetParent(g.transform, false);
            vis.transform.localRotation = src.transform.localRotation;
            vis.transform.localScale = src.transform.localScale;
            vis.AddComponent<MeshFilter>().sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
            var mr = vis.AddComponent<MeshRenderer>();
            mr.sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials;
            float along = (k - 1) * Mathf.Min(0.42f, b.size[alongX ? 0 : 2] * 0.3f);
            Vector3 pos = new Vector3(c.x, top, c.z) + axis * along - across * 0.05f + Vector3.up * lift[k];
            // lying down with the handle across the surface (the torch stands on its grip)
            Quaternion rot;
            if (k == 0) rot = Quaternion.LookRotation(Vector3.up, across);                               // wrench flat, jaw sideways
            else if (k == 2) rot = Quaternion.LookRotation(Vector3.Cross(Vector3.up, across), across);  // hammer on its side
            else { rot = Quaternion.LookRotation(axis, Vector3.up); pos += Vector3.up * 0.045f * toolScale; }      // torch upright
            g.transform.SetPositionAndRotation(pos, rot);
            g.transform.localScale = Vector3.one * toolScale;
            var t = g.AddComponent<RepairTool>();
            t.type = types[k];
            t.tipLocal = tips[k];
            t.range = 1.7f;
            result.Add(t);
        }
        return result;
    }

    static void FixDoorPrompts(Transform t)
    {
        // doors start open, so the prompt when open is "Close"
        var o = t.GetComponent<Openable>();
        o.openPrompt = "Open watertight door";
        o.closePrompt = "Close watertight door";
    }

    static void SetupLight(Transform t, Vector3 fwd)
    {
        string kind = t.name.Split('_')[1];
        var l = t.gameObject.AddComponent<Light>();
        l.type = LightType.Point;
        l.shadows = LightShadows.None;
        l.renderMode = LightRenderMode.Auto;
        switch (kind)
        {
            case "Warm": l.color = new Color(1f, 0.76f, 0.5f); l.intensity = 2.2f; l.range = 5.5f; l.shadows = LightShadows.Soft; break;
            case "Dim": l.color = new Color(1f, 0.68f, 0.42f); l.intensity = 1.0f; l.range = 4f; break;
            case "Cool": l.color = new Color(0.72f, 0.86f, 1f); l.intensity = 1.8f; l.range = 5f; break;
            case "Red": l.color = new Color(1f, 0.12f, 0.06f); l.intensity = 3f; l.range = 5.5f; l.shadows = LightShadows.Soft; break;
            case "Flicker":
                l.color = new Color(1f, 0.8f, 0.6f); l.intensity = 2.0f; l.range = 5f; l.shadows = LightShadows.Soft;
                t.gameObject.AddComponent<LightFlicker>();
                break;
            case "Bunk": l.color = new Color(1f, 0.66f, 0.38f); l.intensity = 0.7f; l.range = 1.8f; break;
            case "Console": l.color = new Color(0.35f, 1f, 0.75f); l.intensity = 0.8f; l.range = 2.5f; break;
            case "Flood":
                // two big flood lamps, far left and far right of the bow, splayed a little outwards
                l.type = LightType.Spot; l.color = new Color(0.9f, 0.96f, 1f); l.intensity = 260f; l.range = 95f;
                l.spotAngle = 72f; l.innerSpotAngle = 40f; l.shadows = LightShadows.Soft;
                Vector3 sideways = Vector3.Cross(Vector3.up, fwd) * (t.name.EndsWith("_L") ? -0.14f : 0.14f);
                if (t.parent) sideways = t.parent.TransformDirection(t.parent.InverseTransformDirection(sideways));
                t.rotation = Quaternion.LookRotation(fwd + sideways + Vector3.down * 0.07f);
                break;
            case "Tower":
                l.type = LightType.Spot; l.color = new Color(1f, 0.85f, 0.65f); l.intensity = 6f; l.range = 14f;
                l.spotAngle = 80f; l.shadows = LightShadows.Soft;
                t.rotation = Quaternion.LookRotation(-fwd + Vector3.down * 1.2f);
                break;
            case "NavRed": l.color = new Color(1f, 0.1f, 0.05f); l.intensity = 1.5f; l.range = 3f; break;
            case "NavGreen": l.color = new Color(0.1f, 1f, 0.25f); l.intensity = 1.5f; l.range = 3f; break;
            case "NavWhite": l.color = Color.white; l.intensity = 1.5f; l.range = 3f; break;
            case "Mast": l.color = new Color(1f, 0.1f, 0.05f); l.intensity = 1.2f; l.range = 2.5f; break;
            case "Engine": l.color = new Color(1f, 0.5f, 0.15f); l.intensity = 3f; l.range = 4f; break;
            default: l.intensity = 1f; l.range = 3f; break;
        }
    }

    // ================================================================== player prefab
    static GameObject CreatePlayerPrefab(SubFXLibrary lib)
    {
        Directory.CreateDirectory(PlayerDir);
        var diver = AssetDatabase.LoadAssetAtPath<GameObject>(DiverPrefab);
        var root = new GameObject("PlayerDiver");
        var vis = (GameObject)PrefabUtility.InstantiatePrefab(diver, root.transform);
        vis.transform.localPosition = Vector3.zero;
        vis.transform.localRotation = Quaternion.identity;
        var b = WorldBounds(vis.transform);
        float height = Mathf.Clamp(b.max.y, 1.0f, 2.0f);
        Debug.Log($"[SubSetup] Diver bounds {b}");

        var cc = root.AddComponent<CharacterController>();
        cc.height = height;
        cc.radius = 0.36f;          // the diver's body and tank are wider than the old 0.27 capsule: no more clipping into props
        cc.skinWidth = 0.03f;
        cc.center = new Vector3(0, height / 2f + 0.03f, 0);
        cc.stepOffset = 0.35f;
        cc.slopeLimit = 50f;
        cc.minMoveDistance = 0f;
        var pose = root.AddComponent<DiverPose>();
        pose.rigRoot = vis.transform;
        var ctrl = root.AddComponent<ThirdPersonDiverController>();
        ctrl.animator = vis.GetComponent<Animator>();
        var holder = root.AddComponent<ToolHolder>();
        holder.fx = lib;
        root.AddComponent<IntoTheAbyss.Weapons.WeaponHolder>().fx = lib;
        root.AddComponent<DiverHealth>();
        var lamp = new GameObject("Helmet_Lamp").AddComponent<Light>();
        lamp.transform.SetParent(root.transform, false);
        lamp.transform.localPosition = new Vector3(0, height * 0.86f, 0.2f);
        lamp.type = LightType.Spot; lamp.spotAngle = 62f; lamp.innerSpotAngle = 30f; lamp.range = 26f; lamp.intensity = 24f;
        lamp.color = new Color(0.9f, 0.96f, 1f); lamp.shadows = LightShadows.None;
        lamp.enabled = false;
        ctrl.helmetLamp = lamp;
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2; // Ignore Raycast: camera collision skips the player

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    // ================================================================== test scene
    static Material EnvMat(string name, Color c, float smooth, float metal = 0f)
    {
        Directory.CreateDirectory(EnvDir);
        string path = $"{EnvDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        var concreteN = Tex("T_Sub_Interior_N");
        if (concreteN && !name.Contains("Steel")) { m.SetTexture("_BumpMap", concreteN); m.SetFloat("_BumpScale", 0.25f); m.EnableKeyword("_NORMALMAP"); m.SetTextureScale("_BaseMap", Vector2.one * 0.25f); }
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Block(string name, Transform parent, Vector3 center, Quaternion rot, Vector3 size, Material mat, bool collider = true, bool isStatic = true)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(center, rot);
        g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
        if (isStatic) GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic);
        return g;
    }

    static Transform WaterPlane(string name, Transform parent, Vector3 min, Vector3 max, float y, Material mat)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Quad);
        g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.position = new Vector3((min.x + max.x) / 2, y, (min.z + max.z) / 2);
        g.transform.rotation = Quaternion.Euler(90, 0, 0);
        g.transform.localScale = new Vector3(max.x - min.x, max.z - min.z, 1);
        var r = g.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return g.transform;
    }

    static void CreateTestScene(GameObject subPrefab, GameObject playerPrefab, SubFXLibrary lib)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // atmosphere: dusk over the home island (warm low sun, blue sky, lamps on)
        Vector3 fwd = Vector3.forward, right = Vector3.right;
        var skyPath = "Assets/Art/Island/M_Isl_Sky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (!sky) { sky = new Material(Shader.Find("Skybox/Procedural")); Directory.CreateDirectory("Assets/Art/Island"); AssetDatabase.CreateAsset(sky, skyPath); }
        sky.shader = Shader.Find("Skybox/Procedural");
        sky.SetFloat("_SunSize", 0.035f); sky.SetFloat("_SunSizeConvergence", 6f);
        sky.SetFloat("_AtmosphereThickness", 0.72f);
        sky.SetColor("_SkyTint", new Color(0.38f, 0.52f, 0.8f));
        sky.SetColor("_GroundColor", new Color(0.1f, 0.2f, 0.3f));
        sky.SetFloat("_Exposure", 1.25f);
        EditorUtility.SetDirty(sky);
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.46f, 0.53f, 0.68f);
        RenderSettings.ambientEquatorColor = new Color(0.36f, 0.38f, 0.43f);
        RenderSettings.ambientGroundColor = new Color(0.17f, 0.17f, 0.17f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0006f;
        RenderSettings.fogColor = new Color(0.6f, 0.71f, 0.84f);
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity = 0.6f;

        var sub = (GameObject)PrefabUtility.InstantiatePrefab(subPrefab);
        var sc = sub.GetComponent<SubmarineController>();
        const float sea = 5.2f, deck = 6.2f;
        sub.transform.position = new Vector3(0, sea - sc.draft, 0);       // moored afloat in the launch pool
        var subT = sub.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
        fwd = Vector3.forward * Mathf.Sign(subT["Window_Glass"].GetComponent<Renderer>().bounds.center.z - subT["Engine_L"].GetComponent<Renderer>().bounds.center.z);
        right = Vector3.Cross(Vector3.up, fwd);
        Vector3 attach = subT["SP_GangwayAttach"].position;
        float side = Mathf.Sign(Vector3.Dot(attach - sub.transform.position, right));
        Vector3 lat = right * side;
        Quaternion facing = Quaternion.LookRotation(fwd);
        Vector3 P(float l, float y, float f) => lat * l + Vector3.up * y + fwd * f;
        float attachF = Vector3.Dot(attach, fwd);

        var sun = new GameObject("Sun (dusk)").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.78f, 0.58f);
        sun.intensity = 1.25f;
        sun.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.LookRotation(-fwd + lat * 0.55f + Vector3.down * 0.75f);
        RenderSettings.sun = sun;
        var moon = sun;

        var hazard = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Sub_Hazard.mat");
        var island = IslandSetup.Build(fwd, lat, hazard);
        var env = island.root;
        // underwater guide lamps under the front walkway, so the pool exit reads in the dark
        foreach (float l in new[] { -4.4f, 4.4f })
            foreach (float y in new[] { -1.5f, -8f })
            {
                var g = new GameObject("Exit Guide Lamp");
                g.transform.SetParent(env.transform, true);
                g.transform.position = P(l, y, 18f);
                var guide = g.AddComponent<Light>();
                guide.type = LightType.Point; guide.range = 16f; guide.intensity = 9f; guide.color = new Color(0.55f, 0.95f, 1f); guide.shadows = LightShadows.None;
            }
        var steel = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Sub_HullDark.mat");
        var floorMat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Sub_Floor.mat");
        var yellow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Island/Materials/M_Isl_Yellow.mat");

        // ---------------------------------------------------------------- the sea (one volume around the island)
        var seaMat = LitMat($"{EnvDir}/M_Env_SeaSurface.mat", new Color(0.06f, 0.24f, 0.42f, 0.95f), 0.93f, 0f, null, "T_Sub_Interior_N", 0.05f);
        SetTransparent(seaMat);
        seaMat.SetFloat("_Cull", 0);
        seaMat.SetFloat("_BumpScale", 0.3f);
        Vector3 sMin = new Vector3(-1500f, -480f, -1500f), sMax = new Vector3(1500f, 40f, 1500f);     // down to the bottom of the trench
        var seaWater = new GameObject("Sea").AddComponent<WaterVolume>();
        seaWater.min = sMin; seaWater.max = sMax; seaWater.surfaceY = sea;
        seaWater.surfaceVisual = WaterPlane("Sea_Surface", seaWater.transform, sMin, sMax, sea, seaMat);

        // ---------------------------------------------------------------- boarding gangway from the pool edge to the deck
        Vector3 ga = P(5.0f, deck + 0.1f, attachF);
        Vector3 gb = attach + Vector3.up * 0.04f;
        var gangPivot = new GameObject("Gangway_Pivot").transform;
        gangPivot.SetPositionAndRotation(ga, Quaternion.LookRotation(gb - ga));
        var gang = Block("Gangway", gangPivot, (ga + gb) / 2, Quaternion.LookRotation(gb - ga), new Vector3(1.2f, 0.08f, (gb - ga).magnitude + 0.25f), floorMat, true, false);
        float gl = (gb - ga).magnitude;
        foreach (float s in new[] { -0.6f, 0.6f })
        {
            foreach (float hgt in new[] { 0.55f, 1.05f })
                Block("Gangway_Rail", gangPivot, (ga + gb) / 2 + gang.transform.right * s + Vector3.up * hgt, Quaternion.LookRotation(gb - ga), new Vector3(0.06f, 0.06f, gl), yellow, true, false);
            for (int k = 0; k <= Mathf.CeilToInt(gl); k++)
                Block("Gangway_Post", gangPivot, ga + (gb - ga) * (k / (float)Mathf.CeilToInt(gl)) + gang.transform.right * s + Vector3.up * 0.55f, Quaternion.LookRotation(gb - ga), new Vector3(0.06f, 1.05f, 0.06f), yellow, false, false);
        }
        foreach (var t in gangPivot.GetComponentsInChildren<Transform>()) t.gameObject.layer = 2;     // not in the boat's own sweeps
        Vector3 hingeAxis = fwd;
        if ((Quaternion.AngleAxis(70, hingeAxis) * (gb - ga)).y < 0) hingeAxis = -fwd;
        var lg = gangPivot.gameObject.AddComponent<LaunchGangway>();
        lg.submarine = sc; lg.hingeAxis = hingeAxis;

        // ---------------------------------------------------------------- the underwater world: shallows, wrecks, the trench
        var world = BuildUnderwater(env);

        // ---------------------------------------------------------------- repair tools on the gear-tent table
        Physics.SyncTransforms();
        PlaceToolSet(env, island.toolTable, "Island_");

        // ---------------------------------------------------------------- weapons: the cage in the sub, ammo at the tent, practice targets
        var wm = LoadWeaponModels();
        FillWeaponCage(sub, wm);
        GearTentArmoury(wm, env, island.toolTable);
        PlacePracticeTargets(world);

        // ---------------------------------------------------------------- spawn points
        var pierSpawn = island.Marker("SP_Dock_Start");
        pierSpawn.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(sub.transform.position - pierSpawn.position, Vector3.up));
        pierSpawn.name = "Spawn - Dock (start)";
        var helipad = island.Marker("SP_Helipad"); helipad.name = "Spawn - Helipad"; helipad.rotation = Quaternion.LookRotation(fwd);
        var hangar = island.Marker("SP_Hangar"); hangar.name = "Spawn - Hangar"; hangar.rotation = Quaternion.LookRotation(-fwd);
        var gearBay = island.Marker("SP_Gear_Bay"); gearBay.name = "Spawn - Dive gear bay"; gearBay.rotation = Quaternion.LookRotation(-fwd);
        var subRespawn = new GameObject("Submarine respawn (outside the pool)").transform;
        subRespawn.SetPositionAndRotation(P(0f, sea - sc.draft, 42f), facing);
        sc.respawnPoint = subRespawn;
        Transform SubSpawn(string n) => sub.transform.Find(n);
        // ---------------------------------------------------------------- player + camera
        var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
        player.transform.SetPositionAndRotation(pierSpawn.position, pierSpawn.rotation);
        var ctrl = player.GetComponent<ThirdPersonDiverController>();
        ctrl.respawnPoint = pierSpawn;
        ctrl.killHeight = -480f;

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 1500f;
        cam.fieldOfView = 62f;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.backgroundColor = RenderSettings.fogColor;
        camGo.AddComponent<AudioListener>();
        var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        var rig = camGo.AddComponent<ThirdPersonCamera>();
        rig.target = player.transform;
        rig.pivotHeight = player.GetComponent<CharacterController>().height * 0.82f;
        ctrl.cameraRig = rig;
        camGo.transform.position = pierSpawn.position + Vector3.up * 1.6f - pierSpawn.forward * 3f;
        camGo.transform.LookAt(pierSpawn.position + Vector3.up);

        var dbg = new GameObject("Test Shortcuts").AddComponent<DebugTeleports>();
        dbg.player = ctrl;
        dbg.points = new[] { pierSpawn, SubSpawn("Spawn - Deck"), SubSpawn("Spawn - Control room"), SubSpawn("Spawn - Engine room"), hangar, gearBay, helipad };
        new GameObject("Creature Attacks").AddComponent<CreatureAttacks>();
        SetupDepthZones(world, sub, ctrl, sea);
        SetupMonsters(world);

        // ---------------------------------------------------------------- post processing (dock + underwater)
        var profilePath = $"{EnvDir}/SubmarineTest_Volume.asset";
        AssetDatabase.DeleteAsset(profilePath);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, profilePath);
        var tone = profile.Add<Tonemapping>(true); tone.mode.value = TonemappingMode.ACES;
        var bloom = profile.Add<Bloom>(true); bloom.intensity.value = 0.6f; bloom.threshold.value = 1.0f; bloom.scatter.value = 0.65f;
        var vig = profile.Add<Vignette>(true); vig.intensity.value = 0.22f; vig.smoothness.value = 0.45f;
        var ca = profile.Add<ColorAdjustments>(true); ca.postExposure.value = 0.35f; ca.contrast.value = 10f; ca.saturation.value = 12f;
        var grain = profile.Add<FilmGrain>(true); grain.intensity.value = 0.08f; grain.type.value = FilmGrainLookup.Medium1;
        foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
        EditorUtility.SetDirty(profile);
        var vol = new GameObject("Post Processing").AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = profile;

        var uwPath = $"{EnvDir}/SubmarineTest_Underwater.asset";
        AssetDatabase.DeleteAsset(uwPath);
        var uw = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(uw, uwPath);
        var uca = uw.Add<ColorAdjustments>(true); uca.colorFilter.value = new Color(0.62f, 0.9f, 0.88f); uca.saturation.value = -25f; uca.contrast.value = 18f; uca.postExposure.value = 1.1f;
        var uvig = uw.Add<Vignette>(true); uvig.intensity.value = 0.32f; uvig.smoothness.value = 0.6f; uvig.color.value = new Color(0f, 0.05f, 0.06f);
        var ubloom = uw.Add<Bloom>(true); ubloom.intensity.value = 1.1f; ubloom.threshold.value = 0.8f; ubloom.scatter.value = 0.8f;
        var uca2 = uw.Add<ChromaticAberration>(true); uca2.intensity.value = 0.15f;
        foreach (var c in uw.components) AssetDatabase.AddObjectToAsset(c, uw);
        EditorUtility.SetDirty(uw);
        var uwVol = new GameObject("Post Processing - Underwater").AddComponent<Volume>();
        uwVol.isGlobal = true;
        uwVol.priority = 1;
        uwVol.weight = 0f;
        uwVol.sharedProfile = uw;
        var ufx = camGo.AddComponent<UnderwaterFX>();
        ufx.underwaterVolume = uwVol;
        ufx.moon = moon;
        ufx.snow = SubFX.Make(camGo.transform, SubFX.Kind.Snow, lib, new Vector3(0, 0, 4f), Quaternion.identity);

        EditorSceneManager.SaveScene(scene, ScenePath);
        var list = EditorBuildSettings.scenes.ToList();
        if (list.All(s => s.path != ScenePath)) list.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
    }

    // ================================================================== verification (batch)
    static void Verify()
    {
        EditorSceneManager.OpenScene(ScenePath);
        var subRoot = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).First(t => t.name == "Submarine" && t.parent == null);
        var T = subRoot.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
        foreach (var o in Object.FindObjectsByType<Openable>(FindObjectsSortMode.None))
            o.SetOpen(o.startOpen || o.name == "Hatch_Top_Lid", true);
        Physics.SyncTransforms();

        Vector3 hatch = subRoot.InverseTransformPoint(T["SP_Hatch_Interact"].position);
        Vector3 gangA = subRoot.InverseTransformPoint(T["SP_GangwayAttach"].position);
        float sy = Mathf.Sign(hatch.z), sx = Mathf.Sign(gangA.x);
        Vector3 BL(float x, float y, float z) => subRoot.TransformPoint(new Vector3(sx * x, z, sy * y));

        var cc = Object.FindFirstObjectByType<CharacterController>();
        float r = cc.radius, h = cc.height;
        int problems = 0;
        void Walk(string label, params Vector3[] pts)
        {
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1];
                Vector3 lift = Vector3.up * 0.36f;          // step offset: sills and steps are allowed
                Vector3 p0 = a + lift + Vector3.up * r, p1 = a + Vector3.up * (h - r);
                if (p1.y < p0.y) p1 = p0;
                Vector3 d = b - a;
                var hits = Physics.CapsuleCastAll(p0, p1, r * 0.95f, d.normalized, d.magnitude, ~(1 << 2), QueryTriggerInteraction.Ignore);
                foreach (var hit in hits)
                {
                    if (hit.distance <= 0f && hit.point == Vector3.zero) { Debug.LogWarning($"[Verify] {label} seg {i}: starts inside {PathOf(hit.collider.transform)}"); problems++; continue; }
                    Debug.LogWarning($"[Verify] {label} seg {i}: blocked by {PathOf(hit.collider.transform)} at {hit.point}");
                    problems++;
                }
                if (!Physics.Raycast(b + Vector3.up * 0.5f, Vector3.down, out var g, 1.0f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                { Debug.LogWarning($"[Verify] {label} pt {i + 1}: no ground under {b}"); problems++; }
            }
        }
        float fz = 0.62f;
        Walk("interior spine", BL(0, 8.6f, fz), BL(0, 6.9f, fz), BL(0, 4.7f, fz), BL(0, 3.3f, fz), BL(0, 1.0f, fz), BL(0, -2.3f, fz),
             BL(0, -4.0f, fz), BL(0, -5.3f, fz), BL(0, -8.6f, fz));
        Walk("kitchen", BL(0, 1.6f, fz), BL(-0.9f, 1.6f, fz), BL(-0.9f, 2.2f, fz));
        Walk("sleeping", BL(0, 2.0f, fz), BL(1.0f, 2.0f, fz), BL(1.0f, 0.5f, fz), BL(1.0f, 3.5f, fz));
        Walk("storage", BL(0, -1.5f, fz), BL(0.9f, -1.5f, fz));
        Walk("control", BL(0, 7.0f, fz), BL(-0.8f, 7.0f, fz), BL(-0.8f, 8.6f, fz), BL(0.8f, 8.6f, fz), BL(0.8f, 5.7f, fz), BL(-0.8f, 5.7f, fz));
        Walk("engine room", BL(0, -6.2f, fz), BL(0, -8.5f, fz));
        Walk("deck", BL(0, 0.0f, 4.32f), BL(0, 3.0f, 4.32f), BL(0, 3.4f, 4.32f));
        Walk("tower steps", BL(0, 3.3f, 4.32f), BL(0, 3.75f, 4.57f), BL(0, 4.1f, 4.82f), BL(0, 4.45f, 5.07f), BL(0, 4.9f, 5.32f));
        var gw = GameObject.Find("Gangway").transform;
        Walk("gangway", gw.position - gw.forward * (gw.localScale.z / 2 - 0.3f) + Vector3.up * 0.05f, BL(0.3f, 0f, 4.32f));

        // the island (canonical island coordinates: x across the pool toward the gangway side, y out to sea, z up)
        Vector3 latW = subRoot.TransformDirection(new Vector3(sx, 0, 0)), fwdW = subRoot.TransformDirection(new Vector3(0, 0, sy));
        Vector3 C(float x, float y, float z) => new Vector3(0, z, 0) + latW * x + fwdW * y + new Vector3(subRoot.position.x, 0, subRoot.position.z);
        const float D = 6.2f, TOPZ = 22.2f;
        var start = GameObject.Find("Spawn - Dock (start)").transform.position;
        Walk("dock: start to the pool edge and the front walkway", start, C(7.6f, -14f, D), C(7.6f, 15f, D), C(7.6f, 18f, D), C(0f, 18f, D));
        Walk("dock: to the gangway", start, C(7.6f, -14f, D), C(7.6f, Vector3.Dot(gw.position, fwdW), D), C(5.6f, Vector3.Dot(gw.position, fwdW), D + 0.1f));
        Walk("dock: into the hangar", start, C(-8f, -19f, D), C(-8f, -13.5f, D), C(-27f, -13.5f, D), C(-27f, -20f, D), C(-27f, -28f, D));
        Walk("dock: into the dive gear bay", C(-8f, -19f, D), C(-6f, -24.3f, D));
        Walk("dock: to the gear tent", start, C(8f, -21.5f, D), C(8f, -27.5f, D));
        Walk("dock: to the foot of the cliff stairs", start, C(4.2f, -20f, D), C(4.2f, -34.2f, D), C(6.0f, -34.2f, D));
        Walk("stairs up the cliff", C(6.0f, -34.2f, D), C(9f, -34.2f, D + 2f), C(12f, -34.2f, D + 4f), C(15f, -34.2f, D + 6f), C(18f, -34.2f, D + 8f),
             C(19.2f, -34.2f, D + 8f), C(19.2f, -36.4f, D + 8f), C(18f, -36.4f, D + 8f), C(15f, -36.4f, D + 10f), C(12f, -36.4f, D + 12f),
             C(9f, -36.4f, D + 14f), C(6f, -36.4f, TOPZ), C(4.5f, -37.2f, TOPZ), C(4.5f, -41f, TOPZ));
        var pad = GameObject.Find("Spawn - Helipad").transform.position;
        Walk("plateau to the helipad", C(4.5f, -41f, TOPZ), pad);

        // vertical: shaft from control room to above the hatch (hatch open)
        Vector3 s0 = BL(0, 6.02f, 0.7f) + Vector3.up * r, s1 = BL(0, 6.02f, 0.7f) + Vector3.up * (h - r);
        foreach (var hit in Physics.CapsuleCastAll(s0, s1, r * 0.95f, Vector3.up, 5.2f, ~(1 << 2), QueryTriggerInteraction.Ignore))
        { Debug.LogWarning($"[Verify] shaft: blocked by {PathOf(hit.collider.transform)} at {hit.point}"); problems++; }
        T["Hatch_Top_Lid"].GetComponent<Openable>().SetOpen(false, true);
        Physics.SyncTransforms();
        bool blocked = Physics.CapsuleCastAll(s0, s1, r * 0.95f, Vector3.up, 5.2f, ~(1 << 2), QueryTriggerInteraction.Ignore).Any(x => x.collider.name == "Hatch_Top_Lid");
        Debug.Log($"[Verify] closed hatch blocks the shaft: {blocked}");

        // the pose rig
        var pose = Object.FindFirstObjectByType<DiverPose>();
        pose.EnsureInit();
        Debug.Log($"[Verify] diver hand bone: {(pose.HandR ? pose.HandR.name : "MISSING")}, shoulder {(pose.ShoulderR ? pose.ShoulderR.name : "MISSING")}");
        if (!pose.HandR) problems++;
        Debug.Log($"[Verify] seats {Object.FindObjectsByType<Seat>(FindObjectsSortMode.None).Length}, tools {Object.FindObjectsByType<RepairTool>(FindObjectsSortMode.None).Length}, " +
                  $"damage points {Object.FindObjectsByType<DamagePoint>(FindObjectsSortMode.None).Length}");
        foreach (var d in Object.FindObjectsByType<DamagePoint>(FindObjectsSortMode.None))
        {
            // every damage spot must be reachable: something standable within reach
            Vector3 w = d.WorkPoint + d.transform.forward * 0.9f;
            bool inside = !d.exterior;
            if (inside && !Physics.Raycast(w, Vector3.down, out var g, 2.6f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                Debug.LogWarning($"[Verify] {d.name}: no floor near the work point");
            if (Physics.Linecast(d.WorkPoint + d.transform.forward * 0.06f, w, out var blk, ~(1 << 2), QueryTriggerInteraction.Ignore))
                Debug.LogWarning($"[Verify] {d.name}: work side blocked by {PathOf(blk.collider.transform)}");
        }

        // launching: moored in the pool, dive under the front walkway, then out to sea
        var sc = subRoot.GetComponent<SubmarineController>();
        Physics.SyncTransforms();
        if (sc.TestOverlap(out var ov)) { Debug.LogWarning($"[Verify] moored sub overlaps {PathOf(ov.transform)}"); problems++; }
        if (sc.TestSweep(fwdW, 30f, out var sh)) Debug.Log($"[Verify] at the surface the bow meets {PathOf(sh.collider.transform)} after {sh.distance:F1} m (dive first)");
        if (sc.TestSweep(-fwdW, 1.0f, out sh)) Debug.Log($"[Verify] astern: {PathOf(sh.collider.transform)} at {sh.distance:F2}");
        if (sc.TestSweep(Vector3.down, 13f, out sh)) { Debug.LogWarning($"[Verify] diving in the pool: hits {PathOf(sh.collider.transform)} after {sh.distance:F1} m"); problems++; }
        else Debug.Log("[Verify] diving in the launch pool: clear for 13 m");
        subRoot.position += Vector3.down * 13f;
        Physics.SyncTransforms();
        if (sc.TestSweep(fwdW, 140f, out sh)) { Debug.LogWarning($"[Verify] leaving the pool at 13 m: hits {PathOf(sh.collider.transform)} after {sh.distance:F1} m"); problems++; }
        else Debug.Log("[Verify] leaving the pool under the walkway at 13 m depth: clear for 140 m");
        subRoot.position += fwdW * 140f;
        Physics.SyncTransforms();
        if (sc.TestSweep(Vector3.down, 40f, out sh)) Debug.Log($"[Verify] 140 m out at 13 m depth: seabed {sh.distance:F1} m below the keel ({sh.collider.name})");
        Debug.Log($"[Verify] player height {h:F2} radius {r:F2}. Problems: {problems}");
    }

    static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;

    // ================================================================== preview renders (batch)
    static void RenderPreviews()
    {
        EditorSceneManager.OpenScene(ScenePath);
        var subRoot = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).First(t => t.name == "Submarine" && t.parent == null);
        var T = subRoot.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
        Vector3 hatch = subRoot.InverseTransformPoint(T["SP_Hatch_Interact"].position);
        Vector3 gangA = subRoot.InverseTransformPoint(T["SP_GangwayAttach"].position);
        float sy = Mathf.Sign(hatch.z), sx = Mathf.Sign(gangA.x);
        Vector3 BL(float x, float y, float z) => subRoot.TransformPoint(new Vector3(sx * x, z, sy * y));
        foreach (var o in Object.FindObjectsByType<Openable>(FindObjectsSortMode.None)) o.SetOpen(o.startOpen, true);

        var player = Object.FindFirstObjectByType<ThirdPersonDiverController>();
        var smrs = player.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (var smr in smrs) smr.forceMatrixRecalculationPerRender = true;
        var pose = player.GetComponent<DiverPose>();
        var holder = player.GetComponent<ToolHolder>();
        var clips = AssetDatabase.LoadAllAssetsAtPath(DiverFbx).OfType<AnimationClip>().ToList();
        var idle = clips.FirstOrDefault(c => c.name == "Idle");
        var walk = clips.FirstOrDefault(c => c.name == "Walk");
        var swim = clips.FirstOrDefault(c => c.name.Contains("Swim") && !c.name.Contains("Idle")) ?? clips.FirstOrDefault(c => c.name.Contains("Swim"));
        var cam = Camera.main;
        var uwVol = GameObject.Find("Post Processing - Underwater").GetComponent<Volume>();
        Color airFog = RenderSettings.fogColor; float airDensity = RenderSettings.fogDensity;
        Color amb0 = RenderSettings.ambientSkyColor, amb1 = RenderSettings.ambientEquatorColor;
        var moon = GameObject.Find("Sun (dusk)").GetComponent<Light>();
        float moon0 = moon.intensity;
        var damage = subRoot.GetComponentsInChildren<DamagePoint>(true);
        var tools = Object.FindObjectsByType<RepairTool>(FindObjectsSortMode.None);
        RepairTool Tool(ToolType t) => tools.First(x => x.type == t && x.name.StartsWith("Island_"));
        Directory.CreateDirectory("ArtSource/Previews");

        void Water(float amount, float depth, bool insideSub)
        {
            float dark = Mathf.Clamp01(depth / 80f);
            RenderSettings.fogColor = Color.Lerp(airFog, Color.Lerp(new Color(0.05f, 0.19f, 0.22f), new Color(0.01f, 0.045f, 0.06f), dark), amount);
            RenderSettings.fogDensity = Mathf.Lerp(airDensity, insideSub ? 0.016f : 0.024f, amount);
            float a = Mathf.Lerp(1f, Mathf.Lerp(1.0f, 0.55f, dark), amount);
            RenderSettings.ambientSkyColor = Color.Lerp(amb0, new Color(0.15f, 0.34f, 0.36f), amount * 0.85f) * a;
            RenderSettings.ambientEquatorColor = Color.Lerp(amb1, new Color(0.07f, 0.16f, 0.17f), amount * 0.8f) * a;
            moon.intensity = moon0 * Mathf.Lerp(1f, Mathf.Exp(-depth / 12f) * 0.8f, amount);
            uwVol.weight = amount * (insideSub ? 0.45f : 1f);
            cam.backgroundColor = RenderSettings.fogColor;
            cam.clearFlags = amount > 0.5f ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
        }

        void Pose(Vector3 pos, Vector3 look, AnimationClip clip, float t = 0.3f)
        {
            if (holder.Held) holder.Held.transform.position += Vector3.down * 500f;   // park the last tool
            player.transform.position = pos;
            var pl = look - pos; pl.y = 0;
            if (pl.sqrMagnitude > 0.001f) player.transform.rotation = Quaternion.LookRotation(pl);
            pose.right.active = pose.left.active = false; pose.seated = 0f;
            if (clip) clip.SampleAnimation(player.animator.gameObject, t);
        }

        void Shot(string file, Vector3 camPos, Vector3 look, float fov = 62f)
        {
            cam.transform.position = camPos;
            cam.transform.LookAt(look);
            cam.fieldOfView = fov;
            foreach (var smr in smrs) { smr.enabled = false; smr.enabled = true; }
            var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes($"ArtSource/Previews/{file}.png", tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Debug.Log("[SubSetup] preview " + file);
        }

        DamagePoint Nearest(Func<DamagePoint, bool> pick, Vector3 to) =>
            damage.Where(pick).OrderBy(d => (d.transform.position - to).sqrMagnitude).First();

        Vector3 latW = subRoot.TransformDirection(new Vector3(sx, 0, 0)), fwdW = subRoot.TransformDirection(new Vector3(0, 0, sy));
        Vector3 origin = new Vector3(subRoot.position.x, 0, subRoot.position.z);
        Vector3 C(float x, float y, float z) => origin + latW * x + fwdW * y + Vector3.up * z;
        const float D = 6.2f;
        var start = GameObject.Find("Spawn - Dock (start)").transform;
        holder.PreviewHold(Tool(ToolType.Wrench), null, 0f);
        if (holder.Held) holder.Held.transform.position += Vector3.down * 500f;

        // 1. the island from the sea, the concept's angle
        Pose(start.position, start.position + start.forward, idle);
        Shot("isl_overview", C(78f, 92f, 62f), C(-14f, -30f, 6f), 48);   // warm-up: the first render comes out before lighting settles
        Shot("isl_overview", C(78f, 92f, 62f), C(-14f, -30f, 6f), 48);
        Shot("isl_from_sea", C(-34f, 78f, 9f), C(-6f, -12f, 12f), 55);
        // 2. the launch pool with the sub moored and the gangway down; a diver at the pool edge
        var gw = GameObject.Find("Gangway").transform;
        Vector3 edge = C(6.4f, Vector3.Dot(gw.position - origin, fwdW) - 2.2f, D);
        Pose(edge, subRoot.position + Vector3.up * 5f, walk ?? idle, 0.25f);
        Shot("isl_launch_pool", C(15f, 27f, 15f), C(0f, -3f, 5f), 55);
        Shot("isl_pool_closeup", edge + latW * 3.2f + fwdW * 4.5f + Vector3.up * 2.6f, edge - latW * 2.5f - fwdW * 1.5f + Vector3.up * 1.2f, 60);
        // 3. the dock where the crew gathers: hangar, dive-gear building, tent
        Pose(start.position, C(-6f, -26f, D), idle);
        Shot("isl_dock", C(16f, -4f, 10f), C(-16f, -27f, 9f), 62);
        // 4. inside the hangar and the gear bay
        Pose(C(-25.5f, -24f, D), C(-30f, -31f, D), idle);
        Shot("isl_hangar_inside", C(-24f, -16.6f, 9.0f), C(-28f, -31f, 7.4f), 64);
        Pose(C(-5f, -24.2f, D), C(-6f, -33f, D), idle);
        Shot("isl_gear_bay", C(-2.6f, -17.6f, 9.0f), C(-6.2f, -31f, 7.6f), 60);
        // 5. the stairs up the cliff, the helipad and the lighthouse
        Pose(C(9f, -34.2f, D + 4f), C(15f, -34.2f, D + 8f), walk ?? idle, 0.1f);
        Shot("isl_cliff_stairs", C(30f, -15f, 17f), C(8f, -36f, 14f), 58);
        Pose(C(-8f, -56f, 22.45f), C(-8f, -62f, 22.45f), idle);
        Shot("isl_helipad", C(-34f, -40f, 34f), C(10f, -68f, 26f), 58);

        // 6. leaving: the sub dives in the pool and slips out under the walkway
        player.transform.position += Vector3.down * 600f;
        subRoot.position = C(0f, 13f, 5.2f - 3.45f - 13f);
        Physics.SyncTransforms();
        Water(1f, 13f, false);
        Shot("isl_dive_out", C(7f, 31f, -6f), C(0f, 14f, -7.5f), 70);
        // 7. out in open water at 18 m with the flood lights and their beams, seen from the chase camera
        subRoot.position = C(0f, 90f, 5.2f - 3.45f - 18f);
        Physics.SyncTransforms();
        var subCtl = subRoot.GetComponent<SubmarineController>();
        foreach (var b in subCtl.beams) b.enabled = true;
        Water(1f, 18f, false);
        Shot("isl_sub_lights", C(-14f, 90f - 12f, 5.2f - 3.45f - 18f + 9f), C(0f, 90f + 22f, 5.2f - 3.45f - 22f), 62);
        Shot("isl_sub_chase", C(0f, 90f - 20f, 5.2f - 3.45f - 18f + 10.5f), C(0f, 90f + 24f, 5.2f - 3.45f - 21f), 60);
        foreach (var b in subCtl.beams) b.enabled = false;
        Water(0f, 0f, false);

        // 8. weapons: the cage in the sub's storage room (door open), then the diver holding the harpoon rifle
        var wh = player.GetComponent<IntoTheAbyss.Weapons.WeaponHolder>();
        var allW = Object.FindObjectsByType<IntoTheAbyss.Weapons.Weapon>(FindObjectsSortMode.None);
        IntoTheAbyss.Weapons.Weapon Wpn(IntoTheAbyss.Weapons.WeaponType t) => allW.First(x => x.type == t);
        subRoot.position = new Vector3(origin.x, 5.2f - subCtl.draft, origin.z);
        Physics.SyncTransforms();
        T["Weapon_Cage_Door"].GetComponent<Openable>().SetOpen(true, true);
        Shot("wpn_cage", BL(-0.7f, -2.2f, 1.9f), BL(2.0f, -3.75f, 1.15f), 70);
        Shot("wpn_cage_close", BL(0.85f, -2.75f, 1.75f), BL(2.1f, -3.8f, 1.15f), 62);
        Vector3 dockPos = C(7.6f, 6f, D);
        Pose(dockPos, C(0f, 50f, 4f), idle);
        wh.PreviewAim(Wpn(IntoTheAbyss.Weapons.WeaponType.HarpoonRifle), C(-2f, 50f, 5f));
        Shot("wpn_diver_harpoon", dockPos + fwdW * 2.3f + latW * 1.5f + Vector3.up * 1.6f, dockPos + Vector3.up * 1.15f - latW * 0.1f, 50);
        Pose(dockPos, C(0f, 50f, 4f), idle);
        wh.PreviewAim(Wpn(IntoTheAbyss.Weapons.WeaponType.PulseShotgun), C(-2f, 50f, 5f));
        Shot("wpn_diver_shotgun", dockPos + fwdW * 2.0f - latW * 1.4f + Vector3.up * 1.5f, dockPos + Vector3.up * 1.15f, 50);

        // 9. the underwater world, one look per depth zone (fog and light as the game sets them there)
        var dzs = Object.FindFirstObjectByType<IntoTheAbyss.World.DepthZones>();
        IntoTheAbyss.World.DepthZones.Main = dzs;
        var groundAmb = RenderSettings.ambientGroundColor;
        void ZoneLook(Vector3 p)
        {
            var lk = IntoTheAbyss.World.DepthZones.LookAt(p);
            float depth = Mathf.Max(0f, 5.2f - p.y);
            RenderSettings.fogColor = lk.fog;
            RenderSettings.fogDensity = lk.fogDensity;
            RenderSettings.ambientSkyColor = Color.Lerp(amb0, new Color(0.15f, 0.34f, 0.36f), 0.85f) * lk.ambient;
            RenderSettings.ambientEquatorColor = Color.Lerp(amb1, new Color(0.12f, 0.27f, 0.29f), 0.8f) * lk.ambient;
            RenderSettings.ambientGroundColor = Color.Lerp(groundAmb, new Color(0.05f, 0.12f, 0.13f), 1f) * lk.ambient;
            moon.intensity = moon0 * lk.sun * Mathf.Max(0.3f, Mathf.Exp(-depth / 120f));
            uwVol.weight = 1f;
            cam.backgroundColor = lk.fog;
            cam.clearFlags = CameraClearFlags.SolidColor;
        }
        foreach (var b in subCtl.beams) b.enabled = true;
        // zone 1: the diver with the harpoon rifle at a practice target in the kelp shallows
        var target = Object.FindObjectsByType<IntoTheAbyss.Weapons.PracticeTarget>(FindObjectsSortMode.None).OrderBy(t => t.name).First();
        Vector3 tp = target.body.position + Vector3.up * 0.7f;
        Vector3 away = Vector3.ProjectOnPlane(target.transform.forward, Vector3.up).normalized;
        Vector3 diver = tp + away * 7f + Vector3.down * 1.3f;
        subRoot.position = C(6f, 70f, -14f);
        Physics.SyncTransforms();
        Pose(diver, tp, swim ?? idle, 0.4f);
        wh.PreviewAim(Wpn(IntoTheAbyss.Weapons.WeaponType.HarpoonRifle), tp);
        ZoneLook(diver);
        Vector3 rightOf = Vector3.Cross(Vector3.up, (tp - diver).normalized);
        Shot("uw_zone1_target", diver - (tp - diver).normalized * 3.2f + rightOf * 1.3f + Vector3.up * 1.9f, tp + Vector3.down * 0.4f, 62);
        player.transform.position += Vector3.down * 600f;
        if (wh.Held) wh.Held.transform.position += Vector3.down * 600f;
        Shot("uw_zone1_kelp", C(-70f, 95f, -16f), C(-20f, 150f, -20f), 66);
        subRoot.SetPositionAndRotation(C(-8f, 140f, -15f), Quaternion.LookRotation(fwdW));
        Physics.SyncTransforms();
        Shot("uw_zone1_sub", C(-30f, 115f, -9f), C(-8f, 145f, -16f), 62);
        {
            // the new panoramic front window: from the pilot's seat, and the bow from outside with its two lamps
            var pilotSeat = Object.FindObjectsByType<Seat>(FindObjectsSortMode.None).FirstOrDefault(s => s.pilot);
            ZoneLook(subRoot.position);
            if (pilotSeat && pilotSeat.cockpitView)
            {
                var cv = pilotSeat.cockpitView;
                foreach (var bm in subCtl.beams) bm.enabled = false;     // as in the game: no cones from inside
                Shot("sub_window_view", cv.position, cv.position + cv.forward * 20f, 75);
                foreach (var bm in subCtl.beams) bm.enabled = true;
            }
            Vector3 bow = subRoot.position + subRoot.forward * 9f + Vector3.up * 1.5f;
            Shot("sub_bow_front", bow + subRoot.forward * 9f + subRoot.right * 4f + Vector3.up * 1.5f, bow, 60);
        }
        // zones 2 and 3: the sub at the F10 / F11 / F12 spots
        string[] names = { "uw_zone2_wreck", "uw_zone2_station", "uw_zone3_trench" };
        var uwWorld = GameObject.Find("Underwater World").transform;
        Vector3 PropCentre(string n) => uwWorld.GetComponentsInChildren<Transform>(true).First(t => t.name == n).GetComponent<Renderer>().bounds.center;
        for (int i = 0; i < dzs.subSpots.Length && i < names.Length; i++)
        {
            var spot = dzs.subSpots[i];
            subRoot.SetPositionAndRotation(spot.position, Quaternion.Euler(0, spot.eulerAngles.y, 0));
            Physics.SyncTransforms();
            ZoneLook(spot.position);
            Vector3 f = spot.forward, side = Vector3.Cross(Vector3.up, f);
            Vector3 look = i == 0 ? PropCentre("Wreck_Sub") : i == 1 ? PropCentre("Station_Ruin") : spot.position + f * 60f + Vector3.down * 35f;
            Vector3 camP = spot.position - f * 16f + Vector3.up * 6f + side * 10f;
            Shot(names[i], camP, Vector3.Lerp(spot.position, look, 0.75f), 70);
        }

        // 10. the sea monsters: both sheets lined up (scaled to the same size), then some of them where they live
        var mPrefabs = Object.FindFirstObjectByType<IntoTheAbyss.Monsters.MonsterSpawner>().prefabs;
        var shown = new List<GameObject>();
        IntoTheAbyss.Monsters.Monster Put(string id, Vector3 pos, Vector3 facing, float scale = 1f, float jawOpen = 0.6f)
        {
            var pf = mPrefabs.First(p => p.species == id);
            var g = (GameObject)PrefabUtility.InstantiatePrefab(pf.gameObject);
            g.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(facing.sqrMagnitude > 1e-4f ? facing : Vector3.forward));
            g.transform.localScale = Vector3.one * scale;
            var mon = g.GetComponent<IntoTheAbyss.Monsters.Monster>();
            foreach (var j in mon.joints)
            {
                if (j.anim == "jaw") j.t.localRotation = Quaternion.Euler(32f * jawOpen, 0, 0);
                else if (j.anim == "tail") j.t.localRotation = Quaternion.Euler(0, 12f * Mathf.Sin(j.i * 1.1f + 1f), 0);
                else if (j.anim == "seg") j.t.localRotation = Quaternion.Euler(0, 9f * Mathf.Sin(j.i * 0.55f + 0.5f), 0);
                else if (j.anim == "tent") j.t.localRotation = Quaternion.Euler(9f * Mathf.Sin(j.k * 0.9f - j.i * 0.8f), 0, 7f * Mathf.Sin(j.k * 1.7f - j.i * 0.6f));
            }
            shown.Add(g);
            return mon;
        }
        Bounds RB(GameObject g) { var rs = g.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b; }
        void Gallery(string file, int sheet, int cols)
        {
            var ids = IntoTheAbyss.Monsters.SpeciesInfo.All.Values.Where(v => v.sheet == sheet).Select(v => v.id).ToList();
            int rows = (ids.Count + cols - 1) / cols;
            const float cell = 3.4f;
            Vector3 D = latW, R = Vector3.Cross(Vector3.up, D);
            Vector3 centre = C(0f, 120f, 160f);
            for (int k = 0; k < ids.Count; k++)
            {
                var info = IntoTheAbyss.Monsters.SpeciesInfo.Get(ids[k]);
                Vector3 face = Quaternion.AngleAxis(-28f, Vector3.up) * R;
                var mon = Put(ids[k], centre, face, 1f, 0.7f);
                if (mon.upright) mon.transform.rotation = Quaternion.LookRotation(-D * 0.8f + R * 0.6f);
                Physics.SyncTransforms();
                var b = RB(mon.gameObject);
                float sc = 2.7f / Mathf.Max(b.size.x, b.size.y, b.size.z);
                mon.transform.localScale = Vector3.one * sc;
                b = RB(mon.gameObject);
                Vector3 cellC = centre + R * ((k % cols) - (cols - 1) / 2f) * cell + Vector3.up * (((rows - 1) / 2f) - k / cols) * cell;
                mon.transform.position += cellC - b.center;
            }
            ZoneLook(C(0f, 100f, -12f));
            RenderSettings.fogDensity = 0.004f;
            cam.orthographic = true;
            cam.orthographicSize = Mathf.Max(rows * cell / 2f, cols * cell / 2f * 9f / 16f) * 1.06f;
            Shot(file, centre - D * 40f, centre, 60);
            cam.orthographic = false;
            foreach (var g in shown) Object.DestroyImmediate(g);
            shown.Clear();
        }
        Gallery("mon_sheet1_zone12", 1, 3);
        Gallery("mon_sheet2_zone3", 2, 4);

        // zone 1: the diver with the harpoon rifle facing a Rustjaw, a Slatefin school passing behind
        {
            Vector3 dv = diver + Vector3.up * 1f;
            Vector3 toT = Vector3.ProjectOnPlane(tp - dv, Vector3.up).normalized;
            Vector3 rj = dv + toT * 5.5f + Vector3.up * 0.6f;
            Pose(dv, rj, swim ?? idle, 0.4f);
            wh.PreviewAim(Wpn(IntoTheAbyss.Weapons.WeaponType.HarpoonRifle), rj);
            Put("Rustjaw", rj, -toT + Vector3.Cross(Vector3.up, toT) * 0.5f, 1f, 0.9f);
            Vector3 sr = Vector3.Cross(Vector3.up, toT);
            for (int k = 0; k < 5; k++)
                Put("Slatefin", dv + toT * (11f + k * 0.9f) + sr * (-4f + k * 1.6f) + Vector3.up * (2.2f + (k % 2) * 0.8f), sr, 1f, 0.2f);
            Put("LanternJelly", dv + toT * 9f - sr * 5f + Vector3.up * 3.5f, toT, 1f);
            ZoneLook(dv);
            Shot("mon_zone1_hunt", dv - toT * 3.4f + sr * 1.4f + Vector3.up * 1.6f, rj + Vector3.down * 0.3f, 62);
            foreach (var g in shown) Object.DestroyImmediate(g);
            shown.Clear();
            player.transform.position += Vector3.down * 600f;
            if (wh.Held) wh.Held.transform.position += Vector3.down * 600f;
        }
        // zone 2: a big Gillshark and a Gulper at the wreck
        {
            var spot = dzs.subSpots[0];
            subRoot.SetPositionAndRotation(spot.position, Quaternion.Euler(0, spot.eulerAngles.y, 0));
            Physics.SyncTransforms();
            Vector3 f = spot.forward, side = Vector3.Cross(Vector3.up, f);
            Put("Gillshark", spot.position + f * 14f + side * 7f + Vector3.up * 2f, -side * 0.7f - f * 0.6f, IntoTheAbyss.Monsters.SpeciesInfo.Zone2Scale, 0.8f);
            Put("Gulper", spot.position + f * 34f - side * 8f + Vector3.up * 5f, side + f * 0.3f, IntoTheAbyss.Monsters.SpeciesInfo.Zone2Scale, 0.5f);
            Put("LampSquid", spot.position + f * 6f - side * 9f + Vector3.up * 4f, f, IntoTheAbyss.Monsters.SpeciesInfo.Zone2Scale, 0.5f);
            ZoneLook(spot.position);
            Shot("mon_zone2_wreck", spot.position - f * 14f + Vector3.up * 5f + side * 9f, spot.position + f * 16f + Vector3.up * 2f, 68);
            foreach (var g in shown) Object.DestroyImmediate(g);
            shown.Clear();
        }
        // zone 3: the Bone Whale in the sub's lights, a Rib Serpent and the Deep Kraken in the dark of the trench
        {
            var spot = dzs.subSpots[2];
            subRoot.SetPositionAndRotation(spot.position, Quaternion.Euler(0, spot.eulerAngles.y, 0));
            Physics.SyncTransforms();
            Vector3 f = spot.forward, side = Vector3.Cross(Vector3.up, f);
            Put("BoneWhale", spot.position + f * 36f + side * 20f + Vector3.up * 3f, -f * 0.5f - side * 0.85f, 1f, 0.9f);
            Put("RibSerpent", spot.position + f * 30f - side * 26f + Vector3.up * 14f, side + f * 0.2f, 1f, 0.7f);
            ZoneLook(spot.position);
            Shot("mon_zone3_bonewhale", spot.position - f * 12f + Vector3.up * 5f - side * 6f, spot.position + f * 30f + side * 14f + Vector3.up * 3f, 70);
            foreach (var g in shown) Object.DestroyImmediate(g);
            shown.Clear();
            Put("DeepKraken", spot.position + f * 30f + Vector3.up * 2f, -f, 1f);
            Put("HollowWarden", spot.position + f * 22f + side * 16f + Vector3.up * 8f, -f - side, 1f);
            ZoneLook(spot.position);
            Shot("mon_zone3_kraken", spot.position - f * 14f + Vector3.up * 3f - side * 6f, spot.position + f * 26f + Vector3.up * 4f, 70);
            foreach (var g in shown) Object.DestroyImmediate(g);
            shown.Clear();
        }
        foreach (var b in subCtl.beams) b.enabled = false;
        RenderSettings.ambientGroundColor = groundAmb;
        Water(0f, 0f, false);
        Water(0f, 0f, false);
    }
}
