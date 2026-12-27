using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using System.Linq;
using System.IO;

public static partial class SubmarineSetup
{
    [MenuItem("Into The Abyss/Rebuild Outer Reaches")]
    public static void BakeReaches()
    {
        const string source = "Assets/Art/Underwater/OuterReaches.fbx";
        var mats = SimpleMats(UwDir + "/Reaches", new (string,string,float,float,bool)[] {
            ("Pine","135C51",.1f,0,false),("PineLight","3A8961",.13f,0,false),
            ("Basalt","32475B",.28f,0,false),("Lichen","608465",.2f,0,false),
            ("Snow","D3E8E8",.35f,0,false),("Paint","DF4944",.45f,0,false),
            ("Iron","182A3B",.5f,0,false),("Amber","FFD277",.42f,2.5f,false),
            ("Gold","FF932D",.28f,.32f,false),("Rose","FA537B",.31f,.51f,false),
            ("Mint","33F8E9",.35f,1.95f,false),("Frond","17BC94",.35f,.21f,true),
            ("Lilac","AD76FF",.36f,.49f,false),("Azure","488CFF",.34f,.56f,false)
        });
        foreach(var def in UwDefs)
            mats.Add(def.name,AssetDatabase.LoadAssetAtPath<Material>(UwDir+"/Materials/"+def.name+".mat"));
        ConfigureSimpleFbx(source,mats,false);
        var go=PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(source)) as GameObject;
        try
        {
            PrefabUtility.UnpackPrefabInstance(go,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
            var parts=go.GetComponentsInChildren<MeshRenderer>();
            foreach(var r in parts)
            {
                if(r.sharedMaterials.Any(m=>!m)) throw new InvalidDataException(r.name);
                if(!r.name.StartsWith("NC_"))
                    r.gameObject.AddComponent<MeshCollider>().sharedMesh=r.GetComponent<MeshFilter>().sharedMesh;
                r.shadowCastingMode=ShadowCastingMode.Off;
            }
            if(parts.Count(r=>r.name.StartsWith("OuterShelf_"))!=56)throw new InvalidDataException("Shelf tile count");
            PrefabUtility.SaveAsPrefabAsset(go,"Assets/Resources/OuterReaches.prefab");
            Debug.Log("[Reaches] Baked "+parts.Length+" meshes");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
        AssetDatabase.SaveAssets();
    }
}
