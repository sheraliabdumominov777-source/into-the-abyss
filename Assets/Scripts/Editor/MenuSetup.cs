using System;
using System.IO;
using System.Linq;
using IntoTheAbyss.Characters;
using IntoTheAbyss.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the main menu scene (Assets/Scenes/MainMenu.unity): the giant maw backdrop, rocks, the diver seen from
/// behind, fog and light; the menu itself is made by <see cref="MainMenu"/> at runtime. Also sets the build scene
/// list (menu first) and the player settings multiplayer needs (run in background).
/// Batch: Unity.exe -batchmode -projectPath . -executeMethod MenuSetup.RunBatch -quit
/// </summary>
public static class MenuSetup
{
    const string ScenePath = "Assets/Scenes/MainMenu.unity";
    const string GameScene = "Assets/Scenes/SubmarineTest.unity";
    const string BackdropFbx = "Assets/Art/Menu/MenuBackdrop.fbx";
    const string MatDir = "Assets/Art/Menu/Materials";
    const string DiverPrefab = "Assets/Art/Characters/Diver/Diver.prefab";

    /// <summary>Everything: the game world (SubmarineSetup), then the menu, then a menu preview picture.</summary>
    public static void RunBatch()
    {
        try
        {
            SubmarineSetup.RunBatch();
            Setup();
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("[MenuSetup] FAILED " + e);
            EditorApplication.Exit(1);
        }
    }

