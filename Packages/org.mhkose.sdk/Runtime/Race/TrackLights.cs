using System.Collections.Generic;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Race
{
    /// <summary>
    /// Fades out the track's less important point and spot lights on low and medium graphics, so that only a few of them
    /// light each pixel. Baked lights and kart headlights are left alone.
    /// </summary>
    public static partial class TrackLights
    {
        const float LowTierLightsPerPixel = 2f, MediumTierLightsPerPixel = 4f;
        const float FadeSeconds = 0.4f;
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

        /// <summary>Sorts the brightest first. Sorting with a delegate would allocate every frame.</summary>
        sealed class ByScore : IComparer<Lamp>
        {
            public static readonly ByScore Instance = new();
            public int Compare(Lamp a, Lamp b) => b.score.CompareTo(a.score);
        }

        /// <summary>Collects the lights of the scenes. Call it after the overlays have loaded and before the karts spawn.</summary>
        public static void Begin(Scene track, IReadOnlyList<Scene> overlays)
        {
            End();
            Collect(track);
            for (var i = 0; i < overlays.Count; i++) Collect(overlays[i]);
        }

        /// <summary>Turns all collected lights back on and forgets them.</summary>
        public static void End()
        {
            ShowAll();
            lamps.Clear();
            visible.Clear();
        }

        /// <summary>Call this once per frame.</summary>
        public static void Tick()
        {
            if (lamps.Count == 0) return;
            var race = RaceManager.Current;
            Tick(race != null ? race.RaceCamera : null, LightsPerPixel, Time.unscaledDeltaTime);
        }

        /// <summary>Updates the lights as seen from a camera. A budget of 0 turns every light on.</summary>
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

        /// <summary>Whether this is a point or spot light that is not baked.</summary>
        public static bool IsBudgeted(Light light)
        {
            if (light.type is not (LightType.Point or LightType.Spot)) return false;
            var baking = light.bakingOutput;
            return !(baking.isBaked && baking.lightmapBakeType == LightmapBakeType.Baked);
        }

        /// <summary>Share of the screen that the light's range covers, from 0 to 1.</summary>
        public static float ScreenShare(Camera cam, Light light)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            var view = cam.transform;
            return ScreenShare(cam, light.transform.position, light.range, view.position, view.forward, TanHalfFov(cam));
        }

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

        static void Show(Lamp lamp)
        {
            lamp.light.enabled = lamp.shown > 0f;
            lamp.light.color = lamp.colour * lamp.shown;
        }
    }
}
