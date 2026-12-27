using System.Collections.Generic;
using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>
    /// Procedurally synthesised placeholder sounds (no audio assets needed): engine hum, steam hiss, water spray,
    /// bubbles, sparks, welding, metal impacts, hammer clanks, wrench ratchet, alarm and a deep creature groan.
    /// Replace with recorded sounds later by assigning clips on the components instead.
    /// </summary>
    public static class SubAudio
    {
        const int Rate = 44100;
        static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();

        static AudioClip Make(string name, float seconds, System.Func<int, float, System.Random, float> f, int seed = 1)
        {
            if (Cache.TryGetValue(name, out var c) && c) return c;
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            var rng = new System.Random(seed);
            for (int i = 0; i < n; i++) data[i] = f(i, i / (float)Rate, rng);
            // normalise
            float peak = 0.0001f;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.9f;
            c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(data, 0);
            Cache[name] = c;
            return c;
        }

        static float Noise(System.Random r) => (float)(r.NextDouble() * 2 - 1);

        // simple one-pole low pass state per clip build
        static float lp;
        static float LowPass(float x, float a) { lp += (x - lp) * a; return lp; }

        /// <summary>Loops seamlessly: every component is periodic over the clip length.</summary>
        public static AudioClip EngineHum => Make("Hum", 2f, (i, t, r) =>
        {
            float w = 2 * Mathf.PI * t;
            return Mathf.Sin(w * 45) * 0.6f + Mathf.Sin(w * 90) * 0.25f + Mathf.Sin(w * 135) * 0.12f + Mathf.Sin(w * 47) * 0.3f
                   + LowPass(Noise(r), 0.02f) * 0.6f;
        });

        public static AudioClip Hiss => Make("Hiss", 2f, (i, t, r) =>
        {
            float env = 1f - 0.15f * Mathf.Sin(2 * Mathf.PI * t * 3);
            return (Noise(r) - LowPass(Noise(r), 0.15f)) * env;
        }, 3);

        public static AudioClip Spray => Make("Spray", 2f, (i, t, r) =>
            LowPass(Noise(r), 0.25f) * (0.8f + 0.2f * Mathf.Sin(2 * Mathf.PI * t * 7)), 4);

        public static AudioClip Bubbles => Make("Bubbles", 3f, (i, t, r) =>
        {
            float s = 0;
            for (int k = 0; k < 9; k++)
            {
                float start = (k * 0.331f) % 3f, dt = t - start;
                if (dt < 0) dt += 3f;
                if (dt < 0.12f) s += Mathf.Sin(2 * Mathf.PI * (300 + k * 70) * dt * (1 + dt * 6)) * Mathf.Exp(-dt * 40);
            }
            return s + LowPass(Noise(r), 0.01f) * 0.4f;
        }, 5);

        public static AudioClip Sparks => Make("Sparks", 2f, (i, t, r) =>
            (r.NextDouble() < 0.004 ? Noise(r) * 3 : 0) + (Noise(r) * 0.15f) * (Mathf.Sin(2 * Mathf.PI * t * 11) > 0.6f ? 1 : 0.2f), 6);

        public static AudioClip Weld => Make("Weld", 2f, (i, t, r) =>
            Noise(r) * (0.5f + 0.5f * (r.NextDouble() < 0.02 ? 1f : 0f)) * (0.7f + 0.3f * Mathf.Sin(2 * Mathf.PI * t * 50)), 7);

        public static AudioClip Impact => Make("Impact", 1.6f, (i, t, r) =>
        {
            float body = Mathf.Sin(2 * Mathf.PI * (38 + 30 * Mathf.Exp(-t * 6)) * t) * Mathf.Exp(-t * 3.2f);
            float ring = (Mathf.Sin(2 * Mathf.PI * 211 * t) + Mathf.Sin(2 * Mathf.PI * 347 * t) * 0.6f) * Mathf.Exp(-t * 4) * 0.25f;
            return body + ring + LowPass(Noise(r), 0.08f) * Mathf.Exp(-t * 9) * 2f;
        }, 8);

        public static AudioClip Clank => Make("Clank", 0.5f, (i, t, r) =>
            (Mathf.Sin(2 * Mathf.PI * 1250 * t) + Mathf.Sin(2 * Mathf.PI * 1830 * t) * 0.7f + Mathf.Sin(2 * Mathf.PI * 2710 * t) * 0.4f)
            * Mathf.Exp(-t * 14) + Noise(r) * Mathf.Exp(-t * 60), 9);

        public static AudioClip Ratchet => Make("Ratchet", 0.4f, (i, t, r) =>
        {
            float s = 0;
            for (int k = 0; k < 6; k++)
            {
                float dt = t - k * 0.06f;
                if (dt >= 0 && dt < 0.02f) s += Noise(r) * Mathf.Exp(-dt * 300) + Mathf.Sin(2 * Mathf.PI * 3200 * dt) * Mathf.Exp(-dt * 200);
            }
            return s;
        }, 10);

        public static AudioClip Alarm => Make("Alarm", 1.2f, (i, t, r) =>
        {
            float on = t < 0.6f ? 1 : 0;
            float f = 620 + 180 * Mathf.Sin(2 * Mathf.PI * t / 0.6f);
            return Mathf.Sign(Mathf.Sin(2 * Mathf.PI * f * t)) * 0.4f * on;
        }, 11);

        public static AudioClip Groan => Make("Groan", 4f, (i, t, r) =>
        {
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 4f));
            float f = 32 + 10 * Mathf.Sin(t * 1.3f) + 4 * Mathf.Sin(t * 7.1f);
            return (Mathf.Sin(2 * Mathf.PI * f * t) * 0.8f + Mathf.Sin(2 * Mathf.PI * f * 2.02f * t) * 0.3f + LowPass(Noise(r), 0.01f) * 1.5f) * env;
        }, 12);

        public static AudioClip Creak => Make("Creak", 2.5f, (i, t, r) =>
        {
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 2.5f));
            float pulse = Mathf.Pow(Mathf.Max(0, Mathf.Sin(2 * Mathf.PI * (14 + 6 * t) * t)), 12);
            return (pulse + LowPass(Noise(r), 0.3f) * 0.1f) * env;
        }, 13);

        public static AudioSource Source(GameObject go, AudioClip clip, bool loop, float volume, float minDist = 1.5f, float maxDist = 25f, bool play = true)
        {
            var a = go.AddComponent<AudioSource>();
            a.clip = clip; a.loop = loop; a.volume = volume;
            a.spatialBlend = 1f; a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = minDist; a.maxDistance = maxDist;
            a.dopplerLevel = 0f;
            if (play && loop) a.Play();
            return a;
        }

        /// <summary>Fire-and-forget one shot at a world position.</summary>
        public static void PlayAt(AudioClip clip, Vector3 pos, float volume = 1f, float pitch = 1f, float maxDist = 40f)
        {
            if (!Application.isPlaying) return;
            var go = new GameObject("OneShot_" + clip.name);
            go.transform.position = pos;
            var a = Source(go, clip, false, volume, 2f, maxDist, false);
            a.pitch = pitch;
            a.Play();
            Object.Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + 0.1f);
        }
    }
}
