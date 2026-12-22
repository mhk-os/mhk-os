using System.Collections.Generic;
using System.Linq;
using MHK.Core;
using MHK.Effects;
using MHK.Rendering;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Holds the track's animated textures still while the graphics options turn them off
    /// (<see cref="GraphicsQuality.AnimatedTextures"/>, the Low preset). Every MHK/Lit material of the loaded track that
    /// scrolls or plays a flipbook is swapped on its renderers for a copy at its first frame, and
    /// <see cref="TextureScroller"/>s stop. Karts, drivers and powerups keep their animations, and HD water its waves
    /// (<see cref="TrackWater"/> has its own option). A change of the options during the race swaps or restores the
    /// materials, and the race's end puts the originals back and frees the copies.
    /// </summary>
    public static partial class TrackTextures
    {
        // What moves on the running track, then the renderers swapped with their materials before and after, and the copies.
        [AutoStaticsCleanup] static readonly List<Renderer> animated = new();
        [AutoStaticsCleanup] static readonly List<TextureScroller> scrollers = new();
        [AutoStaticsCleanup] static readonly List<(Renderer renderer, Material[] materials, Material[] still)> swapped = new();
        [AutoStaticsCleanup] static readonly List<Material> copies = new();

        /// <summary>
        /// Collects the animated textures of the loaded track. Call after <see cref="TrackWater"/> and
        /// <see cref="TrackWeather"/> began and before the karts spawn.
        /// </summary>
        public static void Begin()
        {
            End();
            var materials = new List<Material>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                if (r is ParticleSystemRenderer) continue;
                r.GetSharedMaterials(materials);
                if (materials.Exists(Moves)) animated.Add(r);
            }
            foreach (var s in Object.FindObjectsByType<TextureScroller>(FindObjectsInactive.Include))
                if (s.enabled) scrollers.Add(s);
            Hold();
        }

        /// <summary>Ends the race's hold. Call before <see cref="TrackWeather"/> and <see cref="TrackWater"/> end.</summary>
        public static void End()
        {
            Release();
            animated.Clear();
            scrollers.Clear();
        }

        /// <summary>Gives the renderers their moving materials back, so <see cref="TrackWater"/> can swap its own.</summary>
        internal static void Release()
        {
            var current = new List<Material>();
            foreach (var (r, materials, still) in swapped)
            {
                if (r == null) continue;
                r.GetSharedMaterials(current);
                if (current.SequenceEqual(still)) r.sharedMaterials = materials;
            }
            swapped.Clear();
            foreach (var m in copies)
            {
                if (Application.isPlaying) Object.Destroy(m);
                else Object.DestroyImmediate(m);
            }
            copies.Clear();
            foreach (var s in scrollers)
                if (s != null) s.enabled = true;
        }

        /// <summary>Holds the textures still when the graphics options ask for it. Nothing happens outside a race.</summary>
        internal static void Hold()
        {
            if (GraphicsQuality.AnimatedTextures) return;
            var made = new Dictionary<Material, Material>();
            foreach (var r in animated)
            {
                if (r == null) continue;
                var materials = r.sharedMaterials;
                Material[] still = null;
                for (var i = 0; i < materials.Length; i++)
                {
                    var m = materials[i];
                    if (!Moves(m) || m.shader.name != MHKLitIds.ShaderName) continue;
                    if (!made.TryGetValue(m, out var copy)) made[m] = copy = StillCopy(m);
                    still ??= (Material[])materials.Clone();
                    still[i] = copy;
                }
                if (still == null) continue;
                swapped.Add((r, materials, still));
                r.sharedMaterials = still;
            }
            foreach (var s in scrollers)
                if (s != null) s.enabled = false;
        }

        // MHK/Lit and the HD water that stands in for it, which goes back to MHK/Lit when the player turns it off.
        static bool Moves(Material m)
        {
            if (m == null || !m.HasProperty(MHKLitIds.UVScroll)) return false;
            var scroll = m.GetVector(MHKLitIds.UVScroll);
            return scroll.x != 0f || scroll.y != 0f || m.IsKeywordEnabled(MHKLitIds.FlipbookKeyword);
        }

        static Material StillCopy(Material m)
        {
            // The name stays, because lava, windows and water are recognised by it.
            var copy = new Material(m) { name = m.name, hideFlags = HideFlags.DontSave };
            copy.SetVector(MHKLitIds.UVScroll, Vector4.zero);
            var flipbook = m.GetVector(MHKLitIds.Flipbook);
            flipbook.y = 0f;
            copy.SetVector(MHKLitIds.Flipbook, flipbook);
            copies.Add(copy);
            return copy;
        }
    }
}
