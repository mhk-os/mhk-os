using System;
using MHK.Core;
using MHK.Effects;
using UnityEngine;

namespace MHK.Cameras
{
    /// <summary>Widens the view of the race camera and adds speed lines as the kart gets faster.</summary>
    [Serializable]
    public class CameraSpeedFeel
    {
        const float FallbackAspect = 16f / 9f;
        const float MinAspect = 0.01f;

        [Tooltip("Width of the view. Larger values give a wider field of view.")]
        [SerializeField] private float viewX = 0.8f;
        [Tooltip("How quickly the view widens during a boost. Higher values are faster.")]
        [SerializeField] private float fovBoostRise = 4f;
        [Tooltip("How quickly the view narrows after a boost. Higher values are faster.")]
        [SerializeField] private float fovBoostFall = 2f;
        [Tooltip("Share of the normal top speed at which the view starts to widen.")]
        [Range(0, 1)] [SerializeField] private float speedFovFrom = 0.3f;
        [Tooltip("Share of the normal top speed at which speed lines start to show.")]
        [Range(0, 1)] [SerializeField] private float speedLinesFrom = 0.6f;
        [Tooltip("How quickly both effects follow the kart's speed. Higher values are faster.")]
        [SerializeField] private float speedFollowRate = 3f;
        [Tooltip("Strength a full boost adds to the speed lines.")]
        [Min(0)] [SerializeField] private float boostLines = 0.6f;
        [Tooltip("Extra field of view in degrees at which a boost adds all of Boost Lines.")]
        [Min(0.1f)] [SerializeField] private float boostLinesFullFov = 10f;
        [Tooltip("Most the view can widen in total, in degrees.")]
        [Min(0)] [SerializeField] private float maxExtraFov = 20f;

        Camera cam;
        SpeedLines lines;
        float fovBoost;
        float shownSpeed01;

        public void Bind(Camera camera, SpeedLines speedLines)
        {
            cam = camera;
            lines = speedLines;
        }

        /// <summary>The next update starts without any speed effect.</summary>
        public void ResetState()
        {
            fovBoost = 0f;
            shownSpeed01 = 0f;
        }

        /// <summary>Turns the speed lines off.</summary>
        public void Hide()
        {
            if (lines != null) lines.Set(0f, 0f, 0f);
        }

        /// <summary>Takes the boost in degrees of field of view and the speed as a share of the top speed.</summary>
        public void Tick(float boostGoal, float speed01, bool active, float presetFov, float presetLines, float dt)
        {
            fovBoost = Mathf.Lerp(fovBoost, boostGoal, Smoothing.Factor(boostGoal > fovBoost ? fovBoostRise : fovBoostFall, dt));
            shownSpeed01 = Mathf.Lerp(shownSpeed01, speed01, Smoothing.Factor(speedFollowRate, dt));
            var extraFov = active ? Mathf.Min(maxExtraFov, presetFov * SpeedRamp(speedFovFrom, shownSpeed01) + fovBoost) : 0f;
            if (lines != null)
            {
                var strength = active
                    ? presetLines * SpeedRamp(speedLinesFrom, shownSpeed01) + boostLines * Mathf.Clamp01(fovBoost / boostLinesFullFov)
                    : 0f;
                lines.Set(strength, shownSpeed01 + fovBoost / boostLinesFullFov, dt);
            }
            ApplyFov(extraFov);
        }

        void ApplyFov(float extraFov)
        {
            var aspect = cam.aspect > MinAspect ? cam.aspect : FallbackAspect;
            var hfov = 2f * Mathf.Atan(viewX) * Mathf.Rad2Deg + extraFov;
            cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(hfov, aspect);
        }

        static float SpeedRamp(float from, float speed01) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, 1f, speed01));
    }
}
