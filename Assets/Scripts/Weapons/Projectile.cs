using IntoTheAbyss.Player;
using IntoTheAbyss.Submarine;
using UnityEngine;

namespace IntoTheAbyss.Weapons
{
    /// <summary>
    /// Everything that flies: spears (stick in what they hit), torpedoes (accelerate, explode), shock and sonar
    /// grenades (bounce, then go off), sea mines (settle, arm, wait for something to come close) and the reel
    /// harpoon's spear (flies out on its line, then is reeled back). Moves itself with sphere casts, no rigidbody.
    /// </summary>
    public class Projectile : MonoBehaviour
    {
        public enum Kind { Spear, Torpedo, ShockGrenade, SonarGrenade, Mine, ReelSpear }

        public Kind kind;
        public float damage = 50f;
        public float radius = 6f;          // blast / ping radius
        public float maxRange = 60f;
        public GameObject owner;
        public SubFXLibrary fx;
        /// <summary>Another player's shot, shown here: same flight and effects, no damage (their machine handles hits).</summary>
        public bool visualOnly;

        Vector3 velocity;
        float travelled, age, fuse = 2.2f;
        bool stuck, armed, reeling, exploded;
        Vector3 start;
        Weapon reelWeapon;
        LineRenderer line;
        Light glowLight;
        AudioSource motor;
        const int Mask = ~(1 << 2);
        static readonly Collider[] near = new Collider[32];

