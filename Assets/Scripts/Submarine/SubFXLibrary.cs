using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>Materials used by the runtime damage / repair / underwater effects (asset made by SubmarineSetup).</summary>
    [CreateAssetMenu(menuName = "Into The Abyss/Sub FX Library")]
    public class SubFXLibrary : ScriptableObject
    {
        public Material soft, smoke, spark, bubble, crack, patch, hullPlate, darkMetal, steel, floodWater, snow;
    }
}
