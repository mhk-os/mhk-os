using System.Collections.Generic;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Race
{
    /// <summary>
    /// Keeps the realtime point and spot lights of the running race's track within the light budget of the graphics
    /// tier. Forward+ shades a pixel once for every light whose range reaches it, so a light costs every pixel its range
    /// covers on screen. The 56 lanterns of Booo! reach 75 m and shaded most pixels 6 to 16 times. On the Low and Medium
    /// tiers the lights brightest at the race camera stay lit each frame until the screen shares of their ranges add up
    /// to the tier's lights per pixel. The others fade out and are turned off, and High keeps them all. Baked lights and
    /// lights turned off in the scene are left alone, and kart headlights (KartHeadlights) keep their own budget. The
    /// race's end lights everything again.
    /// </summary>
    public static partial class TrackLights
    {
        // Lights shading a pixel on average, the screen shares of the lit lights' ranges summed. Each costs about as much
        // as a fifth of Booo!'s unlit frame. Booo! looks the same with 4 of its lanterns lit, and with 2 the karts and the
        // road ahead keep their red light.
        const float LowTierLightsPerPixel = 2f, MediumTierLightsPerPixel = 4f;
        const float FadeSeconds = 0.4f;
        // A lit light keeps its place until another light is this much nearer (for its brightness), so lights at the edge
        // of the budget do not swap back and forth.
        const float KeepFactor = 1.2f;
        const float MinDistanceSq = 1f;

        sealed class Lamp
        {
            public Light light;
            public Color colour;
            public float shown = 1f, score, share;
            public bool wanted = true;
        }

        [AutoStaticsCleanup] static readonly List<Lamp> lamps = new();
        [AutoStaticsCleanup] static readonly List<Lamp> visible = new();
        [AutoStaticsCleanup] static bool limited;
        [NoAutoStaticsCleanup] static readonly Plane[] planes = new Plane[6];

        // Brightest first. A comparer object, as sorting with a delegate would allocate every frame.
        sealed class ByScore : IComparer<Lamp>
        {
            public static readonly ByScore Instance = new();
            public int Compare(Lamp a, Lamp b) => b.score.CompareTo(a.score);
        }

        /// <summary>
        /// Takes the realtime point and spot lights of <paramref name="track"/> and <paramref name="overlays"/> into the
        /// budget. Call when the variant's overlays have loaded, before the karts spawn.
        /// </summary>
        public static void Begin(Scene track, IReadOnlyList<Scene> overlays)
        {
            End();
            Collect(track);
            for (var i = 0; i < overlays.Count; i++) Collect(overlays[i]);
        }

        /// <summary>Lights every light of the race's track as the scene had it and forgets them.</summary>
        public static void End()
        {
            ShowAll();
            lamps.Clear();
            visible.Clear();
        }

        /// <summary>Per frame, lights what the race camera sees best within the tier's budget and fades the other lights.</summary>
        public static void Tick()
        {
            if (lamps.Count == 0) return;
            var race = RaceManager.Current;
            Tick(race != null ? race.RaceCamera : null, LightsPerPixel, Time.unscaledDeltaTime);
        }

        /// <summary>
        /// One step of <see cref="Tick()"/> seen from <paramref name="cam"/>, with <paramref name="lightsPerPixel"/> as the
        /// budget (0 lights every light) and <paramref name="deltaTime"/> seconds of fading.
        /// </summary>
        public static void Tick(Camera cam, float lightsPerPixel, float deltaTime)
        {
            if (lamps.Count == 0) return;
            if (lightsPerPixel <= 0f)
            {
                if (limited) ShowAll();
                return;
            }
            if (cam == null) return;
            limited = true;
            Choose(cam, lightsPerPixel);
            var step = deltaTime / FadeSeconds;
            for (var i = 0; i < lamps.Count; i++)
            {
                var lamp = lamps[i];
                if (lamp.light == null) continue;
                var shown = Mathf.MoveTowards(lamp.shown, lamp.wanted ? 1f : 0f, step);
                if (Mathf.Approximately(shown, lamp.shown) && lamp.light.enabled == (shown > 0f)) continue;
                lamp.shown = shown;
                Show(lamp);
            }
        }

        /// <summary>Whether the budget counts <paramref name="light"/>: a point or spot light that is not baked.</summary>
        public static bool IsBudgeted(Light light)
        {
            if (light.type is not (LightType.Point or LightType.Spot)) return false;
            var baking = light.bakingOutput;
            return !(baking.isBaked && baking.lightmapBakeType == LightmapBakeType.Baked);
        }

        /// <summary>Share of <paramref name="cam"/>'s screen within the range of <paramref name="light"/>, as the budget counts it (0 to 1).</summary>
        public static float ScreenShare(Camera cam, Light light)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            var view = cam.transform;
            return ScreenShare(cam, light.transform.position, light.range, view.position, view.forward, TanHalfFov(cam));
        }

        // Ranks the lights in view by their brightness at the camera and keeps the best until the budget is spent. A light
        // too wide for what is left gives its place to smaller ones further down.
        static void Choose(Camera cam, float budget)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            var eye = cam.transform.position;
            var forward = cam.transform.forward;
            var tanHalfFov = TanHalfFov(cam);
            visible.Clear();
            for (var i = 0; i < lamps.Count; i++)
            {
                var lamp = lamps[i];
                var keep = lamp.wanted;
                lamp.wanted = false;
                if (lamp.light == null || !lamp.light.gameObject.activeInHierarchy) continue;
                var centre = lamp.light.transform.position;
                lamp.share = ScreenShare(cam, centre, lamp.light.range, eye, forward, tanHalfFov);
                if (lamp.share <= 0f) continue;
                lamp.score = lamp.light.intensity / Mathf.Max((centre - eye).sqrMagnitude, MinDistanceSq);
                if (keep) lamp.score *= KeepFactor * KeepFactor;
                visible.Add(lamp);
            }
            visible.Sort(ByScore.Instance);
            var spent = 0f;
            for (var i = 0; i < visible.Count; i++)
            {
                if (spent + visible[i].share > budget) continue;
                visible[i].wanted = true;
                spent += visible[i].share;
            }
        }

        // Share of the screen within the light's range: 0 out of view, 1 with the camera inside the range (or the range
        // reaching behind it). Else the range's disc on screen, cut to the screen's edges.
        static float ScreenShare(Camera cam, Vector3 centre, float range, Vector3 eye, Vector3 forward, float tanHalfFov)
        {
            for (var i = 0; i < planes.Length; i++)
                if (planes[i].GetDistanceToPoint(centre) < -range) return 0f;
            var depth = Vector3.Dot(centre - eye, forward);
            if ((centre - eye).sqrMagnitude <= range * range || depth <= range) return 1f;
            var halfHeight = 0.5f * range / (Mathf.Sqrt(depth * depth - range * range) * tanHalfFov);
            var halfWidth = halfHeight / cam.aspect;
            var middle = cam.WorldToViewportPoint(centre);
            var width = Mathf.Clamp01(middle.x + halfWidth) - Mathf.Clamp01(middle.x - halfWidth);
            var height = Mathf.Clamp01(middle.y + halfHeight) - Mathf.Clamp01(middle.y - halfHeight);
            return width * height * (Mathf.PI / 4f);
        }

        static float TanHalfFov(Camera cam) => Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);

        static float LightsPerPixel => GraphicsQuality.Tier switch
        {
            GraphicsPreset.Low => LowTierLightsPerPixel,
            GraphicsPreset.Medium => MediumTierLightsPerPixel,
            _ => 0f,
        };

        static void Collect(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var light in root.GetComponentsInChildren<Light>(true))
                {
                    if (!light.enabled || !IsBudgeted(light)) continue;
                    lamps.Add(new Lamp { light = light, colour = light.color });
                }
        }

        static void ShowAll()
        {
            limited = false;
            for (var i = 0; i < lamps.Count; i++)
            {
                var lamp = lamps[i];
                lamp.shown = 1f;
                lamp.wanted = true;
                if (lamp.light != null) Show(lamp);
            }
        }

        // Fading by colour leaves the intensity to the light's own animation (LightFlicker).
        static void Show(Lamp lamp)
        {
            lamp.light.enabled = lamp.shown > 0f;
            lamp.light.color = lamp.colour * lamp.shown;
        }
    }
}
