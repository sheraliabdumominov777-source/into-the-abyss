using UnityEngine;

namespace IntoTheAbyss.Characters
{
    /// <summary>
    /// Recolors the diver suit per player. Sync <see cref="Variant"/> over the network
    /// (an int) and every client shows the same color for that player.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class DiverAppearance : MonoBehaviour
    {
        [System.Serializable]
        public struct Palette
        {
            public string name;
            public Color suit;
            public Color accent;
            public Color visor;
            public Color tank;
        }

        public static readonly Palette[] Palettes =
        {
            new Palette { name = "Blue",   suit = Hex("1F5FD9"), accent = Hex("F5C21B"), visor = Hex("1E6BFF"), tank = Hex("F5C21B") },
            new Palette { name = "Red",    suit = Hex("C41E2C"), accent = Hex("FF6A3D"), visor = Hex("5B4BFF"), tank = Hex("FF6A3D") },
            new Palette { name = "Yellow", suit = Hex("F2B70F"), accent = Hex("2A2D35"), visor = Hex("1E6BFF"), tank = Hex("F5C21B") },
            new Palette { name = "White",  suit = Hex("D9DEE6"), accent = Hex("8C93A0"), visor = Hex("2A7BFF"), tank = Hex("D9DEE6") },
            new Palette { name = "Brown",  suit = Hex("8A5428"), accent = Hex("F5C21B"), visor = Hex("1E6BFF"), tank = Hex("C77A2E") },
            new Palette { name = "Black",  suit = Hex("2A2D35"), accent = Hex("6B7280"), visor = Hex("1E6BFF"), tank = Hex("4A4F5A") },
        };

        [Tooltip("0 Blue, 1 Red, 2 Yellow, 3 White, 4 Brown, 5 Black")]
        [SerializeField, Range(0, 5)] int variant;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock block;

        public int Variant
        {
            get => variant;
            set { variant = Mathf.Clamp(value, 0, Palettes.Length - 1); Apply(); }
        }

        void OnEnable() => Apply();
        void OnValidate() => Apply();

        public void Apply()
        {
            block ??= new MaterialPropertyBlock();
            var p = Palettes[Mathf.Clamp(variant, 0, Palettes.Length - 1)];
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name;
                    block.Clear();
                    if (n.EndsWith("Suit")) block.SetColor(BaseColorId, p.suit);
                    else if (n.EndsWith("Accent")) block.SetColor(BaseColorId, p.accent);
                    else if (n.EndsWith("Tank")) block.SetColor(BaseColorId, p.tank);
                    else if (n.EndsWith("Visor"))
                    {
                        block.SetColor(BaseColorId, p.visor);
                        block.SetColor(EmissionId, p.visor * 0.35f);
                    }
                    else { r.SetPropertyBlock(null, i); continue; }
                    r.SetPropertyBlock(block, i);
                }
            }
        }

        static Color Hex(string h)
        {
            ColorUtility.TryParseHtmlString("#" + h, out var c);
            return c;
        }
    }
}
