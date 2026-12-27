using IntoTheAbyss.Submarine;
using UnityEngine;

namespace IntoTheAbyss.Weapons
{
    public enum WeaponType { HarpoonRifle, PulsePistol, DiveKnife, PulseShotgun, ReelHarpoon, TorpedoLauncher, ShockGrenade, SonarGrenade, SeaMine }

    public enum FireMode { Projectile, Hitscan, Melee, Throw, Reel }

    /// <summary>
    /// A hand-held weapon lying in the submarine's weapon cage (or anywhere). E picks it up; the player's
    /// <see cref="WeaponHolder"/> does the aiming and firing. Local space: grip at the origin, barrel along +Z, up +Y.
    /// Throwables (grenades, mines) are a stack: <see cref="ammo"/> is how many you carry.
    /// </summary>
    public class Weapon : Interactable
    {
        public WeaponType type;
        public string displayName = "Weapon";
        public FireMode mode;
        [Header("Ammo")]
        public int magSize = 1;
        public int ammo = 1;
        public int reserve = 10;
        public int maxReserve = 10;
        public float reloadTime = 1.5f;
        [Header("Shot")]
        public float fireInterval = 0.5f;
        public bool automatic;
        public float damage = 20f;
        [Tooltip("How far the shot reaches (blast / ping radius for throwables).")] public float effectiveRange = 40f;
        public int pellets = 1;
        public float spread = 0f;
        public float projectileSpeed = 30f;
        public float recoil = 0.1f;
        [Header("Points (local)")]
        public Vector3 muzzleLocal;
        public bool twoHanded;
        public Vector3 offHandLocal;
        [Tooltip("The loaded spear / projectile shown on the weapon while it has ammo in it.")]
        public Transform loaded;
        [Tooltip("Template copied for each shot (spear, torpedo). Throwables copy their own model.")]
        public GameObject projectileModel;
        public Color glow = new Color(0.3f, 0.9f, 1f);

        public bool Held { get; private set; }
        public Vector3 Muzzle => transform.TransformPoint(muzzleLocal);
        public Vector3 OffHand => transform.TransformPoint(offHandLocal);
        public bool Throwable => mode == FireMode.Throw;
        public bool Infinite => mode == FireMode.Melee || mode == FireMode.Reel;

        public override string Prompt => $"Take the {displayName}" + (Infinite ? "" : Throwable ? $"  ({ammo})" : $"  ({ammo + reserve} shots)");
        [Tooltip("Locked cage door: while it is closed the weapon cannot be taken from its slot.")]
        public Openable gate;
        public override bool Available => !Held && gameObject.activeInHierarchy && !(gate && !gate.IsOpen && InSlot);

        bool InSlot
        {
            get
            {
                var home = GetComponent<WeaponHome>();
                return home && transform.parent == home.parent && (transform.localPosition - home.localPos).sqrMagnitude < 0.01f;
            }
        }

        public override void Interact(GameObject user)
        {
            var h = user.GetComponent<WeaponHolder>();
            if (h) h.PickUp(this);
        }

        public void SetHeld(bool held)
        {
            Held = held;
            foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = held ? 2 : 0;
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = !held;
        }

        public void ShowLoaded(bool on)
        {
            if (loaded) loaded.gameObject.SetActive(on);
        }

        /// <summary>Gameplay numbers for each weapon (also used by the scene setup).</summary>
        public void ApplyDefaults()
        {
            twoHanded = false; automatic = false; pellets = 1; spread = 0f; recoil = 0.1f;
            switch (type)
            {
                case WeaponType.HarpoonRifle:
                    displayName = "harpoon rifle"; mode = FireMode.Projectile; magSize = 1; reserve = maxReserve = 12; reloadTime = 1.3f;
                    fireInterval = 0.4f; damage = 60f; effectiveRange = 70f; projectileSpeed = 42f; twoHanded = true; recoil = 0.25f; break;
                case WeaponType.PulsePistol:
                    displayName = "pulse pistol"; mode = FireMode.Hitscan; magSize = 12; reserve = maxReserve = 60; reloadTime = 1.0f;
                    fireInterval = 0.2f; damage = 14f; effectiveRange = 45f; recoil = 0.08f; break;
                case WeaponType.DiveKnife:
                    displayName = "dive knife"; mode = FireMode.Melee; magSize = 0; reserve = maxReserve = 0;
                    fireInterval = 0.5f; damage = 35f; effectiveRange = 2.0f; recoil = 0f; break;
                case WeaponType.PulseShotgun:
                    displayName = "pulse shotgun"; mode = FireMode.Hitscan; magSize = 4; reserve = maxReserve = 24; reloadTime = 1.8f;
                    fireInterval = 0.75f; damage = 10f; pellets = 8; spread = 6f; effectiveRange = 25f; twoHanded = true; recoil = 0.4f; break;
                case WeaponType.ReelHarpoon:
                    displayName = "reel harpoon"; mode = FireMode.Reel; magSize = 1; reserve = maxReserve = 0; reloadTime = 0f;
                    fireInterval = 0.3f; damage = 45f; effectiveRange = 32f; projectileSpeed = 36f; twoHanded = true; recoil = 0.2f; break;
                case WeaponType.TorpedoLauncher:
                    displayName = "torpedo launcher"; mode = FireMode.Projectile; magSize = 1; reserve = maxReserve = 4; reloadTime = 2.6f;
                    fireInterval = 1f; damage = 160f; effectiveRange = 120f; projectileSpeed = 10f; twoHanded = true; recoil = 0.6f; break;
                case WeaponType.ShockGrenade:
                    displayName = "shock grenade"; mode = FireMode.Throw; magSize = 3; reserve = maxReserve = 0;
                    fireInterval = 0.8f; damage = 30f; effectiveRange = 7f; projectileSpeed = 11f; break;
                case WeaponType.SonarGrenade:
                    displayName = "sonar grenade"; mode = FireMode.Throw; magSize = 3; reserve = maxReserve = 0;
                    fireInterval = 0.8f; damage = 0f; effectiveRange = 70f; projectileSpeed = 11f; break;
                case WeaponType.SeaMine:
                    displayName = "sea mine"; mode = FireMode.Throw; magSize = 2; reserve = maxReserve = 0;
                    fireInterval = 1f; damage = 140f; effectiveRange = 7f; projectileSpeed = 5f; break;
            }
            ammo = magSize;
            prompt = "Take the " + displayName;
        }

        /// <summary>Refill from an ammo crate. Returns false if it was already full.</summary>
        public bool Restock()
        {
            if (Infinite) return false;
            if (Throwable) { if (ammo >= magSize) return false; ammo = magSize; return true; }
            if (reserve >= maxReserve && ammo >= magSize) return false;
            reserve = maxReserve;
            return true;
        }
    }
}
