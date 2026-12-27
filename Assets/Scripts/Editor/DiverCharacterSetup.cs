using System.IO;
using System.Linq;
using IntoTheAbyss.Characters;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Sets up the diver character from Assets/Art/Characters/Diver/Diver.fbx:
/// import settings, URP materials, animator controller, prefab and a showcase scene.
/// Menu: Into The Abyss/Setup Diver Character. Batch: -executeMethod DiverCharacterSetup.RunBatch
/// </summary>
public static class DiverCharacterSetup
{
    const string Root = "Assets/Art/Characters/Diver";
    const string Fbx = Root + "/Diver.fbx";
    const string MatDir = Root + "/Materials";
    const string ControllerPath = Root + "/Diver.controller";
    const string PrefabPath = Root + "/Diver.prefab";
    const string ScenePath = "Assets/Scenes/CharacterShowcase.unity";
    static readonly string[] Clips = { "Idle", "Walk", "Run", "SwimIdle", "Swim", "Wave" };

    [MenuItem("Into The Abyss/Setup Diver Character")]
    public static void Setup()
    {
        var mats = CreateMaterials();
        ConfigureImporter(mats);
        var controller = CreateController();
        var prefab = CreatePrefab(controller);
        CreateShowcaseScene(prefab);
        AssetDatabase.SaveAssets();
        Debug.Log("[DiverSetup] Done.");
    }

    public static void RunBatch()
    {
        Setup();
        RenderPreview();
    }

    // ------------------------------------------------------------------ materials
    static System.Collections.Generic.Dictionary<string, Material> CreateMaterials()
    {
        Directory.CreateDirectory(MatDir);
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        var defs = new (string name, string hex, float smooth, float metal, float emission, bool isUnlit)[]
        {
            ("M_Suit",    "1F5FD9", 0.35f, 0f,   0f,   false),
            ("M_Dark",    "1B1C24", 0.12f, 0f,   0f,   false),
            ("M_Accent",  "F5C21B", 0.45f, 0f,   0f,   false),
            ("M_Visor",   "1E6BFF", 0.95f, 0.1f, 0.35f, false),
            ("M_Metal",   "8E949E", 0.65f, 0.8f, 0f,   false),
            ("M_Screen",  "3FD6FF", 0.8f,  0f,   2.2f, false),
            ("M_Tank",    "F5C21B", 0.55f, 0f,   0f,   false),
            ("M_Outline", "05060A", 0f,    0f,   0f,   true),
        };
        var result = new System.Collections.Generic.Dictionary<string, Material>();
        foreach (var d in defs)
        {
            string path = $"{MatDir}/{d.name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(d.isUnlit ? unlit : lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = d.isUnlit ? unlit : lit;
            ColorUtility.TryParseHtmlString("#" + d.hex, out var c);
            m.SetColor("_BaseColor", c);
            if (!d.isUnlit)
            {
                m.SetFloat("_Smoothness", d.smooth);
                m.SetFloat("_Metallic", d.metal);
                if (d.emission > 0)
                {
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    m.SetColor("_EmissionColor", c * d.emission);
                }
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            result[d.name] = m;
        }
        return result;
    }

    // ------------------------------------------------------------------ importer
    static void ConfigureImporter(System.Collections.Generic.Dictionary<string, Material> mats)
    {
        var imp = (ModelImporter)AssetImporter.GetAtPath(Fbx);
        imp.globalScale = 1f;
        imp.bakeAxisConversion = true;
        imp.importCameras = false;
        imp.importLights = false;
        imp.importBlendShapes = false;
        imp.animationType = ModelImporterAnimationType.Generic;
        imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        foreach (var kv in mats)
            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        imp.SaveAndReimport();

        var clips = imp.defaultClipAnimations;
        foreach (var c in clips)
        {
            string shortName = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
            c.name = shortName;
            c.loopTime = true;
            c.loopPose = false;
            c.lockRootRotation = c.lockRootHeightY = c.lockRootPositionXZ = true;
        }
        imp.clipAnimations = clips;
        imp.SaveAndReimport();
        Debug.Log("[DiverSetup] Clips: " + string.Join(", ", clips.Select(c => $"{c.name} ({c.lastFrame - c.firstFrame}f)")));
    }

    static AnimationClip Clip(string name) =>
        AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>().First(c => c.name == name);

    // ------------------------------------------------------------------ animator
    static AnimatorController CreateController()
    {
        AssetDatabase.DeleteAsset(ControllerPath);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.AddParameter("Underwater", AnimatorControllerParameterType.Bool);
        ac.AddParameter("Wave", AnimatorControllerParameterType.Trigger);
        var sm = ac.layers[0].stateMachine;

        var ground = ac.CreateBlendTreeInController("Ground", out var groundTree, 0);
        groundTree.blendParameter = "Speed";
        groundTree.AddChild(Clip("Idle"), 0f);
        groundTree.AddChild(Clip("Walk"), 0.5f);
        groundTree.AddChild(Clip("Run"), 1f);

        var water = ac.CreateBlendTreeInController("Water", out var waterTree, 0);
        waterTree.blendParameter = "Speed";
        waterTree.AddChild(Clip("SwimIdle"), 0f);
        waterTree.AddChild(Clip("Swim"), 1f);

        var wave = sm.AddState("Wave");
        wave.motion = Clip("Wave");
        sm.defaultState = ground;

        var t = ground.AddTransition(water); t.hasExitTime = false; t.duration = 0.35f;
        t.AddCondition(AnimatorConditionMode.If, 0, "Underwater");
        t = water.AddTransition(ground); t.hasExitTime = false; t.duration = 0.35f;
        t.AddCondition(AnimatorConditionMode.IfNot, 0, "Underwater");
        t = ground.AddTransition(wave); t.hasExitTime = false; t.duration = 0.15f;
        t.AddCondition(AnimatorConditionMode.If, 0, "Wave");
        t = wave.AddTransition(ground); t.hasExitTime = true; t.exitTime = 2f; t.duration = 0.25f;
        return ac;
    }

    // ------------------------------------------------------------------ prefab
    static GameObject CreatePrefab(AnimatorController controller)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        go.name = "Diver";
        var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
        anim.runtimeAnimatorController = controller;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            smr.updateWhenOffscreen = false;
            smr.shadowCastingMode = ShadowCastingMode.On;
        }
        go.AddComponent<DiverAppearance>();
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        Object.DestroyImmediate(go);

