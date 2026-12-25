using System.Collections.Generic;
using MHK.Modding;
using MHK.Rendering;
using UnityEngine;

namespace MHK.Cosmetics
{
    /// <summary>
    /// Colours a cosmetic. The game adds it to every cosmetic, so you only need it on the prefab to protect some materials from
    /// the player's colour.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("MHK/Karts and Cosmetics/Cosmetic Item")]
    public sealed class CosmeticItem : MonoBehaviour
    {
        [SerializeField, Tooltip("Materials that keep their colour when the player picks one, for example for gems or straps.")]
        List<Material> keepColor = new();

        readonly List<Material> tinted = new();
        readonly List<Color> baseColors = new();

        public IReadOnlyList<Material> KeepColor => keepColor;

        public CosmeticDefinition Definition { get; private set; }
        public Color32 Color { get; private set; }

        internal void Wear(CosmeticDefinition definition, Color32 color)
        {
            Definition = definition;
            if (definition.tintable) CopyMaterials();
            SetColor(color);
        }

        /// <summary>Tints the model. Does nothing visible if the cosmetic isn't tintable.</summary>
        public void SetColor(Color32 color)
        {
            Color = color;
            for (var i = 0; i < tinted.Count; i++)
            {
                var c = baseColors[i] * (Color)color;
                c.a = baseColors[i].a;
                tinted[i].SetColor(MHKLitIds.BaseColor, c);
            }
        }

        void CopyMaterials()
        {
            var copies = new Dictionary<Material, Material>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var materials = r.sharedMaterials;
                var changed = false;
                for (var i = 0; i < materials.Length; i++)
                {
                    var m = materials[i];
                    if (m == null || !m.HasColor(MHKLitIds.BaseColor) || keepColor.Contains(m)) continue;
                    if (!copies.TryGetValue(m, out var copy))
                    {
                        copy = new Material(m) { name = m.name + " (tinted)" };
                        copies[m] = copy;
                        tinted.Add(copy);
                        baseColors.Add(m.GetColor(MHKLitIds.BaseColor));
                    }
                    materials[i] = copy;
                    changed = true;
                }
                if (changed) r.sharedMaterials = materials;
            }
        }

        void OnDestroy()
        {
            foreach (var m in tinted)
            {
                if (m == null) continue;
                if (Application.isPlaying) Destroy(m);
                else DestroyImmediate(m);
            }
            tinted.Clear();
        }
    }
}
