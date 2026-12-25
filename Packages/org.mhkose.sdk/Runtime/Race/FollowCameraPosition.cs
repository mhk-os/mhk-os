using UnityEngine;

namespace MHK.Race
{
    /// <summary>Keeps a sky dome centred on the camera.</summary>
    /// <remarks>Must run after the cameras have moved.</remarks>
    [DefaultExecutionOrder(1000)]
    [AddComponentMenu("MHK/Track/Follow Camera Position")]
    public class FollowCameraPosition : MonoBehaviour
    {
        [Tooltip("Object to follow. If empty, it follows the main camera.")]
        [SerializeField] Transform target;
        [Tooltip("Follows the camera up and down too. When off, the object keeps its height and size and the settings below have no effect.")]
        [SerializeField] bool followHeight = true;
        [Tooltip("Where the horizon is painted on the dome, from 0 at its lowest point to 1 at the top. It is placed at eye level. A negative value puts the dome's pivot there.")]
        [Range(-1f, 1f)]
        [SerializeField] float horizon = -1f;
        [Tooltip("Keeps the lower edge of the dome at least this many degrees below eye level, so no gap shows at the horizon.")]
        [Range(0f, 30f)]
        [SerializeField] float lowerEdgeBelowHorizon = 2f;
        [Tooltip("Shrinks the dome so that it fits within this share of the camera's view distance. It looks the same from the camera. Zero turns this off.")]
        [Range(0f, 1f)]
        [SerializeField] float farClipFill = 0.9f;
        [Tooltip("Parts narrower than this share of the widest part, such as a sun flare, are ignored when the horizon is placed.")]
        [Range(0f, 1f)]
        [SerializeField] float shellMinWidth = 0.5f;

        Vector3 baseScale;
        Vector3 originalPosition;
        Bounds shell, all;
        bool measured;
        Transform cameraOwner;
        Camera targetCamera;

        void Start() => Measure();

        void Measure()
        {
            measured = true;
            baseScale = transform.localScale;
            originalPosition = transform.localPosition;
            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            var widest = 0f;
            foreach (var r in renderers) widest = Mathf.Max(widest, Width(r.bounds));
            var hasShell = false;
            for (var i = 0; i < renderers.Length; i++)
            {
                var b = renderers[i].bounds;
                b.center -= transform.position;
                if (i == 0) all = b;
                else all.Encapsulate(b);
                if (Width(b) < widest * shellMinWidth) continue;
                if (hasShell) shell.Encapsulate(b);
                else shell = b;
                hasShell = true;
            }
        }

        static float Width(Bounds b) => Mathf.Max(b.size.x, b.size.z);

        void LateUpdate()
        {
            var cam = target == null ? Camera.main : TargetCamera();
            var eye = target != null ? target : cam != null ? cam.transform : null;
            if (eye == null) return;
            Place(eye.position, cam != null ? cam.farClipPlane : 0f);
        }

        Camera TargetCamera()
        {
            if (cameraOwner != target)
            {
                cameraOwner = target;
                targetCamera = target.GetComponent<Camera>();
            }
            return targetCamera;
        }

        /// <summary>Puts the object back where the scene had it.</summary>
        public void RestorePlacement()
        {
            if (!measured) return;
            transform.localPosition = originalPosition;
            transform.localScale = baseScale;
            measured = false;
        }

        /// <summary>Places the object for a camera position. A far clip of 0 or less leaves its size alone.</summary>
        public void Place(Vector3 eye, float farClip)
        {
            if (!measured) Measure();
            if (!followHeight)
            {
                eye.y = transform.position.y;
                transform.position = eye;
                return;
            }
            var offset = new Vector3(0f, PivotHeight(), 0f);
            var scale = 1f;
            if (farClip > 0f && farClipFill > 0f)
            {
                var far = MaxCornerDistance(all, offset);
                var limit = farClip * farClipFill;
                if (far > limit) scale = limit / far;
            }
            transform.localScale = baseScale * scale;
            transform.position = eye + offset * scale;
        }

        float PivotHeight()
        {
            var min = shell.min;
            var max = shell.max;
            var height = max.y - min.y;
            var pivotY = horizon >= 0f ? -(min.y + horizon * height) : 0f;
            var radius = Mathf.Max(Mathf.Max(-min.x, max.x), Mathf.Max(-min.z, max.z));
            var edgeLimit = -radius * Mathf.Tan(lowerEdgeBelowHorizon * Mathf.Deg2Rad) - min.y;
            return height > 0f && pivotY > edgeLimit ? edgeLimit : pivotY;
        }

        static float MaxCornerDistance(Bounds b, Vector3 offset)
        {
            var far = 0f;
            for (var i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x,
                    (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                far = Mathf.Max(far, (corner + offset).magnitude);
            }
            return far;
        }
    }
}
