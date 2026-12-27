using UnityEngine;

namespace IntoTheAbyss.Weapons
{
    /// <summary>
    /// Where a weapon lives (its slot in the weapon cage). Used-up grenades and mines come back here and are
    /// restocked; it also lets the scene put things back where they belong.
    /// </summary>
    public class WeaponHome : MonoBehaviour
    {
        public Transform parent;
        public Vector3 localPos;
        public Quaternion localRot;

        public void Remember()
        {
            parent = transform.parent;
            localPos = transform.localPosition;
            localRot = transform.localRotation;
        }

        public void Return(Weapon w)
        {
            w.transform.SetParent(parent, false);
            w.transform.localPosition = localPos;
            w.transform.localRotation = localRot;
            w.SetHeld(false);
            w.ammo = w.magSize;
            w.ShowLoaded(true);
        }
    }
}
