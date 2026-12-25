using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MHK.Core;
using MHK.Rendering;
using Unity.Collections;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace MHK.Race
{
    /// <summary>Replaces the track's water with HD water while the graphics options ask for it. Water is recognised by the names of materials and textures.</summary>
    public static partial class TrackWater
    {
        static readonly int WaveMap = Shader.PropertyToID("_WaveMap");
        static readonly int Detail = Shader.PropertyToID("_Detail");
        static readonly int DepthFade = Shader.PropertyToID("_DepthFade");
        static readonly int BaseOpaque = Shader.PropertyToID("_BaseOpaque");
        static readonly int FoamDepth = Shader.PropertyToID("_FoamDepth");
        static readonly int FoamWidthScale = Shader.PropertyToID("_FoamWidthScale");
        static readonly int MaskId = Shader.PropertyToID("_MHKWaterMaskId");
        const int WaterQueue = (int)RenderQueue.GeometryLast + 1;
        static readonly Regex LavaName = new("lava|magma", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        [AutoStaticsCleanup] static GameConfig race;
        [AutoStaticsCleanup] static bool shown;
        [AutoStaticsCleanup] static readonly List<(Renderer renderer, Material[] materials, Material[] hd)> swapped = new();
        [AutoStaticsCleanup] static readonly List<Material> copies = new();

        /// <summary>
        /// Call this after the overlays have loaded and before <see cref="TrackWeather.Begin"/> and
        /// <see cref="WorldSkyDome.Apply"/>.
        /// </summary>
        public static void Begin(GameConfig config)
        {
            End();
            race = config;
            Refresh();
        }

        public static void End()
        {
            race = null;
            Restore();
        }

        /// <summary>Matches the water to the graphics options. Call it whenever they change. Does nothing outside a race.</summary>
        public static void Refresh()
        {
            if (race == null || shown == GraphicsQuality.HdWater) return;
            if (!shown)
            {
                Swap(race);
                return;
            }
            Restore();
            TrackWeather.RedryWater();
        }

        static void Swap(GameConfig config)
        {
            shown = true;
            var shader = config.waterShader;
            if (shader == null || !shader.isSupported) return;
            var made = new Dictionary<Material, Material>();
            var materials = new List<Material>();
            var water = new List<(MeshRenderer renderer, Material[] hd, List<int> slots)>();
            var land = new List<MeshRenderer>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                if (r.GetComponentInParent<WorldSkyDome>(true) != null || r.GetComponentInParent<FollowCameraPosition>(true) != null) continue;
                r.GetSharedMaterials(materials);
                Material[] hd = null;
                List<int> slots = null;
                for (var i = 0; i < materials.Count; i++)
                {
                    var m = materials[i];
                    if (m == null) continue;
                    if (!made.TryGetValue(m, out var copy))
                    {
                        copy = IsWaterBody(m) ? HdCopy(m, shader, config.waterWaves) : null;
                        made[m] = copy;
                    }
                    if (copy == null) continue;
                    hd ??= materials.ToArray();
                    hd[i] = copy;
                    (slots ??= new List<int>()).Add(i);
                }
                if (hd != null) water.Add((r, hd, slots));
                else land.Add(r);
            }
            NarrowFoam(water, land);
            foreach (var (r, hd, _) in water)
            {
                swapped.Add((r, r.sharedMaterials, hd));
                r.sharedMaterials = hd;
            }
        }

        const float BankSlope = 1f / 7f;
        const float ShoreFoamShare = 0.05f;
        const int FoamScaleSteps = 20;

        static void NarrowFoam(List<(MeshRenderer renderer, Material[] hd, List<int> slots)> water, List<MeshRenderer> land)
        {
            var widths = WaterWidths(water, land);
            var narrowed = new Dictionary<(Material, int), Material>();
            foreach (var (r, hd, slots) in water)
            {
                if (!widths.TryGetValue(r, out var width)) continue;
                foreach (var i in slots)
                {
                    var shared = hd[i];
                    var steps = Mathf.Max(1, Mathf.RoundToInt(width * BankSlope * ShoreFoamShare / shared.GetFloat(FoamDepth) * FoamScaleSteps));
                    if (steps >= FoamScaleSteps) continue;
                    if (!narrowed.TryGetValue((shared, steps), out var copy))
                    {
                        var scale = (float)steps / FoamScaleSteps;
                        copy = new Material(shared) { name = $"{shared.name} (foam x{scale:0.00})", hideFlags = HideFlags.DontSave };
                        copy.SetFloat(FoamWidthScale, scale);
                        copies.Add(copy);
                        narrowed[(shared, steps)] = copy;
                    }
                    hd[i] = copy;
                }
            }
        }

        const int MaskTexels = 1024;
        const float MaskMinTexel = 0.25f;

        /// <summary>
        /// Estimates the width in metres of each renderer's water by drawing it from above into a mask. Water that is hidden
        /// or has no shore gets no entry.
        /// </summary>
        static Dictionary<Renderer, float> WaterWidths(List<(MeshRenderer renderer, Material[] hd, List<int> slots)> water,
            List<MeshRenderer> land)
        {
            var widths = new Dictionary<Renderer, float>();
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return widths;
            var drawn = water.Where(w => w.renderer.enabled && w.renderer.gameObject.activeInHierarchy).ToList();
            if (drawn.Count == 0 || drawn.Count > ushort.MaxValue) return widths;
            var maskMaterial = drawn[0].hd[drawn[0].slots[0]];
            var pass = maskMaterial.FindPass("WaterMask");
            if (pass < 0) return widths;
            var bounds = drawn[0].renderer.bounds;
            foreach (var w in drawn) bounds.Encapsulate(w.renderer.bounds);
            var covers = Covers(drawn, land, bounds, out var top);
            var texel = Mathf.Max(Mathf.Max(bounds.size.x, bounds.size.z) / MaskTexels, MaskMinTexel);
            var cols = Mathf.Max(1, Mathf.CeilToInt(bounds.size.x / texel));
            var rows = Mathf.Max(1, Mathf.CeilToInt(bounds.size.z / texel));
            var eye = new Vector3(bounds.center.x, top + 1f, bounds.center.z);
            var view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) *
                Matrix4x4.TRS(eye, Quaternion.LookRotation(Vector3.down, Vector3.forward), Vector3.one).inverse;
            var halfX = 0.5f * cols * texel;
            var halfZ = 0.5f * rows * texel;
            var projection = Matrix4x4.Ortho(-halfX, halfX, -halfZ, halfZ, 0f, eye.y - bounds.min.y + 1f);
            var target = new RenderTexture(cols, rows, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                { name = "Water width mask", hideFlags = HideFlags.DontSave };
            var readback = new Texture2D(cols, rows, TextureFormat.RGBA32, false, true) { name = "Water width mask", hideFlags = HideFlags.DontSave };
            var cmd = new CommandBuffer { name = "Water width mask" };
            try
            {
                cmd.SetRenderTarget(target);
                cmd.ClearRenderTarget(true, true, Color.clear);
                cmd.SetViewProjectionMatrices(view, projection);
                cmd.SetGlobalFloat(MaskId, 0f);
                foreach (var (r, slot) in covers) cmd.DrawRenderer(r, maskMaterial, slot, pass);
                for (var id = 1; id <= drawn.Count; id++)
                {
                    cmd.SetGlobalFloat(MaskId, id);
                    var (r, hd, slots) = drawn[id - 1];
                    foreach (var i in slots) cmd.DrawRenderer(r, hd[i], i, pass);
                }
                Graphics.ExecuteCommandBuffer(cmd);
                var active = RenderTexture.active;
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0, 0, cols, rows), 0, 0, false);
                RenderTexture.active = active;

                var measured = MaskWidths(readback.GetPixelData<Color32>(0), cols, rows, drawn.Count, texel);
                for (var id = 1; id <= drawn.Count; id++)
                    if (measured[id] > 0f) widths[drawn[id - 1].renderer] = measured[id];
            }
            finally
            {
                cmd.Release();
                target.Release();
                Free(target);
                Free(readback);
            }
            return widths;
        }

        static List<(Renderer renderer, int slot)> Covers(List<(MeshRenderer renderer, Material[] hd, List<int> slots)> drawn,
            List<MeshRenderer> land, Bounds water, out float top)
        {
            var covers = new List<(Renderer, int)>();
            var materials = new List<Material>();
            top = water.max.y;
            foreach (var r in land)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds;
                if (b.max.y < water.min.y || b.min.x > water.max.x || b.max.x < water.min.x || b.min.z > water.max.z || b.max.z < water.min.z) continue;
                r.GetSharedMaterials(materials);
                for (var i = 0; i < materials.Count; i++)
                {
                    if (!Opaque(materials[i])) continue;
                    covers.Add((r, i));
                    top = Mathf.Max(top, b.max.y);
                }
            }
            foreach (var (r, hd, slots) in drawn)
            {
                for (var i = 0; i < hd.Length; i++)
                {
                    if (slots.Contains(i) || !Opaque(hd[i])) continue;
                    covers.Add((r, i));
                    top = Mathf.Max(top, r.bounds.max.y);
                }
            }
            return covers;
        }

        static bool Opaque(Material m) =>
            m != null && m.renderQueue < (int)RenderQueue.AlphaTest && !m.IsKeywordEnabled(MHKLitIds.AlphaTestKeyword);

        static float[] MaskWidths(NativeArray<Color32> mask, int cols, int rows, int count, float texel)
        {
            var area = new long[count + 1];
            var shore = new long[count + 1];
            for (var y = 0; y < rows; y++)
            {
                for (var x = 0; x < cols; x++)
                {
                    var k = y * cols + x;
                    var id = MaskValue(mask, k);
                    if (id == 0 || id > count) continue;
                    area[id]++;
                    if (x == 0 || MaskValue(mask, k - 1) == 0) shore[id]++;
                    if (x == cols - 1 || MaskValue(mask, k + 1) == 0) shore[id]++;
                    if (y == 0 || MaskValue(mask, k - cols) == 0) shore[id]++;
                    if (y == rows - 1 || MaskValue(mask, k + cols) == 0) shore[id]++;
                }
            }
            var widths = new float[count + 1];
            for (var id = 1; id <= count; id++)
                if (area[id] > 0 && shore[id] > 0) widths[id] = 8f * area[id] * texel / (Mathf.PI * shore[id]);
            return widths;
        }

        static int MaskValue(NativeArray<Color32> mask, int k) => mask[k].r | mask[k].g << 8;

        /// <summary>
        /// Whether a material shows water. A flipbook texture named like water on a material with another name is an effect
        /// and does not count.
        /// </summary>
        static bool IsWaterBody(Material m)
        {
            if (m.shader == null || m.shader.name != MHKLitIds.ShaderName) return false;
            if (m.GetFloat(MHKLitIds.Fog) < 0.5f || m.GetFloat(MHKLitIds.Emission) >= 0.5f) return false;
            if (!TrackWeather.HasWaterName(m, out var byTexture) || (byTexture && m.IsKeywordEnabled(MHKLitIds.FlipbookKeyword))) return false;
            var texture = m.GetTexture(MHKLitIds.BaseMap);
            return !LavaName.IsMatch(m.name) && (texture == null || !LavaName.IsMatch(texture.name));
        }

        static Material HdCopy(Material m, Shader shader, Texture2D waves)
        {
            var hd = new Material(shader) { name = m.name + " (HD water)", hideFlags = HideFlags.DontSave };
            hd.SetTexture(MHKLitIds.BaseMap, m.GetTexture(MHKLitIds.BaseMap));
            hd.SetTextureScale(MHKLitIds.BaseMap, m.GetTextureScale(MHKLitIds.BaseMap));
            hd.SetTextureOffset(MHKLitIds.BaseMap, m.GetTextureOffset(MHKLitIds.BaseMap));
            hd.SetColor(MHKLitIds.BaseColor, m.GetColor(MHKLitIds.BaseColor));
            hd.SetColor(MHKLitIds.Tint, m.GetColor(MHKLitIds.Tint));
            hd.SetVector(MHKLitIds.UVScroll, m.GetVector(MHKLitIds.UVScroll));
            if (m.IsKeywordEnabled(MHKLitIds.FlipbookKeyword))
            {
                hd.EnableKeyword(MHKLitIds.FlipbookKeyword);
                hd.SetFloat(MHKLitIds.FlipbookOn, 1f);
                hd.SetTexture(MHKLitIds.FlipbookArray, m.GetTexture(MHKLitIds.FlipbookArray));
                hd.SetVector(MHKLitIds.Flipbook, m.GetVector(MHKLitIds.Flipbook));
            }
            if (waves != null) hd.SetTexture(WaveMap, waves);
            hd.SetFloat(Detail, 0f);
            hd.SetFloat(MHKLitIds.Fog, m.GetFloat(MHKLitIds.Fog));
            foreach (var id in new[] { MHKLitIds.SrcBlend, MHKLitIds.DstBlend, MHKLitIds.ZWrite, MHKLitIds.Cull })
                hd.SetFloat(id, m.GetFloat(id));
            hd.renderQueue = m.renderQueue;
            var src = (BlendMode)m.GetFloat(MHKLitIds.SrcBlend);
            var dst = (BlendMode)m.GetFloat(MHKLitIds.DstBlend);
            var opaque = dst == BlendMode.Zero;
            if (opaque || (src == BlendMode.SrcAlpha && dst == BlendMode.OneMinusSrcAlpha)) FadeByDepth(hd, opaque);
            else hd.SetOverrideTag("RenderType", "Transparent");
            copies.Add(hd);
            return hd;
        }

        /// <summary>
        /// Makes the water fade with its depth. It must draw after the opaque geometry, because the depth texture it reads
        /// must not contain the water itself.
        /// </summary>
        static void FadeByDepth(Material hd, bool opaque)
        {
            hd.SetFloat(DepthFade, 1f);
            hd.SetFloat(BaseOpaque, opaque ? 1f : 0f);
            hd.SetFloat(MHKLitIds.SrcBlend, (float)BlendMode.One);
            hd.SetFloat(MHKLitIds.DstBlend, (float)BlendMode.OneMinusSrcAlpha);
            hd.renderQueue = Mathf.Max(hd.renderQueue, WaterQueue);
            hd.SetOverrideTag("RenderType", "Transparent");
        }

        static void Restore()
        {
            shown = false;
            var current = new List<Material>();
            foreach (var (r, materials, hd) in swapped)
            {
                if (r == null) continue;
                r.GetSharedMaterials(current);
                if (current.SequenceEqual(hd)) r.sharedMaterials = materials;
            }
            swapped.Clear();
            foreach (var m in copies)
                if (m != null) Free(m);
            copies.Clear();
        }

        static void Free(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
