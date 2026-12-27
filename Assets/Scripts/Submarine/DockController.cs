using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// The dry dock: floods to sea level, raises the gangway, then lowers the sea gate so the submarine can sail out.
    /// Started from the pier control panel (<see cref="DockPanel"/>) or by the pilot (F).
    /// </summary>
    public class DockController : MonoBehaviour
    {
        public static DockController Main;

        public WaterVolume dockWater;
        public float dryLevel = -1f;
        public float floodLevel = 5.2f;
        public float floodSeconds = 22f;
        public Transform gate;
        public float gateDrop = 6.6f;
        public float gateSeconds = 7f;
        public Transform gangwayPivot;
        public Vector3 gangwayAxis = Vector3.forward;
        public float gangwayRaise = 70f;
        public Light[] warningLights;

        public bool Flooding { get; private set; }
        public bool Flooded { get; private set; }
        /// <summary>Someone started flooding the dock (the network passes it on).</summary>
        public static event System.Action FloodStarted;

        float t, gateT, gangT;
        Vector3 gateClosed;
        Quaternion gang0;
        AudioSource water, klaxon;

        void Awake()
        {
            Main = this;
            if (gate) gateClosed = gate.position;
            if (gangwayPivot) gang0 = gangwayPivot.rotation;
            if (dockWater) dockWater.surfaceY = dryLevel;
            foreach (var l in warningLights) if (l) l.enabled = false;
        }

        public void Flood()
        {
            if (Flooding || Flooded) return;
            Flooding = true;
            FloodStarted?.Invoke();
            t = 0f;
            var src = dockWater ? dockWater.gameObject : gameObject;
            water = SubAudio.Source(src, SubAudio.Spray, true, 0.9f, 10f, 120f);
            water.spatialBlend = 0.6f;
            klaxon = SubAudio.Source(gate ? gate.gameObject : gameObject, SubAudio.Alarm, true, 0.5f, 10f, 150f);
            foreach (var l in warningLights) if (l) l.enabled = true;
            if (SubmarineController.Main) SubmarineController.Main.Notice("Flooding the dock... the sea gate opens when it is full.", 5f);
        }

        /// <summary>A player joining late: the dock is already flooded and open.</summary>
        public void SetFloodedInstant()
        {
            Flooding = false; Flooded = true;
            t = 1f; gateT = 1f; gangT = 1f;
            if (dockWater) dockWater.SetSurface(floodLevel);
            if (gate) gate.position = gateClosed + Vector3.down * gateDrop;
            foreach (var l in warningLights) if (l) l.enabled = false;
        }

        void Update()
        {
            foreach (var l in warningLights)
                if (l && l.enabled) l.intensity = 6f * Mathf.Abs(Mathf.Sin(Time.time * 4f));

            if (Flooding)
            {
                t += Time.deltaTime / floodSeconds;
                gangT = Mathf.Clamp01(gangT + Time.deltaTime / 5f);
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
                if (dockWater) dockWater.SetSurface(Mathf.Lerp(dryLevel, floodLevel, k));
                if (t >= 1f)
                {
                    Flooding = false;
                    Flooded = true;
                    if (water) water.Stop();
                }
            }
            if (Flooded && gateT < 1f)
            {
                gateT = Mathf.Clamp01(gateT + Time.deltaTime / gateSeconds);
                if (gate) gate.position = gateClosed + Vector3.down * gateDrop * Mathf.SmoothStep(0f, 1f, gateT);
                if (gateT >= 1f)
                {
                    if (klaxon) klaxon.Stop();
                    foreach (var l in warningLights) if (l) l.enabled = false;
                    if (SubmarineController.Main) SubmarineController.Main.Notice("Sea gate open. Take her out!", 4f);
                }
            }
            if (gangwayPivot)
                gangwayPivot.rotation = Quaternion.AngleAxis(gangwayRaise * Mathf.SmoothStep(0, 1, gangT), gangwayAxis) * gang0;
        }
    }
}