        public void Launch(Vector3 v, Weapon from = null)
        {
            velocity = v;
            start = transform.position;
            reelWeapon = from;
            foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
            foreach (var c in GetComponentsInChildren<Collider>(true)) Destroy(c);
            if (kind == Kind.Torpedo)
            {
                motor = SubAudio.Source(gameObject, WeaponAudio.Motor, true, 0.5f, 2f, 40f);
                glowLight = AddLight(new Color(0.4f, 0.9f, 1f), 6f, 3f, new Vector3(0, 0, -0.25f));
                if (fx) Trail(SubFX.Kind.Bubbles, new Vector3(0, 0, -0.25f));
            }
            if (kind == Kind.Spear || kind == Kind.ReelSpear) { if (fx) Trail(SubFX.Kind.Bubbles, new Vector3(0, 0, -0.3f)); }
            if (kind == Kind.ShockGrenade || kind == Kind.SonarGrenade) { fuse = kind == Kind.ShockGrenade ? 2.0f : 1.6f; glowLight = AddLight(new Color(0.3f, 0.9f, 1f), 3f, 1.5f, Vector3.zero); }
            if (kind == Kind.Mine) glowLight = AddLight(new Color(0.3f, 0.9f, 1f), 4f, 1f, Vector3.zero);
            if (kind == Kind.ReelSpear)
            {
                line = gameObject.AddComponent<LineRenderer>();
                line.positionCount = 2; line.widthMultiplier = 0.012f; line.numCapVertices = 0;
                line.material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(0.8f, 0.65f, 0.25f) };
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        Light AddLight(Color c, float range, float intensity, Vector3 local)
        {
            var g = new GameObject("Glow"); g.transform.SetParent(transform, false); g.transform.localPosition = local;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
            return l;
        }

        void Trail(SubFX.Kind k, Vector3 local)
        {
            var ps = SubFX.Make(transform, k, fx, local, Quaternion.LookRotation(Vector3.back));
            var em = ps.emission; em.rateOverTimeMultiplier = 30f;
            var main = ps.main; main.startSizeMultiplier = 0.12f;
            ps.Play();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            bool water = WaterVolume.InWater(transform.position);

            if (kind == Kind.ReelSpear) { UpdateReel(dt, water); return; }

            if (stuck)
            {
                if (kind == Kind.Mine) UpdateMine();
                else if (kind == Kind.ShockGrenade || kind == Kind.SonarGrenade) { fuse -= dt; if (fuse <= 0) Explode(transform.position); }
                return;
            }

            // forces: torpedoes push themselves, everything else slows in water and sinks slowly
            if (kind == Kind.Torpedo)
            {
                float target = Mathf.Min(34f, 10f + age * 30f);
                velocity = Vector3.MoveTowards(velocity, velocity.normalized * target, 40f * dt);
            }
            else
            {
                float drag = water ? (kind == Kind.Spear ? 0.35f : 1.6f) : 0.05f;
                velocity *= Mathf.Exp(-drag * dt);
                velocity += Vector3.up * (water ? (kind == Kind.Mine ? -1.2f : -2.2f) : -9.8f) * dt;
            }
            if (kind == Kind.ShockGrenade || kind == Kind.SonarGrenade)
            {
                fuse -= dt;
                if (glowLight) glowLight.intensity = Mathf.Repeat(age * (fuse < 0.6f ? 8f : 3f), 1f) < 0.5f ? 2.5f : 0.4f;
                if (fuse <= 0f) { Explode(transform.position); return; }
            }

            Vector3 step = velocity * dt;
            float dist = step.magnitude;
            if (dist > 1e-5f)
            {
                float r = kind == Kind.Torpedo ? 0.08f : 0.03f;
                if (Physics.SphereCast(transform.position, r, step / dist, out var hit, dist, Mask, QueryTriggerInteraction.Ignore))
                {
                    transform.position = hit.point - step / dist * 0.02f;
                    OnHit(hit);
                    return;
                }
                transform.position += step;
                travelled += dist;
                if (kind == Kind.Spear || kind == Kind.Torpedo) transform.rotation = Quaternion.LookRotation(velocity);
                else transform.Rotate(new Vector3(200f, 90f, 0) * dt, Space.Self);
            }
            if (kind == Kind.Torpedo && travelled > maxRange) Explode(transform.position);
            if (age > 30f) Destroy(gameObject);
        }

        void OnHit(RaycastHit hit)
        {
            switch (kind)
            {
                case Kind.Spear:
                {
                    bool dmg = !visualOnly && Damage.Apply(hit.collider, new HitInfo { damage = damage * Mathf.Lerp(1f, 0.6f, travelled / maxRange), kind = DamageKind.Pierce, point = hit.point, direction = velocity.normalized, source = owner });
                    SubAudio.PlayAt(WeaponAudio.Hit, hit.point, dmg ? 0.8f : 0.5f, Random.Range(0.8f, 1.1f), 30f);
                    if (hit.collider.attachedRigidbody) hit.collider.attachedRigidbody.AddForceAtPosition(velocity * 0.4f, hit.point, ForceMode.Impulse);
                    // stick in: half the spear buried
                    transform.position = hit.point - velocity.normalized * 0.05f;
                    transform.SetParent(hit.collider.transform, true);
                    stuck = true;
                    foreach (var ps in GetComponentsInChildren<ParticleSystem>()) ps.Stop();
                    Destroy(gameObject, 25f);
                    break;
                }
                case Kind.Torpedo:
                    Explode(hit.point + hit.normal * 0.2f);
                    break;
                case Kind.ShockGrenade:
                case Kind.SonarGrenade:
                    // bounce (soft, it's in water)
                    velocity = Vector3.Reflect(velocity, hit.normal) * 0.35f;
                    if (velocity.magnitude < 0.6f) { stuck = true; transform.position = hit.point + hit.normal * 0.06f; transform.SetParent(hit.collider.transform, true); }
                    SubAudio.PlayAt(SubAudio.Clank, hit.point, 0.25f, 1.7f, 15f);
                    break;
                case Kind.Mine:
                    stuck = true;
                    transform.position = hit.point + hit.normal * 0.12f;
                    transform.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
                    transform.SetParent(hit.collider.transform, true);
                    age = 0f;
                    SubAudio.PlayAt(SubAudio.Clank, hit.point, 0.4f, 0.8f, 20f);
                    break;
            }
        }

        void UpdateMine()
        {
            if (!armed)
            {
                if (age > 2f) { armed = true; SubAudio.PlayAt(WeaponAudio.Beep, transform.position, 0.6f, 1f, 25f); }
                if (glowLight) glowLight.intensity = 0.4f;
                return;
            }
            if (glowLight) glowLight.intensity = Mathf.Repeat(Time.time, 1.2f) < 0.15f ? 3f : 0.3f;
            int n = Physics.OverlapSphereNonAlloc(transform.position, 3.5f, near, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var d = near[i].GetComponentInParent<IDamageable>();
                if (d != null && d.Alive) { Explode(transform.position); return; }
            }
            foreach (var t in Targetable.All)
                if (t && (t.Centre - transform.position).sqrMagnitude < 3.5f * 3.5f) { Explode(transform.position); return; }
        }

        void UpdateReel(float dt, bool water)
        {
            Vector3 muzzle = reelWeapon ? reelWeapon.Muzzle : start;
            if (!reeling)
            {
                velocity *= Mathf.Exp(-(water ? 0.4f : 0.05f) * dt);
                Vector3 step = velocity * dt;
                float dist = step.magnitude;
                if (Physics.SphereCast(transform.position, 0.03f, step / Mathf.Max(dist, 1e-5f), out var hit, dist, Mask, QueryTriggerInteraction.Ignore))
                {
                    transform.position = hit.point;
                    bool dmg = !visualOnly && Damage.Apply(hit.collider, new HitInfo { damage = damage, kind = DamageKind.Pierce, point = hit.point, direction = velocity.normalized, source = owner });
                    SubAudio.PlayAt(WeaponAudio.Hit, hit.point, dmg ? 0.8f : 0.5f, 1f, 30f);
                    if (hit.collider.attachedRigidbody) hit.collider.attachedRigidbody.AddForce((muzzle - hit.point).normalized * 6f, ForceMode.Impulse);
                    BeginReel();
                }
                else
                {
                    transform.position += step;
                    transform.rotation = Quaternion.LookRotation(velocity);
                    if ((transform.position - muzzle).magnitude > maxRange || velocity.magnitude < 3f) BeginReel();
                }
            }
            else
            {
                Vector3 to = muzzle - transform.position;
                float speed = 22f * dt;
                if (to.magnitude <= speed || !reelWeapon || !reelWeapon.Held)
                {
                    if (reelWeapon) { reelWeapon.ammo = 1; reelWeapon.ShowLoaded(true); }
                    Destroy(gameObject);
                    return;
                }
                transform.position += to.normalized * speed;
                transform.rotation = Quaternion.LookRotation(-to);
            }
            if (line) { line.SetPosition(0, muzzle); line.SetPosition(1, transform.TransformPoint(new Vector3(0, 0, -0.8f))); }
        }

        void BeginReel()
        {
            reeling = true;
            if (motor == null) motor = SubAudio.Source(gameObject, WeaponAudio.Reel, true, 0.4f, 1f, 15f);
        }

        void Explode(Vector3 at)
        {
            if (exploded) return;
            exploded = true;
            switch (kind)
            {
                case Kind.SonarGrenade:
                {
                    SubAudio.PlayAt(WeaponAudio.Ping, at, 1f, 1f, 120f);
                    int found = 0;
                    foreach (var t in Targetable.All)
                        if (t && (t.Centre - at).sqrMagnitude < radius * radius) { t.Mark(10f); found++; }
                    if (visualOnly) { Flash(at, new Color(0.3f, 0.9f, 1f), 30f, 6f, 1.2f); SonarPulse.Spawn(at, radius); break; }
                    Flash(at, new Color(0.3f, 0.9f, 1f), 30f, 6f, 1.2f);
                    SonarPulse.Spawn(at, radius);
                    if (SubmarineDamage.Main) SubmarineDamage.Main.Say(found > 0 ? $"Sonar: {found} contact{(found > 1 ? "s" : "")} marked." : "Sonar: nothing out there... for now.", 3f);
                    break;
                }
                case Kind.ShockGrenade:
                    SubAudio.PlayAt(WeaponAudio.Crackle, at, 1f, 1f, 60f);
                    if (!visualOnly) Damage.Blast(at, radius, damage, DamageKind.Shock, 4f, owner);
                    Flash(at, new Color(0.5f, 0.85f, 1f), 18f, 14f, 0.6f);
                    Burst(at, SubFX.Kind.Sparks, 60);
                    ThirdPersonCamera.Shake(0.2f);
                    break;
                default:      // torpedo, mine
                    SubAudio.PlayAt(WeaponAudio.Boom, at, 1f, Random.Range(0.85f, 1f), 150f);
                    if (!visualOnly) Damage.Blast(at, radius, damage, DamageKind.Blast, 0f, owner);
                    Flash(at, new Color(1f, 0.7f, 0.4f), 28f, 18f, 0.5f);
                    Burst(at, SubFX.Kind.Bubbles, 160);
                    float camDist = Camera.main ? (Camera.main.transform.position - at).magnitude : 30f;
                    ThirdPersonCamera.Shake(Mathf.Lerp(0.9f, 0f, camDist / 40f));
                    break;
            }
            Destroy(gameObject);
        }

        static void Flash(Vector3 at, Color c, float range, float intensity, float seconds)
        {
            var g = new GameObject("Flash");
            g.transform.position = at;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
            g.AddComponent<FadeLight>().seconds = seconds;
        }

        void Burst(Vector3 at, SubFX.Kind k, int count)
        {
            if (!fx) return;
            var g = new GameObject("Burst");
            g.transform.position = at;
            var ps = SubFX.Make(g.transform, k, fx, Vector3.zero, Quaternion.identity);
            var main = ps.main; main.loop = false;
            var em = ps.emission; em.rateOverTimeMultiplier = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.6f;
            ps.Emit(count);
            Destroy(g, 6f);
        }
    }

