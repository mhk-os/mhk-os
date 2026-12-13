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
    /// Weather of the running race, from its variant's rules: the outdoor tyre grip (<see cref="TrackVariant.OutdoorGrip"/>)
    /// for kart physics and computer drivers, and the wet look of MHK/Lit (<see cref="TrackVariant.Wetness"/>) through
    /// shader globals. Both apply only where the track's <see cref="TrackCoverMap"/> shows nothing overhead (the wet look
    /// blends over the cover's edge along smooth lines). The grip reads the baked map on the CPU, so every machine
    /// computes the same. Outside a race (menus, the editor) all is dry. Water
    /// and lava never look wet: MHK/Lit leaves out frame-animated, UV-scrolled and blended materials itself, and for a wet
    /// race the opaque still ones (<see cref="HasWaterName"/>) are swapped for copies with <c>_WetMask</c> 0.
    /// </summary>
    public static partial class TrackWeather
    {
        /// <summary>
        /// Metres the cover map's topmost surface must lie above a point to cover it: the ground itself, kerbs and slopes
        /// within a texel stay uncovered.
        /// </summary>
        public const float CoverBias = 0.5f;
        // Wetness from which puddles form; they reach their full amount at wetness 1.
        const float PuddleStart = 0.4f;

        [AutoStaticsCleanup] static float grip = 1f;
        [AutoStaticsCleanup] static float wetness;
        [AutoStaticsCleanup] static TrackCoverMap cover;
        // Water and drivers can share source materials with the track. Only their renderers get weather copies.
        [AutoStaticsCleanup] static readonly List<(Renderer renderer, Material[] materials)> swappedRenderers = new();
        [AutoStaticsCleanup] static readonly List<Material> weatherCopies = new();
        [AutoStaticsCleanup] static readonly Dictionary<Material, Material> driverCopies = new();

        // Water and lava words of the ported games (German and English). A material is water when one word of its name is
        // made of them ("boden_wasser", "water1_18", "park_teich", "04_lava"; not "wasserturm"), and so is one whose texture
        // name consists of nothing else ("wasser_000", "waterwater"; not Docklands' "water_platten3" road).
        const string WaterWords = "(?:wasser|water|sea|meer|ocean|teich|pond|lake|lava|magma)+";
        static readonly Regex WaterMaterialName = new(@"(?<!\p{L})" + WaterWords + @"(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex WaterTextureName = new(@"^\P{L}*" + WaterWords + @"(?:\P{L}+" + WaterWords + @")*\P{L}*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Uncovered surfaces look wet (the wet look of MHK/Lit is on).</summary>
        public static bool Wet => wetness > 0f;

        /// <summary>
        /// Starts the weather of a race on <paramref name="variant"/> (null = dry), with <paramref name="coverMap"/> telling
        /// what is covered (null = nothing). Call after the variant's overlays loaded and before the karts spawn: computer
        /// drivers read the grip into their racing lines once.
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

        /// <summary>Ends the race's weather: full grip and dry surfaces everywhere.</summary>
        public static void End()
        {
            grip = 1f;
            wetness = 0f;
            cover = null;
            RestoreMaterials();
            Upload();
        }

        /// <summary>
        /// In a wet race, dries the water materials put back since <see cref="Begin"/>, which happens when
        /// <see cref="TrackWater"/> restores the track's own water after HD water was turned off. Renderers already dried
        /// keep their copies.
        /// </summary>
        public static void RedryWater()
        {
            if (wetness > 0f) DryWater();
        }

        /// <summary>
        /// Tyre grip multiplier at <paramref name="worldPosition"/>: the variant's outdoor grip where nothing covers it, 1
        /// under cover and without grip-reducing options.
        /// </summary>
        public static float OutdoorGrip(Vector3 worldPosition)
        {
            if (grip >= 1f) return 1f;
            return cover != null && cover.Covered(worldPosition, CoverBias) ? 1f : grip;
        }

        // Skip materials that MHKWetMaterial already leaves dry.
        static bool CanGetWet(Material m)
        {
            if (m.shader == null || m.shader.name != MHKLitIds.ShaderName || !m.HasProperty(MHKLitIds.WetMask)) return false;
            if (m.GetFloat(MHKLitIds.WetMask) <= 0f || m.GetFloat(MHKLitIds.DstBlend) != 0f || m.IsKeywordEnabled(MHKLitIds.FlipbookKeyword)) return false;
            var scroll = m.GetVector(MHKLitIds.UVScroll);
            return scroll.x == 0f && scroll.y == 0f;
        }

        /// <summary>
        /// Whether <paramref name="m"/> shows water or lava by name: a word of the material's name is made of water and lava
        /// words, or else (<paramref name="byTexture"/>) its texture's name consists of nothing else.
        /// </summary>
        internal static bool HasWaterName(Material m, out bool byTexture)
        {
            byTexture = false;
            if (WaterMaterialName.IsMatch(m.name)) return true;
            var texture = m.GetTexture(MHKLitIds.BaseMap);
            byTexture = texture != null && WaterTextureName.IsMatch(texture.name);
            return byTexture;
        }

        // Before cosmetics and effects join the rig. All instances of a driver share the same SRP-batchable copies.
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
            // Older mod bundles carry a version of MHK/Lit without the separate shine control.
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

        // Every loaded renderer showing water gets a copy of that material with _WetMask 0 (one copy per material).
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

        // Undo swaps in reverse order because a water refresh can swap a renderer twice.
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
            // No reference to an unloaded track's texture stays behind.
            Shader.SetGlobalTexture(MHKLitIds.WetCover, Texture2D.blackTexture);
            Shader.SetGlobalVector(MHKLitIds.WetCoverHeight, Vector4.zero);
        }

#if UNITY_EDITOR
        // Edit mode never shows a race's weather, also when play mode stopped without the race ending it.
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
