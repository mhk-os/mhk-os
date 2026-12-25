using System.Collections.Generic;
using System.Text.RegularExpressions;
using MHK.Core;
using MHK.Modding;
using MHK.Rendering;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Pool;

namespace MHK.Race
{
    /// <summary>
    /// Applies the grip and wet look of the race's variant to everything the track's cover map leaves open to the sky.
    /// Without a race everything is dry.
    /// </summary>
    public static partial class TrackWeather
    {
        /// <summary>How many metres above a point the cover must lie to keep it dry.</summary>
        public const float CoverBias = 0.5f;
        const float PuddleStart = 0.4f;

        [AutoStaticsCleanup] static float grip = 1f;
        [AutoStaticsCleanup] static float wetness;
        [AutoStaticsCleanup] static TrackCoverMap cover;
        [AutoStaticsCleanup] static readonly List<(Renderer renderer, Material[] materials)> swappedRenderers = new();
        [AutoStaticsCleanup] static readonly List<Material> weatherCopies = new();
        [AutoStaticsCleanup] static readonly Dictionary<Material, Material> driverCopies = new();

        const string WaterWords = "(?:wasser|water|sea|meer|ocean|teich|pond|lake|lava|magma)+";
        static readonly Regex WaterMaterialName = new(@"(?<!\p{L})" + WaterWords + @"(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex WaterTextureName = new(@"^\P{L}*" + WaterWords + @"(?:\P{L}+" + WaterWords + @")*\P{L}*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static bool Wet => wetness > 0f;

        /// <summary>
        /// Starts the weather of a race. Call it after the overlays have loaded and before the karts spawn, because
        /// computer drivers read the grip only once.
        /// </summary>
        public static void Begin(TrackVariant variant, TrackCoverMap coverMap)
        {
            grip = variant != null ? Mathf.Clamp01(variant.OutdoorGrip) : 1f;
            wetness = variant != null ? Mathf.Clamp01(variant.Wetness) : 0f;
            cover = coverMap != null && coverMap.Prepare() ? coverMap : null;
            if (coverMap != null && cover == null)
                Debug.LogWarning($"TrackWeather: cover map '{coverMap.name}' has no readable R16 heights, nothing counts as covered.", coverMap);
            RestoreMaterials();
            if (wetness > 0f) DryWater();
            Upload();
        }

        public static void End()
        {
            grip = 1f;
            wetness = 0f;
            cover = null;
            RestoreMaterials();
            Upload();
        }

        /// <summary>Keeps water from looking wet again after HD water was turned off during a wet race.</summary>
        public static void RedryWater()
        {
            if (wetness > 0f) DryWater();
        }

        /// <summary>Tyre grip multiplier at a point. It is 1 under cover.</summary>
        public static float OutdoorGrip(Vector3 worldPosition)
        {
            if (grip >= 1f) return 1f;
            return cover != null && cover.Covered(worldPosition, CoverBias) ? 1f : grip;
        }

        static bool CanGetWet(Material m)
        {
            if (m.shader == null || m.shader.name != MHKLitIds.ShaderName || !m.HasProperty(MHKLitIds.WetMask)) return false;
            if (m.GetFloat(MHKLitIds.WetMask) <= 0f || m.GetFloat(MHKLitIds.DstBlend) != 0f || m.IsKeywordEnabled(MHKLitIds.FlipbookKeyword)) return false;
            var scroll = m.GetVector(MHKLitIds.UVScroll);
            return scroll.x == 0f && scroll.y == 0f;
        }

        /// <summary>Whether the name of the material or its texture says it is water or lava.</summary>
        internal static bool HasWaterName(Material m, out bool byTexture)
        {
            byTexture = false;
            if (WaterMaterialName.IsMatch(m.name)) return true;
            var texture = m.GetTexture(MHKLitIds.BaseMap);
            byTexture = texture != null && WaterTextureName.IsMatch(texture.name);
            return byTexture;
        }

        internal static void ApplyDriverRain(GameObject driver)
        {
            if (!Wet) return;
            using var pooled = ListPool<Renderer>.Get(out var renderers);
            driver.GetComponentsInChildren(true, renderers);
            using var slots = ListPool<Material>.Get(out var materials);
            foreach (var r in renderers)
                if (r is MeshRenderer or SkinnedMeshRenderer)
                    SwapMaterials(r, materials, driverCopies, static m => DriverCopy(m));
        }

        static Material DriverCopy(Material m)
        {
            if (!CanGetWet(m)) return null;
            var lit = m.HasProperty(MHKLitIds.WetShineScale) ? m.shader : GameRoot.Instance.Config.litShader;
            if (lit == null) return null;
            var copy = new Material(m) { name = m.name + " (driver rain)", hideFlags = HideFlags.DontSave };
            if (copy.shader != lit)
            {
                copy.shader = lit;
                copy.renderQueue = m.renderQueue;
            }
            copy.SetFloat(MHKLitIds.WetShineScale, 0.25f);
            return copy;
        }

        static void DryWater()
        {
            var copies = new Dictionary<Material, Material>();
            using var slots = ListPool<Material>.Get(out var materials);
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
                SwapMaterials(r, materials, copies, static m => DryCopy(m));
        }

        static Material DryCopy(Material m)
        {
            if (!CanGetWet(m) || !HasWaterName(m, out _)) return null;
            var dry = new Material(m) { name = m.name + " (dry)", hideFlags = HideFlags.DontSave };
            dry.SetFloat(MHKLitIds.WetMask, 0f);
            return dry;
        }

        static void SwapMaterials(Renderer r, List<Material> materials, Dictionary<Material, Material> copies,
            System.Func<Material, Material> makeCopy)
        {
            r.GetSharedMaterials(materials);
            Material[] original = null;
            for (var i = 0; i < materials.Count; i++)
            {
                var m = materials[i];
                if (m == null) continue;
                if (!copies.TryGetValue(m, out var copy))
                {
                    copies[m] = copy = makeCopy(m);
                    if (copy != null) weatherCopies.Add(copy);
                }
                if (copy == null) continue;
                original ??= materials.ToArray();
                materials[i] = copy;
            }
            if (original == null) return;
            swappedRenderers.Add((r, original));
            r.SetSharedMaterials(materials);
        }

        /// <summary>Undoes the swaps in reverse order, because a renderer can be swapped twice.</summary>
        static void RestoreMaterials()
        {
            for (var i = swappedRenderers.Count - 1; i >= 0; i--)
            {
                var (r, materials) = swappedRenderers[i];
                if (r != null) r.sharedMaterials = materials;
            }
            swappedRenderers.Clear();
            driverCopies.Clear();
            foreach (var m in weatherCopies)
            {
                if (m == null) continue;
                if (Application.isPlaying) Object.Destroy(m);
                else Object.DestroyImmediate(m);
            }
            weatherCopies.Clear();
        }

        static void Upload()
        {
            var puddles = Mathf.Clamp01((wetness - PuddleStart) / (1f - PuddleStart));
            Shader.SetGlobalVector(MHKLitIds.Wet, new Vector4(wetness, puddles, 0f, 0f));
            if (cover != null)
            {
                Shader.SetGlobalTexture(MHKLitIds.WetCover, cover.heights);
                Shader.SetGlobalVector(MHKLitIds.WetCoverRect, new Vector4(cover.min.x, cover.min.y, 1f / cover.size.x, 1f / cover.size.y));
                Shader.SetGlobalVector(MHKLitIds.WetCoverTexels, new Vector4(cover.heights.width, cover.heights.height, cover.size.x / cover.heights.width, 0f));
                Shader.SetGlobalVector(MHKLitIds.WetCoverHeight, new Vector4(cover.minY, cover.range, CoverBias, 1f));
                return;
            }
            Shader.SetGlobalTexture(MHKLitIds.WetCover, Texture2D.blackTexture);
            Shader.SetGlobalVector(MHKLitIds.WetCoverHeight, Vector4.zero);
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        static void DryInEditMode()
        {
            End();
            UnityEditor.EditorApplication.playModeStateChanged += state =>
            {
                if (state == UnityEditor.PlayModeStateChange.EnteredEditMode) End();
            };
        }
#endif
    }
}