    /// <summary>Only the menu (faster when the game world is already built).</summary>
    public static void RunMenuOnly()
    {
        try { Setup(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogError("[MenuSetup] FAILED " + e); EditorApplication.Exit(1); }
    }

    [MenuItem("Into The Abyss/Setup Main Menu")]
    public static void Setup()
    {
        ImportUiSprites();
        ConfigureBackdrop();
        BuildScene();
        ConfigureProject();
        AssetDatabase.SaveAssets();
        Debug.Log("[MenuSetup] Done.");
    }

    // ================================================================== sprites
    static void ImportUiSprites()
    {
        foreach (var path in Directory.GetFiles("Assets/Resources/UI", "*.png").Select(p => p.Replace('\\', '/')))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) continue;
            if (UiSpriteImport.Apply(ti)) ti.SaveAndReimport();
        }
    }

    // ================================================================== backdrop model
    static Material Mat(string name, Color c, float smooth, Color? emission = null)
    {
        Directory.CreateDirectory(MatDir);
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Cull", 0f);          // backdrop pieces are seen from both sides
        m.doubleSidedGI = true;
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static void ConfigureBackdrop()
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(BackdropFbx);
        if (mi == null) throw new Exception("Missing " + BackdropFbx + " (run ArtSource/Menu/build_menu_backdrop.py)");
        var mats = new (string, Material)[]
        {
            ("MB_Shell", Mat("MB_Shell", new Color(0.17f, 0.27f, 0.32f), 0.25f)),
            ("MB_Plate", Mat("MB_Plate", new Color(0.24f, 0.34f, 0.39f), 0.3f)),
            ("MB_Rust", Mat("MB_Rust", new Color(0.45f, 0.24f, 0.13f), 0.1f)),
            ("MB_Mouth", Mat("MB_Mouth", new Color(0.015f, 0.03f, 0.045f), 0.1f)),
            ("MB_Gum", Mat("MB_Gum", new Color(0.1f, 0.12f, 0.15f), 0.2f)),
            ("MB_Tooth", Mat("MB_Tooth", new Color(0.36f, 0.43f, 0.46f), 0.35f)),
            ("MB_Eye", Mat("MB_Eye", new Color(1f, 0.72f, 0.12f), 0.6f, new Color(1f, 0.62f, 0.08f) * 3.5f)),
            ("MB_Tentacle", Mat("MB_Tentacle", new Color(0.14f, 0.23f, 0.28f), 0.3f)),
            ("MB_Rock", Mat("MB_Rock", new Color(0.16f, 0.2f, 0.24f), 0.1f)),
            ("MB_RockTop", Mat("MB_RockTop", new Color(0.25f, 0.3f, 0.34f), 0.15f)),
            ("MB_Floor", Mat("MB_Floor", new Color(0.09f, 0.16f, 0.19f), 0.05f)),
        };
        bool changed = false;
        if (mi.materialImportMode != ModelImporterMaterialImportMode.ImportStandard) { mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; changed = true; }
        foreach (var (n, m) in mats)
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), n);
            mi.AddRemap(id, m);
            changed = true;
        }
        if (!mi.isReadable) { mi.isReadable = true; changed = true; }
        if (changed) mi.SaveAndReimport();
    }

    // ================================================================== the scene
    static void BuildScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var fog = new Color(0.07f, 0.29f, 0.34f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = fog;
        RenderSettings.fogDensity = 0.0135f;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.34f, 0.62f, 0.66f);
        RenderSettings.ambientEquatorColor = new Color(0.16f, 0.34f, 0.38f);
        RenderSettings.ambientGroundColor = new Color(0.03f, 0.07f, 0.09f);
        RenderSettings.skybox = null;

        // camera: low, behind the diver, looking up at the maw
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = fog;
        cam.fieldOfView = 52f;
        cam.nearClipPlane = 0.1f; cam.farClipPlane = 300f;
        camGo.AddComponent<AudioListener>();
        camGo.transform.position = new Vector3(-0.4f, 1.5f, -4.4f);
        camGo.transform.rotation = Quaternion.LookRotation(new Vector3(1.8f, 6.2f, 30f) - camGo.transform.position);

        // light from the surface + a back light on the diver
        var sun = new GameObject("Surface Light").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(0.55f, 0.85f, 0.95f);
        sun.intensity = 1.6f;
        sun.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(62f, -20f, 0f);
        var rim = new GameObject("Diver Rim Light").AddComponent<Light>();
        rim.type = LightType.Spot; rim.color = new Color(0.6f, 0.9f, 1f); rim.intensity = 30f; rim.range = 14f; rim.spotAngle = 50f;
        rim.transform.position = new Vector3(3.5f, 5.5f, 4.5f);
        rim.transform.rotation = Quaternion.LookRotation(new Vector3(1.3f, 1f, 0f) - rim.transform.position);

        // the backdrop
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(BackdropFbx);
        var bd = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        bd.name = "Menu Backdrop";
        PrefabUtility.UnpackPrefabInstance(bd, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        var maw = bd.transform.Find("MenuMaw");
        var rocks = bd.transform.Find("MenuRocks");
        foreach (var r in bd.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;

        // maw: far out, turned so the teeth face the camera
        maw.SetParent(null, true);
        maw.localScale = Vector3.one * 1.4f;
        maw.position = new Vector3(8.5f, 3.2f, 46f);
        var shellB = Bounds(maw.Find("Maw_Shell"));
        var teethB = Bounds(maw.Find("Maw_Teeth"));
        Vector3 facing = teethB.center - shellB.center; facing.y = 0;
        Vector3 toCam = camGo.transform.position - maw.position; toCam.y = 0;
        maw.rotation = Quaternion.FromToRotation(facing.normalized, toCam.normalized) * maw.rotation;

        // rocks: the diver's ledge just in front of the camera
        rocks.SetParent(null, true);
        rocks.position = new Vector3(1.4f, 0f, 0.6f);
        foreach (var mf in rocks.GetComponentsInChildren<MeshFilter>()) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        Object.DestroyImmediate(bd);

        // the eyes glow
        var eyesR = maw.Find("Maw_Eyes")?.GetComponent<Renderer>();
        var eyeLights = new System.Collections.Generic.List<Light>();
        if (eyesR)
        {
            var eb = eyesR.bounds;
            foreach (float side in new[] { -1f, 1f })
            {
                var l = new GameObject("Eye Light").AddComponent<Light>();
                l.type = LightType.Point; l.color = new Color(1f, 0.7f, 0.2f); l.intensity = 40f; l.range = 16f; l.shadows = LightShadows.None;
                l.transform.SetParent(maw, true);
                l.transform.position = eb.center + maw.right * side * eb.extents.x * 0.75f - (maw.position - camGo.transform.position).normalized * 2f;
                eyeLights.Add(l);
            }
        }
        // a cold light into the mouth so the teeth read
        var mouthL = new GameObject("Mouth Light").AddComponent<Light>();
        mouthL.type = LightType.Spot; mouthL.color = new Color(0.5f, 0.8f, 0.9f); mouthL.intensity = 120f; mouthL.range = 60f; mouthL.spotAngle = 40f;
        mouthL.transform.position = camGo.transform.position + Vector3.up * 8f;
        mouthL.transform.rotation = Quaternion.LookRotation(teethB.center - mouthL.transform.position);
        mouthL.transform.SetParent(maw, true);

        // the diver, from behind, on the ledge
        var diverPf = AssetDatabase.LoadAssetAtPath<GameObject>(DiverPrefab);
        var diver = (GameObject)PrefabUtility.InstantiatePrefab(diverPf);
        diver.name = "Menu Diver";
        Vector3 dp = new Vector3(1.3f, 6f, 0.4f);
        Physics.SyncTransforms();
        if (Physics.Raycast(dp, Vector3.down, out var hit, 20f)) dp = hit.point; else dp.y = 0.3f;
        diver.transform.position = dp;
        diver.transform.rotation = Quaternion.LookRotation(new Vector3(maw.position.x - dp.x, 0, maw.position.z - dp.z) * 0.3f + Vector3.forward);
        var anim = diver.GetComponentInChildren<Animator>();
        if (anim) anim.applyRootMotion = false;

        // the menu
        var menuGo = new GameObject("Menu");
        menuGo.AddComponent<MainMenu>();
        var ms = menuGo.AddComponent<MenuScene>();
        ms.cam = cam;
        ms.maw = maw;
        ms.eyes = eyesR;
        ms.eyeLights = eyeLights.ToArray();
        ms.diver = diver.GetComponentInChildren<DiverAppearance>();
        ms.tentacles = maw.Cast<Transform>().Where(t => t.name.StartsWith("Tentacle")).ToArray();

        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[MenuSetup] scene saved: diver at {dp}, maw at {maw.position}, {ms.tentacles.Length} tentacles");

        Preview(cam);
    }

    static Bounds Bounds(Transform t)
    {
        var rs = t ? t.GetComponentsInChildren<Renderer>() : new Renderer[0];
        if (rs.Length == 0) return new Bounds(t ? t.position : Vector3.zero, Vector3.one);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static void Preview(Camera cam)
    {
        var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        Directory.CreateDirectory("ArtSource/Previews");
        File.WriteAllBytes("ArtSource/Previews/menu_backdrop.png", tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
    }

    // ================================================================== project
    static void ConfigureProject()
    {
        // build list: menu first, then the game; other scenes stay listed but off
        var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath && s.path != GameScene)
            .Select(s => new EditorBuildSettingsScene(s.path, false)).ToList();
        list.Insert(0, new EditorBuildSettingsScene(GameScene, true));
        list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();

        PlayerSettings.runInBackground = true;        // a host in the background keeps the world running
        PlayerSettings.visibleInBackground = true;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.forceSingleInstance = false;     // several copies on one PC for testing
        if (PlayerSettings.bundleVersion == "0.1.0") PlayerSettings.bundleVersion = "1.0";
        Debug.Log("[MenuSetup] build scenes: " + string.Join(", ", EditorBuildSettings.scenes.Select(s => $"{Path.GetFileNameWithoutExtension(s.path)}{(s.enabled ? "" : " (off)")}")));
    }
}

/// <summary>Menu art in Assets/Resources/UI imports as crisp sprites; plates and panels get 9-slice borders.</summary>
public class UiSpriteImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/UI/")) return;
        Apply((TextureImporter)assetImporter);
    }

    /// <summary>Returns true if something changed.</summary>
    public static bool Apply(TextureImporter ti)
    {
        string n = Path.GetFileNameWithoutExtension(ti.assetPath);
        Vector4 border = Vector4.zero;
        if (n.StartsWith("plate_")) border = new Vector4(24, 24, 24, 24);
        else if (n == "panel") border = new Vector4(36, 36, 36, 36);
        else if (n == "field") border = new Vector4(14, 14, 14, 14);
        bool changed = ti.textureType != TextureImporterType.Sprite || ti.spriteBorder != border || ti.mipmapEnabled
                       || ti.textureCompression != TextureImporterCompression.Uncompressed || ti.spriteImportMode != SpriteImportMode.Single;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.spriteBorder = border;
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.filterMode = FilterMode.Bilinear;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.npotScale = TextureImporterNPOTScale.None;
        return changed;
    }
}
