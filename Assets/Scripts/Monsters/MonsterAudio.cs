using System.Collections.Generic;
using UnityEngine;

namespace IntoTheAbyss.Monsters
{
    /// <summary>Synthesised creature sounds (no audio files), pitched down for the big ones.</summary>
    public static class MonsterAudio
    {
        const int Rate = 22050;
        static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();
        static float lp, lp2;

        static float N(System.Random r) => (float)(r.NextDouble() * 2 - 1);
        static float Lp(float x, float a) { lp += (x - lp) * a; return lp; }
        static float Lp2(float x, float a) { lp2 += (x - lp2) * a; return lp2; }
        static float Env(float t, float attack, float decay) => Mathf.Clamp01(t / attack) * Mathf.Exp(-t / decay);
        static float Swell(float t, float len) => Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / len));

        static AudioClip Make(string name, float seconds, System.Func<float, System.Random, float> f, int seed = 3)
        {
            if (Cache.TryGetValue(name, out var c) && c) return c;
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            var rng = new System.Random(seed);
            lp = lp2 = 0f;
            float peak = 0.0001f;
            for (int i = 0; i < n; i++) { data[i] = f(i / (float)Rate, rng); peak = Mathf.Max(peak, Mathf.Abs(data[i])); }
            for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.9f;
            c = AudioClip.Create("Mon_" + name, n, 1, Rate, false);
            c.SetData(data, 0);
            Cache[name] = c;
            return c;
        }

        /// <summary>A rough, rumbling growl (pitch it down for big creatures).</summary>
        public static AudioClip Growl => Make("Growl", 1.6f, (t, r) =>
        {
            float f = 70f + 18f * Mathf.Sin(t * 9f) + 8f * Mathf.Sin(t * 23f);
            float buzz = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * f * t)) * 0.5f + Mathf.Sin(2 * Mathf.PI * f * 0.5f * t);
            return Lp(buzz + N(r) * 0.8f, 0.08f) * Swell(t, 1.6f) * (0.7f + 0.3f * Mathf.Sin(t * 31f));
        });

        /// <summary>Jaws snapping shut.</summary>
        public static AudioClip Chomp => Make("Chomp", 0.45f, (t, r) =>
            Lp(N(r), 0.5f) * Env(t, 0.001f, 0.03f) * 1.5f + Mathf.Sin(2 * Mathf.PI * (120f - 80f * t) * t) * Env(t, 0.003f, 0.09f), 5);

        /// <summary>A long, wailing screech (the warden, the lamprey).</summary>
        public static AudioClip Screech => Make("Screech", 2.6f, (t, r) =>
        {
            float f = 340f + 120f * Mathf.Sin(t * 2.2f) + 30f * Mathf.Sin(t * 41f);
            float tone = Mathf.Sin(2 * Mathf.PI * f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * f * 1.51f * t);
            return Lp2(tone + N(r) * 0.4f, 0.25f) * Swell(t, 2.6f);
        }, 9);

        /// <summary>A deep, slow whale-like call for the giants of the trench.</summary>
        public static AudioClip Call => Make("Call", 5f, (t, r) =>
        {
            float f = 48f + 30f * Mathf.Sin(t * 0.9f) + 12f * Mathf.Sin(t * 3.7f);
            return (Mathf.Sin(2 * Mathf.PI * f * t) + 0.4f * Mathf.Sin(2 * Mathf.PI * f * 2.01f * t) + Lp(N(r), 0.02f) * 2f) * Swell(t, 5f);
        }, 4);

        /// <summary>The jelly's sting: a short electric crackle.</summary>
        public static AudioClip Sting => Make("Sting", 0.5f, (t, r) =>
            (N(r) > 0.7f ? 1f : 0f) * Env(t, 0.002f, 0.15f) + Mathf.Sin(2 * Mathf.PI * 900f * t) * Env(t, 0.001f, 0.05f) * 0.3f, 6);

        public static void Play(AudioClip clip, Vector3 pos, float size, float volume = 1f)
        {
            float pitch = Mathf.Clamp(1.3f / Mathf.Pow(Mathf.Max(size, 0.5f), 0.35f), 0.35f, 1.4f) * Random.Range(0.92f, 1.08f);
            Submarine.SubAudio.PlayAt(clip, pos, volume, pitch, Mathf.Clamp(size * 18f, 30f, 220f));
        }
    }
}
