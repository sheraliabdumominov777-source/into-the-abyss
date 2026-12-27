using System.Collections.Generic;
using UnityEngine;

namespace IntoTheAbyss.World
{
    // Static geography comes from Blender. Decorative fish never participate in physics or network state.
    public sealed class OuterReaches : MonoBehaviour
    {
        readonly List<Renderer> deep = new List<Renderer>();
        readonly List<Transform[]> schools = new List<Transform[]>();
        readonly List<Vector3> centers = new List<Vector3>();
        DepthZones zones;
        float nextCull;
        Transform view;
        readonly Dictionary<Material, Material> seabed = new Dictionary<Material, Material>();
        public void Install(DepthZones z, Transform floor, GameObject prefab)
        {
            zones=z;
            var extra=Instantiate(prefab,floor,false);
            extra.transform.localPosition=Vector3.zero;
            zones.boundsMin=new Vector2(-985,-885);
            zones.boundsMax=new Vector2(985,1285);
            var water = GameObject.Find("Sea_Surface");
            var ocean = Resources.Load<Shader>("SeaSurface");
            if (water && ocean)
            {
                surfaceMaterial = new Material(ocean);
                water.GetComponent<Renderer>().sharedMaterial=surfaceMaterial;
            }
            var shader=Resources.Load<Shader>("ReefLight");
            Transform fish=null;
            foreach(var r in floor.GetComponentsInChildren<MeshRenderer>())
            {
                if(r.name=="NC_ShoalFish"){fish=r.transform; continue;}
                if(r.name.StartsWith("Seafloor") || r.name.StartsWith("OuterShelf"))
                {
                    var slots=r.sharedMaterials;
                    for(int i=0;shader && i<slots.Length;i++)
                    {
                        var old=slots[i];
                        if(!seabed.TryGetValue(old,out var mat))
                        {
                            mat=new Material(shader);
                            mat.SetColor("_BaseColor",old.GetColor("_BaseColor"));
                            seabed.Add(old,mat);
                        }
                        slots[i]=mat;
                    }
                    r.sharedMaterials=slots;
                }
                if(r.bounds.max.y<z.surfaceY-2 && (r.transform.IsChildOf(extra.transform) || r.name.StartsWith("Seafloor")))
                    deep.Add(r);
                if(r.name.StartsWith("NC_Garden_")) centers.Add(r.bounds.center+Vector3.up*6);
            }
            if(!fish)return;
            fish.gameObject.SetActive(false);
            for(int i=0;i<3;i++)
            {
                var shoal=new Transform[16];
                for(int j=0;j<shoal.Length;j++) shoal[j]=Instantiate(fish,transform,false);
                schools.Add(shoal);
            }
            centers.Add(z.origin+z.lat*32+z.fwd*86-Vector3.up*12);
            centers.Add(z.origin+z.lat*60+z.fwd*160-Vector3.up*17);
        }

        readonly Vector3[] active = new Vector3[3];
        readonly float[] distance = new float[3];
        void LateUpdate()
        {
            if(!view){var cam=Camera.main; if(!cam)return; view=cam.transform;}
            if(Time.time>=nextCull)
            {
                nextCull=Time.time+.45f;
                foreach(var r in deep) r.enabled=r.bounds.SqrDistance(view.position)<320*320;
                for(int i=0;i<3;i++)distance[i]=95*95;
                foreach(var p in centers)
                {
                    float d=(view.position-p).sqrMagnitude;
                    for(int i=0;i<3;i++) if(d<distance[i])
                    {
                        for(int k=2;k>i;k--){distance[k]=distance[k-1];active[k]=active[k-1];}
                        distance[i]=d;active[i]=p;break;
                    }
                }
            }
            for(int i=0;i<schools.Count;i++)
            {
                var group=schools[i];
                bool show=distance[i]<95*95;
                for(int j=0;j<group.Length;j++)
                {
                    var fish=group[j];
                    if(fish.gameObject.activeSelf!=show)fish.gameObject.SetActive(show);
                    if(!show)continue;
                    float t=Time.time*.31f+i*2.1f+j*.061f;
                    float a=Mathf.Sin(t), b=Mathf.Cos(t);
                    Vector3 right=zones.lat*b+zones.fwd*a;
                    Vector3 dir=zones.fwd*b-zones.lat*a;
                    fish.position=active[i]+right*(9+3*Mathf.Sin(j*4.21f))+Vector3.up*(2*Mathf.Sin(t*2+j*3.1f)+j%3);
                    fish.rotation=Quaternion.LookRotation(dir+right*(.14f*Mathf.Sin(t*23+j))) * Quaternion.Euler(0,0,-9);
                }
            }
        }
        Material surfaceMaterial;
        void OnDestroy(){if(surfaceMaterial) Destroy(surfaceMaterial); foreach(var mat in seabed.Values) Destroy(mat);}
    }
}
