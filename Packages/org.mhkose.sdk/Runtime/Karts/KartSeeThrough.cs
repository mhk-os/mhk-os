using System.Collections.Generic;
using MHK.Rendering;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace MHK.Karts
{
    /// <summary>Tints, fades and hides a kart. Faded materials are shared between karts.</summary>
    public sealed partial class KartSeeThrough
    {
        const float FadeSpeed = 3f;
        const float TintInRate = 6f, TintOutRate = 0.8f;
        const int OpacitySteps = 255;
        static readonly Color BurntTint = new(0.12f, 0.1f, 0.1f);
        const float RainbowHz = 2.5f, RainbowSaturation = 0.7f, RainbowBrightness = 1.8f;

        struct FadedRenderer
        {
            public Renderer renderer;
            public Material[] original;
            /// <summary>For each material slot, the index into the faded materials, or -1 to keep the original.</summary>
            public int[] sources;
            public Material[] shown;
            public ShadowCastingMode shadows;
        }

        sealed class SharedCopy
        {
            public Material material;
            public int users;
        }

        [AutoStaticsCleanup] static readonly Dictionary<(Material, int), SharedCopy> SharedCopies = new();

        readonly Transform root;
        readonly IKartView view;
        readonly Renderer[] tinted;
        readonly MaterialPropertyBlock block = new();
        readonly List<FadedRenderer> fadedRenderers = new();
        readonly List<Renderer> fadeScratch = new();
        readonly List<Renderer> hiddenRenderers = new();
        readonly List<Material> fadeSources = new();
        readonly List<Material> heldCopies = new();
        int heldStep = -1;
        Color tintColour = Color.white;
        float tintAmount;
        bool hidden;
        bool rainbowShown;

        public KartSeeThrough(Transform root, IKartView view, Renderer[] tinted)
        {
            this.root = root;
            this.view = view;
            this.tinted = tinted;
        }

        /// <summary>Opacity drawn now.</summary>
        public float ShownOpacity { get; private set; } = 1f;

        /// <summary>The alpha of the tint is its strength. The burnt look wins over it.</summary>
        public void UpdateTint(bool burned, Color tint, bool rainbow, float dt)
        {
            if (rainbow)
            {
                var c = Color.HSVToRGB(Mathf.Repeat(Time.time * RainbowHz, 1f), RainbowSaturation, 1f) * RainbowBrightness;
                c.a = 1f;
                ShowTint(c);
                rainbowShown = true;
                return;
            }
            var goal = burned ? BurntTint : tint;
            var target = Mathf.Clamp01(goal.a);
            var colour = target > 0f ? new Color(goal.r, goal.g, goal.b) : tintColour;
            if (Mathf.Approximately(tintAmount, target) && colour == tintColour && !rainbowShown) return;
            rainbowShown = false;
            tintColour = colour;
            tintAmount = Mathf.MoveTowards(tintAmount, target, dt * (target > tintAmount ? TintInRate : TintOutRate));
            ShowTint(Color.Lerp(Color.white, tintColour, tintAmount));
        }

        void ShowTint(Color shown)
        {
            foreach (var r in tinted)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(MHKLitIds.Tint, shown);
                r.SetPropertyBlock(block);
            }
        }

        public void UpdateFade(float target, float dt)
        {
            if (Mathf.Approximately(ShownOpacity, target)) return;
            ShownOpacity = target > 0f && target < ShownOpacity && view is Ghosts.GhostPlayer { Spectated: false }
                ? target : Mathf.MoveTowards(ShownOpacity, target, FadeSpeed * dt);
            if (ShownOpacity >= 1f)
            {
                EndFade();
                return;
            }
            if (fadedRenderers.Count == 0) BeginFade();
            var step = Mathf.Clamp(Mathf.RoundToInt(ShownOpacity * OpacitySteps), 0, OpacitySteps - 1);
            if (step != heldStep && fadedRenderers.Count > 0) ShowStep(step);
        }

        /// <summary>Attached effects stay visible.</summary>
        public void UpdateHidden(bool hide)
        {
            if (hide == hidden) return;
            hidden = hide;
            if (!hide)
            {
                foreach (var r in hiddenRenderers)
                    if (r != null) r.enabled = true;
                hiddenRenderers.Clear();
                return;
            }
            root.GetComponentsInChildren(fadeScratch);
            foreach (var r in fadeScratch)
            {
                if (!r.enabled || view.IsEffectAttachment(r.transform)) continue;
                r.enabled = false;
                hiddenRenderers.Add(r);
            }
            fadeScratch.Clear();
        }

        /// <summary>Has to be called when the kart visual is destroyed.</summary>
        public void ReleaseFadedMaterials()
        {
            ReleaseHeld();
        }

        void BeginFade()
        {
            root.GetComponentsInChildren(true, fadeScratch);
            foreach (var r in fadeScratch)
            {
                if (r is not MeshRenderer && r is not SkinnedMeshRenderer) continue;
                if (view.IsEffectAttachment(r.transform)) continue;
                TrySwapToFaded(r);
            }
            fadeScratch.Clear();
        }

        void TrySwapToFaded(Renderer r)
        {
            var original = r.sharedMaterials;
            int[] sources = null;
            for (var i = 0; i < original.Length; i++)
            {
                var m = original[i];
                if (m == null || m.shader == null || m.shader.name != MHKLitIds.ShaderName || m.GetFloat(MHKLitIds.DstBlend) != 0f) continue;
                if (sources == null)
                {
                    sources = new int[original.Length];
                    for (var j = 0; j < sources.Length; j++) sources[j] = -1;
                }
                var index = fadeSources.IndexOf(m);
                if (index < 0)
                {
                    index = fadeSources.Count;
                    fadeSources.Add(m);
                }
                sources[i] = index;
            }
            if (sources == null) return;
            fadedRenderers.Add(new FadedRenderer
            {
                renderer = r, original = original, sources = sources, shown = (Material[])original.Clone(), shadows = r.shadowCastingMode,
            });
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>
        /// Takes the new shared materials before it gives back the old ones, so one that is needed again is not
        /// destroyed.
        /// </summary>
        void ShowStep(int step)
        {
            var previous = heldStep;
            heldStep = step;
            var count = heldCopies.Count;
            foreach (var m in fadeSources) heldCopies.Add(Acquire(m, step));
            foreach (var f in fadedRenderers)
            {
                if (f.renderer == null) continue;
                for (var i = 0; i < f.sources.Length; i++)
                    if (f.sources[i] >= 0) f.shown[i] = heldCopies[count + f.sources[i]];
                f.renderer.sharedMaterials = f.shown;
            }
            if (previous >= 0)
                foreach (var m in fadeSources) Release(m, previous);
            heldCopies.RemoveRange(0, count);
        }

        static Material Acquire(Material source, int step)
        {
            if (!SharedCopies.TryGetValue((source, step), out var shared))
            {
                var copy = new Material(source) { name = source.name + " (faded)", renderQueue = (int)RenderQueue.Transparent };
                copy.SetFloat(MHKLitIds.SrcBlend, (float)BlendMode.SrcAlpha);
                copy.SetFloat(MHKLitIds.DstBlend, (float)BlendMode.OneMinusSrcAlpha);
                copy.SetOverrideTag("RenderType", "Transparent");
                var c = source.GetColor(MHKLitIds.BaseColor);
                c.a *= step / (float)OpacitySteps;
                copy.SetColor(MHKLitIds.BaseColor, c);
                SharedCopies[(source, step)] = shared = new SharedCopy { material = copy };
            }
            shared.users++;
            return shared.material;
        }

        static void Release(Material source, int step)
        {
            if (!SharedCopies.TryGetValue((source, step), out var shared) || --shared.users > 0) return;
            SharedCopies.Remove((source, step));
            Object.Destroy(shared.material);
        }

        void ReleaseHeld()
        {
            if (heldStep >= 0)
                foreach (var m in fadeSources) Release(m, heldStep);
            heldStep = -1;
            heldCopies.Clear();
        }

        void EndFade()
        {
            ShownOpacity = 1f;
            foreach (var f in fadedRenderers)
            {
                if (f.renderer == null) continue;
                f.renderer.sharedMaterials = f.original;
                f.renderer.shadowCastingMode = f.shadows;
            }
            fadedRenderers.Clear();
            ReleaseHeld();
            fadeSources.Clear();
        }
    }
}
