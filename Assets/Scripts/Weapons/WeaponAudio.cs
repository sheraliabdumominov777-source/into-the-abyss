using System.Collections.Generic;
using UnityEngine;

namespace IntoTheAbyss.Weapons
{
    /// <summary>Synthesised weapon sounds (no audio files needed), muffled like they would be underwater.</summary>
    public static class WeaponAudio
    {
        const int Rate = 22050;
        static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();
        static float lp;

        static float N(System.Random r) => (float)(r.NextDouble() * 2 - 1);
        static float Lp(float x, float a) { lp += (x - lp) * a; return lp; }

        static AudioClip Make(string name, float seconds, System.Func<float, System.Random, float> f, int seed = 7)
        {
            if (Cache.TryGetValue(name, out var c) && c) return c;
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            var rng = new System.Random(seed);
            lp = 0f;
            float peak = 0.0001f;
            for (int i = 0; i < n; i++) { data[i] = f(i / (float)Rate, rng); peak = Mathf.Max(peak, Mathf.Abs(data[i])); }
            for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.9f;
            c = AudioClip.Create("Wpn_" + name, n, 1, Rate, false);
            c.SetData(data, 0);
            Cache[name] = c;
            return c;
        }

        static float Env(float t, float attack, float decay) => Mathf.Clamp01(t / attack) * Mathf.Exp(-t / decay);

        /// <summary>Compressed-gas harpoon: a hard thunk plus a hiss.</summary>
        public static AudioClip Thunk => Make("Thunk", 0.6f, (t, r) =>
            Mathf.Sin(2 * Mathf.PI * (90f - 60f * t) * t) * Env(t, 0.002f, 0.07f) * 1.2f + Lp(N(r), 0.3f) * Env(t, 0.005f, 0.18f) * 0.6f);

        /// <summary>Pulse shot: a falling electric zap.</summary>
        public static AudioClip Zap => Make("Zap", 0.35f, (t, r) =>
        {
            float f = 1400f * Mathf.Exp(-t * 14f) + 180f;
            return (Mathf.Sign(Mathf.Sin(2 * Mathf.PI * f * t)) * 0.4f + Mathf.Sin(2 * Mathf.PI * f * 0.5f * t) * 0.6f) * Env(t, 0.002f, 0.07f)
                   + N(r) * Env(t, 0.001f, 0.02f) * 0.5f;
        }, 3);

        /// <summary>Shotgun: a heavier double zap.</summary>
        public static AudioClip Blast => Make("Blast", 0.6f, (t, r) =>
        {
            float f = 700f * Mathf.Exp(-t * 10f) + 70f;
            return Mathf.Sin(2 * Mathf.PI * f * t) * Env(t, 0.002f, 0.12f) + Lp(N(r), 0.4f) * Env(t, 0.002f, 0.09f) * 0.9f;
        }, 4);

        /// <summary>Underwater explosion: deep thump with a rumble tail.</summary>
        public static AudioClip Boom => Make("Boom", 2.2f, (t, r) =>
            Mathf.Sin(2 * Mathf.PI * (55f - 25f * Mathf.Clamp01(t)) * t) * Env(t, 0.004f, 0.35f) + Lp(N(r), 0.05f) * Env(t, 0.01f, 0.7f) * 2.2f, 5);

        /// <summary>Sonar ping: a clean ringing tone.</summary>
        public static AudioClip Ping => Make("Ping", 2.5f, (t, r) =>
            (Mathf.Sin(2 * Mathf.PI * 1250f * t) + Mathf.Sin(2 * Mathf.PI * 1257f * t) * 0.6f) * Env(t, 0.005f, 0.6f), 6);

        /// <summary>Shock grenade: crackling discharge.</summary>
        public static AudioClip Crackle => Make("Crackle", 1.2f, (t, r) =>
            (r.NextDouble() < 0.06 ? N(r) * 3f : N(r) * 0.3f) * Env(t, 0.003f, 0.4f) + Mathf.Sin(2 * Mathf.PI * 60f * t) * Env(t, 0.003f, 0.3f) * 0.5f, 8);

        /// <summary>Knife slash through water.</summary>
        public static AudioClip Swish => Make("Swish", 0.35f, (t, r) => Lp(N(r), 0.12f + t) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.3f)), 9);

        /// <summary>Reload / empty click.</summary>
        public static AudioClip Click => Make("Click", 0.12f, (t, r) => N(r) * Env(t, 0.0005f, 0.008f) + Mathf.Sin(2 * Mathf.PI * 2400f * t) * Env(t, 0.0005f, 0.01f), 10);

        /// <summary>Line reel spinning.</summary>
        public static AudioClip Reel => Make("Reel", 1.0f, (t, r) => (Mathf.Repeat(t * 38f, 1f) < 0.15f ? N(r) : 0f) * 0.8f + Lp(N(r), 0.1f) * 0.2f, 11);

        /// <summary>Torpedo motor whine.</summary>
        public static AudioClip Motor => Make("Motor", 1.0f, (t, r) => Mathf.Sin(2 * Mathf.PI * 220f * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * 440f * t) * 0.2f + Lp(N(r), 0.2f) * 0.5f, 12);

        /// <summary>Spear or pellet hitting something solid.</summary>
        public static AudioClip Hit => Make("Hit", 0.3f, (t, r) => (Mathf.Sin(2 * Mathf.PI * 320f * t) + N(r) * 0.5f) * Env(t, 0.001f, 0.04f), 13);

        /// <summary>Mine armed: two short beeps.</summary>
        public static AudioClip Beep => Make("Beep", 0.5f, (t, r) => ((t < 0.08f || (t > 0.2f && t < 0.28f)) ? Mathf.Sin(2 * Mathf.PI * 1800f * t) : 0f), 14);
    }
}