    /// <summary>Fades a light out and removes it.</summary>
    public class FadeLight : MonoBehaviour
    {
        public float seconds = 0.5f;
        Light l; float i0, t;
        void Start() { l = GetComponent<Light>(); i0 = l.intensity; }
        void Update()
        {
            t += Time.deltaTime;
            l.intensity = i0 * (1f - t / seconds);
            if (t >= seconds) Destroy(gameObject);
        }
    }

    /// <summary>The expanding ring of a sonar ping (a flat cyan circle that grows and fades).</summary>
    public class SonarPulse : MonoBehaviour
    {
        float radius, t;
        LineRenderer lr;
        const int N = 64;

        public static void Spawn(Vector3 at, float radius)
        {
            var g = new GameObject("Sonar Pulse");
            g.transform.position = at;
            var p = g.AddComponent<SonarPulse>();
            p.radius = radius;
            p.lr = g.AddComponent<LineRenderer>();
            p.lr.loop = true; p.lr.positionCount = N; p.lr.useWorldSpace = false; p.lr.widthMultiplier = 0.25f;
            p.lr.material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            p.lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = t / 1.6f;
            if (k >= 1f) { Destroy(gameObject); return; }
            float r = radius * k;
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2f / N;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r));
            }
            var c = new Color(0.35f, 0.95f, 1f, 1f - k);
            lr.material.color = c * (1.5f - k);
            lr.widthMultiplier = 0.25f + k * 0.8f;
        }
    }
}
