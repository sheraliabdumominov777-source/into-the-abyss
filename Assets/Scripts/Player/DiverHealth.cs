using System.Collections.Generic;
using IntoTheAbyss.Submarine;
using UnityEngine;

namespace IntoTheAbyss.Player
{
    /// <summary>
    /// The diver's health. Sea monsters bite divers who are out in the water (inside the submarine you are safe).
    /// Health comes back slowly when nothing has hurt you for a while. At zero you black out and wake up at the dock.
    /// </summary>
    public class DiverHealth : MonoBehaviour
    {
        public static readonly List<DiverHealth> All = new List<DiverHealth>();
        /// <summary>The local diver died (killer name).</summary>
        public static event System.Action<DiverHealth, string> Died;

        /// <summary>
        /// Another player's diver in a network game (a puppet). Monsters on the host chase it like a local diver;
        /// a bite is sent to that player's machine, which owns the real health.
        /// </summary>
        [System.NonSerialized] public bool remote;
        [System.NonSerialized] public byte netId;
        [System.NonSerialized] public bool netExposed, netAlive = true;
        /// <summary>Host: a bite on a remote diver goes over the network.</summary>
        public static System.Action<DiverHealth, float, string, Vector3> RemoteHurt;

        public float max = 100f;
        public float regenDelay = 6f;
        public float regenPerSecond = 4f;
        public float respawnDelay = 3f;

        public float Health { get; private set; }
        public bool Alive => remote ? netAlive : Health > 0f;
        public Vector3 Chest => transform.position + Vector3.up * 0.9f;
        /// <summary>Out in open water, where monsters can reach you.</summary>
        public bool Exposed => remote ? netAlive && netExposed : Alive && controller && controller.enabled && !controller.IsSeated && WaterVolume.IsUnderwater(Chest);

        ThirdPersonDiverController controller;
        float lastHurt = -100f, flash, diedAt;
        string killer, lastAttacker;
        Texture2D white;

        void Awake()
        {
            controller = GetComponent<ThirdPersonDiverController>();
            Health = max;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public void Hurt(float damage, string by, Vector3 from)
        {
            if (remote) { if (netAlive && damage > 0f) RemoteHurt?.Invoke(this, damage, by, from); return; }
            if (!Alive || damage <= 0f) return;
            Health = Mathf.Max(0f, Health - damage);
            lastHurt = Time.time;
            lastAttacker = by;
            flash = Mathf.Min(1f, flash + 0.35f + damage / 60f);
            ThirdPersonCamera.Shake(Mathf.Clamp(damage / 40f, 0.2f, 1f));
            SubAudio.PlayAt(SubAudio.Impact, Chest, Mathf.Clamp01(0.3f + damage / 50f), 1.4f, 15f);
            if (Health <= 0f)
            {
                killer = by;
                diedAt = Time.time;
                controller.enabled = false;
                Died?.Invoke(this, by);
            }
        }

        public void HealFull() { Health = max; flash = 0f; }

        void Update()
        {
            if (remote || !controller) return;
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 1.2f);
            if (!Alive)
            {
                if (Time.time - diedAt > respawnDelay)
                {
                    controller.enabled = true;
                    var spawn = controller.respawnPoint;
                    if (spawn) controller.ResetInto(spawn);
                    HealFull();
                }
                return;
            }
            if (Time.time - lastHurt > regenDelay && Health < max)
                Health = Mathf.Min(max, Health + regenPerSecond * Time.deltaTime);
        }

        void OnGUI()
        {
            if (remote || !controller) return;
            if (!white) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }
            // red edge flash when bitten, black-out when killed
            if (flash > 0.01f)
            {
                GUI.color = new Color(0.8f, 0.05f, 0.05f, flash * 0.45f);
                float e = Screen.height * 0.12f;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, e), white);
                GUI.DrawTexture(new Rect(0, Screen.height - e, Screen.width, e), white);
                GUI.DrawTexture(new Rect(0, 0, e, Screen.height), white);
                GUI.DrawTexture(new Rect(Screen.width - e, 0, e, Screen.height), white);
            }
            if (!Alive)
            {
                float k = Mathf.Clamp01((Time.time - diedAt) / 1.2f);
                GUI.color = new Color(0, 0, 0, k * 0.92f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white);
                var st = new GUIStyle(GUI.skin.label) { fontSize = 28, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                GUI.color = new Color(1f, 0.4f, 0.35f, k);
                GUI.Label(new Rect(0, Screen.height / 2f - 40, Screen.width, 40), $"Killed by a {killer}", st);
                st.fontSize = 16; GUI.color = new Color(1, 1, 1, k * 0.8f);
                GUI.Label(new Rect(0, Screen.height / 2f + 4, Screen.width, 30), "You wake up back at the dock...", st);
                GUI.color = Color.white;
                return;
            }
            // health bar, bottom left, only once you have been hurt or are out in the water
            if (Health < max || Exposed)
            {
                GUI.color = Color.white;
                DiveHud.Health(Health, max);
            }
            GUI.color = Color.white;
        }
    }
}
