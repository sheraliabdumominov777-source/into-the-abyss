using IntoTheAbyss.Submarine;
using UnityEngine;
using UnityEngine.Rendering;

namespace IntoTheAbyss.Player
{
    /// <summary>
    /// Switches the camera between the dock atmosphere and the underwater look: dense blue-green fog that gets darker
    /// with depth, a dimmer moon, a colour-graded volume and drifting marine snow. Inside a submerged submarine the
    /// underwater grading is weaker (you are looking out through the windows).
    /// </summary>
    [DefaultExecutionOrder(300)]
    public class UnderwaterFX : MonoBehaviour
    {
        public Volume underwaterVolume;
        public Light moon;
        public Color shallowFog = new Color(0.05f, 0.19f, 0.22f);
        public Color deepFog = new Color(0.01f, 0.045f, 0.06f);
        public float fogDensity = 0.024f;
        public float darkDepth = 80f;
        public ParticleSystem snow;

        Color airFog, airAmbientSky, airAmbientEq, airAmbientGround;
        float airDensity, airMoon;
        CameraClearFlags airClear = CameraClearFlags.Skybox;
        float blend;

        bool inited;

        void Start() => Init();

        void Init()
        {
            if (inited) return;
            inited = true;
            airFog = RenderSettings.fogColor; airDensity = RenderSettings.fogDensity;
            airAmbientSky = RenderSettings.ambientSkyColor; airAmbientEq = RenderSettings.ambientEquatorColor; airAmbientGround = RenderSettings.ambientGroundColor;
            if (moon) airMoon = moon.intensity;
            var c = GetComponent<Camera>();
            if (c) airClear = c.clearFlags;
        }

        void LateUpdate() => Apply(transform.position, false);

        /// <summary>Set the atmosphere for a camera position (instant = no blending, for editor previews).</summary>
        public void Apply(Vector3 p, bool instant)
        {
            Init();
            bool inWater = WaterVolume.InWater(p);
            bool dry = SubmarineController.AnyDry(p);
            float depth = 0f;
            if (WaterVolume.SurfaceAt(p, out float surface)) depth = Mathf.Max(0f, surface - p.y);
            float target = inWater ? 1f : 0f;
            blend = instant ? target : Mathf.MoveTowards(blend, target, Time.deltaTime * 4f);

            float dark = Mathf.Clamp01(depth / darkDepth);
            Color water = Color.Lerp(shallowFog, deepFog, dark);
            float density = fogDensity, ambWater = Mathf.Lerp(1.0f, 0.55f, dark), sunWater = Mathf.Exp(-depth / 12f) * 0.8f;
            if (World.DepthZones.Main)
            {
                // the depth zones decide how dark it is: zone 1 bright, zone 2 dim, zone 3 nearly black
                var look = World.DepthZones.LookAt(p);
                water = look.fog; density = look.fogDensity; ambWater = look.ambient;
                sunWater = look.sun * Mathf.Max(0.3f, Mathf.Exp(-depth / 120f));   // some light always reaches down
            }
            RenderSettings.fogColor = Color.Lerp(airFog, water, blend);
            RenderSettings.fogDensity = Mathf.Lerp(airDensity, dry ? density * 0.6f : density, blend);
            float amb = Mathf.Lerp(1f, ambWater, blend);
            RenderSettings.ambientSkyColor = Color.Lerp(airAmbientSky, new Color(0.15f, 0.34f, 0.36f), blend * 0.85f) * amb;
            RenderSettings.ambientEquatorColor = Color.Lerp(airAmbientEq, new Color(0.12f, 0.27f, 0.29f), blend * 0.8f) * amb;   // side light: walls and monsters stay readable at depth
            RenderSettings.ambientGroundColor = Color.Lerp(airAmbientGround, new Color(0.05f, 0.12f, 0.13f), blend) * amb;
            if (moon) moon.intensity = airMoon * Mathf.Lerp(1f, sunWater, blend);
            if (underwaterVolume) underwaterVolume.weight = blend * (dry ? 0.45f : 1f);
            var cam = GetComponent<Camera>();
            if (cam)
            {
                cam.backgroundColor = RenderSettings.fogColor;
                cam.clearFlags = blend > 0.5f ? CameraClearFlags.SolidColor : airClear;   // no sky behind the underwater fog
            }
            if (snow)
            {
                bool want = inWater && !dry;
                if (want && !snow.isPlaying) snow.Play();
                if (!want && snow.isPlaying) snow.Stop();
            }
        }
    }
}