        // Report facing: the fins should point to +Z (Unity forward).
        var tmp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        var foot = tmp.GetComponentsInChildren<Transform>().First(x => x.name == "Foot.L");
        var fin = tmp.GetComponentsInChildren<Transform>().First(x => x.name == "Fin.L");
        var head = tmp.GetComponentsInChildren<Transform>().First(x => x.name == "Head");
        Debug.Log($"[DiverSetup] Fin-Foot delta {fin.position - foot.position}  Head {head.position}  Left fin x {fin.position.x}");
        Object.DestroyImmediate(tmp);
        return prefab;
    }

    // ------------------------------------------------------------------ scene
    static void CreateShowcaseScene(GameObject prefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var cam = Camera.main;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.04f, 0.09f, 0.16f);
        var pivot = new GameObject("CameraPivot").transform;
        pivot.position = new Vector3(0, 0.8f, 0);
        cam.transform.SetParent(pivot);
        cam.transform.localPosition = new Vector3(0, 0.55f, 5.2f);
        cam.transform.LookAt(pivot.position + Vector3.up * 0.05f);
        cam.fieldOfView = 40;

        var sun = Object.FindFirstObjectByType<Light>();
        sun.transform.rotation = Quaternion.Euler(40, 200, 0);
        sun.intensity = 1.4f;
        sun.shadows = LightShadows.Soft;
        var fill = new GameObject("Fill Light").AddComponent<Light>();
        fill.type = LightType.Directional; fill.intensity = 0.5f; fill.shadows = LightShadows.None;
        fill.color = new Color(0.55f, 0.75f, 1f);
        fill.transform.rotation = Quaternion.Euler(20, 60, 0);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.28f, 0.33f, 0.42f);
        RenderSettings.reflectionIntensity = 0.35f;

        var ground = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ground.name = "Ground";
        ground.transform.position = new Vector3(0, -0.05f, 0);
        ground.transform.localScale = new Vector3(7, 0.05f, 4);
        var gm = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        gm.SetColor("_BaseColor", new Color(0.62f, 0.56f, 0.44f));
        gm.SetFloat("_Smoothness", 0.1f);
        AssetDatabase.DeleteAsset(Root + "/Materials/M_ShowcaseGround.mat");
        AssetDatabase.CreateAsset(gm, Root + "/Materials/M_ShowcaseGround.mat");
        ground.GetComponent<Renderer>().sharedMaterial = gm;

        var divers = new Animator[4];
        for (int i = 0; i < 4; i++)
        {
            var d = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            d.name = $"Diver_Player{i + 1}_{DiverAppearance.Palettes[i].name}";
            d.transform.position = new Vector3((1.5f - i) * 1.25f, 0, 0);
            d.transform.rotation = Quaternion.identity; // model faces +Z, toward the camera
            d.GetComponent<DiverAppearance>().Variant = i;
            divers[i] = d.GetComponent<Animator>();
        }
        var showcase = new GameObject("Showcase").AddComponent<DiverShowcase>();
        showcase.divers = divers;
        showcase.cameraPivot = pivot;

        EditorSceneManager.SaveScene(scene, ScenePath);
        var list = EditorBuildSettings.scenes.ToList();
        if (list.All(s => s.path != ScenePath)) list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
    }

    // ------------------------------------------------------------------ preview render (batch)
    static void RenderPreview()
    {
        EditorSceneManager.OpenScene(ScenePath);
        var showcase = Object.FindFirstObjectByType<DiverShowcase>();
        string[] poses = { "Idle", "Walk", "Wave", "Run" };
        float[] times = { 0.5f, 0.25f, 0.3f, 0.15f };
        for (int i = 0; i < showcase.divers.Length; i++)
            Clip(poses[i]).SampleAnimation(showcase.divers[i].gameObject, times[i]);
        foreach (var a in Object.FindObjectsByType<DiverAppearance>(FindObjectsSortMode.None)) a.Apply();

        var cam = Camera.main;
        var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        Directory.CreateDirectory("ArtSource/Previews");
        File.WriteAllBytes("ArtSource/Previews/unity_showcase.png", tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Debug.Log("[DiverSetup] Preview written");
    }
}
