using IntoTheAbyss.Player;
using IntoTheAbyss.Submarine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IntoTheAbyss.World
{
    /// <summary>
    /// The three depth zones around the home island. The further out and the deeper you go, the darker and more
    /// dangerous it gets:
    ///   Zone 1  Kelp Shallows  - near the island, down to ~45 m: green-blue water, sunlight, calm.
    ///   Zone 2  Wreck Ledges   - past the cliff ~300 m out, or below ~60 m: dark, things hit the hull now and then.
    ///   Zone 3  The Trench     - below ~160 m or far out: near black, the pressure cracks the hull, frequent attacks.
    /// <see cref="DangerAt"/> (0..2, continuous) is what future monster spawning should scale with.
    /// Also keeps the submarine inside the mapped area and has test keys F10/F11/F12 to jump the sub to each zone.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public class DepthZones : MonoBehaviour
    {
        public static DepthZones Main;

        [System.Serializable]
        public struct ZoneLook
        {
            public string name;
            public string subtitle;
            public Color fog;
            public float fogDensity;
            [Tooltip("Ambient light multiplier underwater.")] public float ambient;
            [Tooltip("How much sunlight reaches down (multiplies the sun's intensity).")] public float sun;
        }

        [Header("World frame (set by the scene setup)")]
        public Vector3 origin;
        public Vector3 lat = Vector3.right, fwd = Vector3.forward;
        public Vector2 islandCentre = new Vector2(-15f, -55f);
        public float surfaceY = 5.2f;
        [Tooltip("Mapped area in island coordinates (x across, y out to sea). The sub is pushed back at the edge.")]
        public Vector2 boundsMin = new Vector2(-585f, -485f), boundsMax = new Vector2(585f, 1285f);

        // Every depth stays readable: it gets darker and bluer as you go down, but never pitch black (your lamps still matter)
        public ZoneLook[] looks =
        {
            new ZoneLook { name = "Zone 1 - Kelp Shallows", subtitle = "Sunlight still reaches the kelp.", fog = new Color(0.07f, 0.29f, 0.31f), fogDensity = 0.013f, ambient = 2.0f, sun = 1.0f },
            new ZoneLook { name = "Zone 2 - The Wreck Ledges", subtitle = "It gets dark. Something is down here.", fog = new Color(0.07f, 0.275f, 0.3f), fogDensity = 0.0135f, ambient = 1.9f, sun = 0.7f },
            new ZoneLook { name = "Zone 3 - The Trench", subtitle = "Dim and cold. Something huge lives here.", fog = new Color(0.062f, 0.245f, 0.285f), fogDensity = 0.014f, ambient = 1.8f, sun = 0.45f },
        };

        [Header("Test")]
        public Transform[] subSpots;          // shallows, wreck, trench
        public ThirdPersonDiverController player;
        public Seat pilotSeat;

        int shownZone = -1;
        float bannerUntil;
        string bannerTitle, bannerSub;
        float nextPressure = -1f;
        float edgeNotice;

        void OnEnable() => Main = this;

        void Start()
        {
            var floor = GameObject.Find("Underwater World");
            var coast = Resources.Load<GameObject>("OuterReaches");
            if (floor && coast)
                gameObject.AddComponent<OuterReaches>().Install(this, floor.transform, coast);
            looks[0].fog = new Color(.065f,.39f,.43f);
            looks[0].fogDensity = .0105f;
            looks[1].fog = new Color(.065f,.25f,.36f);
            looks[2].fog = new Color(.046f,.135f,.24f);
        }
        void OnDisable() { if (Main == this) Main = null; }

        // ---------------------------------------------------------------- queries
        static float S(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        public Vector2 ToIsland(Vector3 p)
        {
            var d = p - origin;
            return new Vector2(Vector3.Dot(d, lat), Vector3.Dot(d, fwd));
        }

        /// <summary>0 near the island at the surface .. 2 deep in the trench / far out. Continuous.</summary>
        public static float DangerAt(Vector3 p)
        {
            var z = Main;
            if (!z) return 0f;
            float depth = z.surfaceY - p.y;
            float dz = S(45f, 75f, depth) + S(150f, 190f, depth);
            float d = (z.ToIsland(p) - z.islandCentre).magnitude;
            float dd = S(290f, 330f, d) + S(800f, 860f, d);
            return Mathf.Max(dz, depth > 2f ? dd : 0f);
        }

        /// <summary>How dark the water looks at this point (depth matters most; distance only adds a little).</summary>
        public static float GloomAt(Vector3 p)
        {
            var z = Main;
            if (!z) return 0f;
            float depth = z.surfaceY - p.y;
            float dz = S(30f, 85f, depth) + S(140f, 200f, depth);
            float d = (z.ToIsland(p) - z.islandCentre).magnitude;
            float dd = S(290f, 330f, d) + S(800f, 860f, d);
            return Mathf.Max(dz, dd * 0.55f);
        }

        public static int ZoneAt(Vector3 p)
        {
            float g = DangerAt(p);
            return g >= 1.5f ? 3 : g >= 0.5f ? 2 : 1;
        }

        /// <summary>Underwater look for a point, blended between the zone looks.</summary>
        public static ZoneLook LookAt(Vector3 p)
        {
            var z = Main;
            float t = Mathf.Clamp(GloomAt(p), 0f, 2f);
            int i = Mathf.Min(1, Mathf.FloorToInt(t));
            float f = t - i;
            var a = z.looks[i]; var b = z.looks[i + 1];
            return new ZoneLook
            {
                fog = Color.Lerp(a.fog, b.fog, f), fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, f),
                ambient = Mathf.Lerp(a.ambient, b.ambient, f), sun = Mathf.Lerp(a.sun, b.sun, f)
            };
        }

        // ---------------------------------------------------------------- update
        Vector3 Observer()
        {
            var sub = SubmarineController.Main;
            if (player && player.IsPilot && sub) return sub.transform.position;
            if (player) return player.transform.position + Vector3.up;
            return Camera.main ? Camera.main.transform.position : Vector3.zero;
        }

        void Update()
        {
            Vector3 obs = Observer();
            int zone = ZoneAt(obs);
            bool underwater = WaterVolume.InWater(obs) && obs.y < surfaceY - 2f;
            if (zone != shownZone && underwater)
            {
                if (shownZone > 0 || zone > 1)
                {
                    bannerTitle = looks[zone - 1].name.ToUpperInvariant();
                    bannerSub = looks[zone - 1].subtitle;
                    bannerUntil = Time.time + 5f;
                    if (zone > shownZone && shownZone > 0) SubAudio.PlayAt(SubAudio.Groan, obs + Random.onUnitSphere * 20f, 0.6f, zone == 3 ? 0.55f : 0.75f, 120f);
                }
                shownZone = zone;
            }
            if (!underwater && obs.y > surfaceY - 1f) shownZone = 1;

            var sub = SubmarineController.Main;
            if (sub && !sub.Docked)
            {
                // the pressure in the trench works on the hull
                if (ZoneAt(sub.transform.position) == 3 && sub.Depth > 140f)
                {
                    if (nextPressure < 0f) nextPressure = Time.time + Random.Range(35f, 70f);
                    if (Time.time > nextPressure)
                    {
                        nextPressure = -1f;
                        if (SubmarineDamage.Main) SubmarineDamage.Main.PressureLeak();
                    }
                }
                else nextPressure = -1f;
                KeepInside(sub);
            }

            var kb = IntoTheAbyss.Net.NetSession.I && IntoTheAbyss.Net.NetSession.I.IsClient ? null : InputGate.Kb;
            if (kb != null && subSpots != null)
            {
                var keys = new[] { Key.F10, Key.F11, Key.F12 };
                for (int i = 0; i < subSpots.Length && i < keys.Length; i++)
                    if (subSpots[i] && kb[keys[i]].wasPressedThisFrame) JumpSub(subSpots[i]);
            }
        }

        void KeepInside(SubmarineController sub)
        {
            Vector2 c = ToIsland(sub.transform.position);
            Vector2 push = Vector2.zero;
            if (c.x < boundsMin.x) push.x = boundsMin.x - c.x;
            if (c.x > boundsMax.x) push.x = boundsMax.x - c.x;
            if (c.y < boundsMin.y) push.y = boundsMin.y - c.y;
            if (c.y > boundsMax.y) push.y = boundsMax.y - c.y;
            if (push == Vector2.zero) return;
            Vector3 world = lat * push.x + fwd * push.y;
            sub.Jolt(world.normalized * Mathf.Min(6f, world.magnitude) * 2f * Time.deltaTime, 0f);
            if (Time.time > edgeNotice)
            {
                edgeNotice = Time.time + 6f;
                sub.Notice("A strong current pushes you back. Nothing is mapped beyond here.", 4f);
            }
        }

        public void JumpSub(Transform spot)
        {
            var sub = SubmarineController.Main;
            if (!sub) return;
            sub.ResetTo(spot);
            if (player && pilotSeat && !player.IsPilot) pilotSeat.Interact(player.gameObject);
        }

        // ---------------------------------------------------------------- HUD
        void OnGUI()
        {
            Vector3 obs = Observer();
            bool underwater = WaterVolume.InWater(obs) && obs.y < surfaceY - 0.5f;
            if (underwater)
            {
                int zone = ZoneAt(obs);
                float depth = Mathf.Max(0f, surfaceY - obs.y);
                DiveHud.Location(looks[zone - 1].name, depth, zone);
            }
            if (Time.time < bannerUntil && bannerTitle != null)
            {
                float a = Mathf.Clamp01((bannerUntil - Time.time) / 1.2f) * Mathf.Clamp01((Time.time - (bannerUntil - 5f)) / 0.6f);
                if (Screen.width > 620)
                {
                    var title = new GUIStyle(GUI.skin.label) { fontSize = 24, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                    GUI.color = new Color(.76f,.94f,1f,a);
                    GUI.Label(new Rect(0, Screen.height*.32f, Screen.width,36),bannerTitle,title);
                    GUI.color = Color.white;
                }
            }

        }
    }
}
