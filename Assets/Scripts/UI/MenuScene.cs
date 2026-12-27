using IntoTheAbyss.Characters;
using UnityEngine;

namespace IntoTheAbyss.UI
{
    /// <summary>
    /// Brings the main menu backdrop to life: the maw's tentacles sway, its eyes pulse, the camera drifts a little,
    /// and the diver on the rocks wears the colour picked in the menu.
    /// </summary>
    public class MenuScene : MonoBehaviour
    {
        public Transform[] tentacles;
        public Light[] eyeLights;
        public Renderer eyes;
        public DiverAppearance diver;
        public Transform maw;
        public Camera cam;

        Quaternion[] baseRot;
        float[] eyeBase;
        Vector3 camPos, mawPos;
        Quaternion camRot;
        MaterialPropertyBlock mpb;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        void Start()
        {
            baseRot = new Quaternion[tentacles.Length];
            for (int i = 0; i < tentacles.Length; i++) if (tentacles[i]) baseRot[i] = tentacles[i].localRotation;
            eyeBase = new float[eyeLights.Length];
            for (int i = 0; i < eyeLights.Length; i++) if (eyeLights[i]) eyeBase[i] = eyeLights[i].intensity;
            if (cam) { camPos = cam.transform.position; camRot = cam.transform.rotation; }
            if (maw) mawPos = maw.position;
            if (diver) diver.Variant = GameSettings.Variant;
            MainMenu.VariantChanged += OnVariant;
        }

        void OnDestroy() => MainMenu.VariantChanged -= OnVariant;

        void OnVariant(int v) { if (diver) diver.Variant = v; }

        void Update()
        {
            float t = Time.unscaledTime;
            for (int i = 0; i < tentacles.Length; i++)
            {
                if (!tentacles[i]) continue;
                float a = Mathf.Sin(t * 0.35f + i * 1.3f) * 4f, b = Mathf.Sin(t * 0.27f + i * 0.7f) * 3f;
                tentacles[i].localRotation = baseRot[i] * Quaternion.Euler(a, b, a * 0.5f);
            }
            float pulse = 0.75f + 0.25f * Mathf.Sin(t * 1.6f);
            for (int i = 0; i < eyeLights.Length; i++) if (eyeLights[i]) eyeLights[i].intensity = eyeBase[i] * pulse;
            if (eyes)
            {
                mpb ??= new MaterialPropertyBlock();
                eyes.GetPropertyBlock(mpb);
                mpb.SetColor(EmissionId, new Color(1f, 0.62f, 0.08f) * (3.5f * pulse));
                eyes.SetPropertyBlock(mpb);
            }
            if (maw) maw.position = mawPos + Vector3.up * Mathf.Sin(t * 0.25f) * 0.6f;
            if (cam)
            {
                cam.transform.position = camPos + new Vector3(Mathf.Sin(t * 0.13f) * 0.25f, Mathf.Sin(t * 0.21f) * 0.12f, 0f);
                cam.transform.rotation = camRot * Quaternion.Euler(Mathf.Sin(t * 0.17f) * 0.4f, Mathf.Sin(t * 0.11f) * 0.6f, 0f);
            }
        }
    }
}
