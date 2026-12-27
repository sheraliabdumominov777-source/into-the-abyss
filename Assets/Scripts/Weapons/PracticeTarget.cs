using IntoTheAbyss.Submarine;
using UnityEngine;

namespace IntoTheAbyss.Weapons
{
    /// <summary>
    /// A floating practice target anchored to the seabed near the island (zone 1), for trying the weapons before
    /// the real things show up. It wobbles when hit, flashes, breaks loose after enough damage and is back after a while.
    /// Shock stuns it (it stops bobbing), sonar marks it.
    /// </summary>
    [RequireComponent(typeof(Targetable))]
    public class PracticeTarget : MonoBehaviour, IDamageable
    {
        public float maxHealth = 120f;
        public Transform body;          // the part that bobs and wobbles
        public Renderer face;
        public float respawnSeconds = 12f;

        float health, stunUntil, wobble, flash, deadUntil;
        Vector3 bodyRest;
        Quaternion bodyRot;
        Color baseColor;
        Vector3 wobbleAxis = Vector3.right;
        MaterialPropertyBlock mpb;
        float lastDamage, lastDamageAt;

        public bool Alive => health > 0f;
        public float Health => health;

        void Start()
        {
            health = maxHealth;
            if (!body) body = transform;
            bodyRest = body.localPosition; bodyRot = body.localRotation;
            mpb = new MaterialPropertyBlock();
            if (face) baseColor = face.sharedMaterial.HasProperty("_BaseColor") ? face.sharedMaterial.GetColor("_BaseColor") : Color.white;
        }

        public void TakeHit(HitInfo hit)
        {
            if (!Alive) return;
            health -= hit.damage;
            lastDamage = hit.damage; lastDamageAt = Time.time;
            flash = 1f;
            wobble = Mathf.Min(1.5f, wobble + hit.damage / 40f);
            wobbleAxis = Vector3.Cross(Vector3.up, hit.direction).normalized;
            if (hit.stun > 0) stunUntil = Time.time + hit.stun;
            if (health <= 0f)
            {
                deadUntil = Time.time + respawnSeconds;
                SubAudio.PlayAt(SubAudio.Clank, transform.position, 0.8f, 0.6f, 40f);
                body.gameObject.SetActive(false);
            }
        }

        void Update()
        {
            if (!Alive)
            {
                if (Time.time > deadUntil) { health = maxHealth; body.gameObject.SetActive(true); }
                return;
            }
            bool stunned = Time.time < stunUntil;
            float bob = stunned ? 0f : Mathf.Sin(Time.time * 0.8f + transform.position.x) * 0.25f;
            wobble = Mathf.MoveTowards(wobble, 0f, Time.deltaTime * 0.8f);
            body.localPosition = bodyRest + Vector3.up * bob + (stunned ? Random.insideUnitSphere * 0.03f : Vector3.zero);
            body.localRotation = bodyRot * Quaternion.AngleAxis(Mathf.Sin(Time.time * 9f) * wobble * 25f, transform.InverseTransformDirection(wobbleAxis));
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 4f);
            if (face)
            {
                face.GetPropertyBlock(mpb);
                Color c = stunned ? Color.Lerp(baseColor, new Color(0.4f, 0.9f, 1f), 0.5f + 0.5f * Mathf.Sin(Time.time * 30f)) : baseColor;
                mpb.SetColor("_BaseColor", Color.Lerp(c, Color.white, flash));
                face.SetPropertyBlock(mpb);
            }
        }

        void OnGUI()
        {
            if (!Alive || Time.time - lastDamageAt > 0.8f) return;
            var cam = Camera.main;
            if (!cam) return;
            Vector3 sp = cam.WorldToScreenPoint(body.position + Vector3.up * (1.6f + (Time.time - lastDamageAt)));
            if (sp.z < 0 || sp.z > 60f) return;
            var st = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            GUI.color = new Color(1f, 0.9f, 0.4f, 1f - (Time.time - lastDamageAt) / 0.8f);
            GUI.Label(new Rect(sp.x - 50, Screen.height - sp.y - 12, 100, 24), Mathf.RoundToInt(lastDamage).ToString(), st);
            GUI.color = Color.white;
        }
    }
}
