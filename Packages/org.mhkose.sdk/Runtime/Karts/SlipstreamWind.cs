using MHK.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MHK.Karts
{
    /// <summary>Rotating ribbons around the kart or just beyond the camera's near plane. The centre stays clear.</summary>
    internal sealed class SlipstreamWind
    {
        const float Turn = 2f * Mathf.PI;
        static readonly Color Blue = new(0.13f, 0.79f, 1f), Ice = new(0.86f, 0.98f, 1f), Gold = new(1f, 0.76f, 0.19f);
        readonly Transform root, rotor;
        readonly LineRenderer[] ribbons;
        float phase;

        internal SlipstreamWind(Transform parent, bool screen)
        {
            root = new GameObject(screen ? "Slipstream rim" : "Slipstream wind").transform;
            root.SetParent(parent, false);
            rotor = new GameObject("Twist").transform;
            rotor.SetParent(root, false);
            var cfg = GameRoot.Instance.Config;
            var material = cfg.engineArcMaterial != null ? cfg.engineArcMaterial : cfg.engineSparkMaterial;
            var taper = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.27f, 1f), new Keyframe(1f, 0f));
            ribbons = new LineRenderer[screen ? 6 : 3];
            var points = new Vector3[screen ? 18 : 32];
            for (var i = 0; i < ribbons.Length; i++)
            {
                var go = new GameObject("Ribbon") { layer = screen ? GameLayers.Default : parent.gameObject.layer };
                go.transform.SetParent(rotor, false);
                var line = ribbons[i] = go.AddComponent<LineRenderer>();
                line.useWorldSpace = false;
                line.sharedMaterial = material;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.widthCurve = taper;
                line.positionCount = points.Length;
                for (var j = 0; j < points.Length; j++)
                {
                    var t = (float)j / (points.Length - 1);
                    var angle = Turn * ((float)i / ribbons.Length + t * (screen ? 0.16f : 0.77f));
                    var radius = screen ? 0.75f + 0.43f * t + (i % 2) * 0.09f : 0.82f + 0.32f * t;
                    points[j] = new Vector3(radius * Mathf.Cos(angle), radius * Mathf.Sin(angle), screen ? 0f : 1.3f - 3.6f * t);
                }
                line.SetPositions(points);
            }
        }

        internal void Hide()
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }

        internal void ShowKart(KartSlipstream wake)
        {
            root.localPosition = Vector3.up * 0.6f;
            root.localScale = new Vector3(1.05f, 0.76f, wake.Boosting ? 1.35f : 1f);
            Spin(wake, 0.083f, 1f);
        }

        internal void ShowScreen(Camera cam, KartSlipstream wake)
        {
            var depth = cam.nearClipPlane * 2f;
            var halfHeight = depth * Mathf.Tan(0.5f * Mathf.Deg2Rad * cam.fieldOfView);
            root.localPosition = Vector3.forward * depth;
            root.localScale = new Vector3(halfHeight * cam.aspect, halfHeight, 1f);
            Spin(wake, halfHeight * 0.034f, 0.55f);
        }

        void Spin(KartSlipstream wake, float width, float rate)
        {
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            var burst = wake.Boosting;
            var strength = burst ? 1.3f : Mathf.Lerp(0.38f, 1f, wake.Charge);
            phase = Mathf.Repeat(phase - Time.deltaTime * rate * (burst ? 425f : 150f + 120f * wake.Charge), 360f);
            rotor.localRotation = Quaternion.AngleAxis(phase, Vector3.forward);
            for (var i = 0; i < ribbons.Length; i++)
            {
                var line = ribbons[i];
                var color = i % 2 == 0 ? Ice : burst ? Gold : Blue;
                color.a = 0.7f * strength;
                line.startColor = color;
                color.a = 0.08f * strength;
                line.endColor = color;
                line.widthMultiplier = width * strength * (i % 2 == 0 ? 1f : 1.4f);
            }
        }
    }
}
