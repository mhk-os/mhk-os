using System.Collections.Generic;
using MHK.Cameras;
using MHK.Core;
using MHK.Effects;
using MHK.Karts;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MHK.Race
{
    /// <summary>
    /// A flat aperture in the entry frame shows the same rays from the exit frame. The camera clips at the
    /// exit plane, so the aperture and the view behind it split a crossing kart without a second physics body.
    /// </summary>
    [DefaultExecutionOrder(998)] // After ChaseCamera, before the sky and weather follow the eye.
    sealed class PortalViews : MonoBehaviour
    {
        sealed class Window
        {
            public TrackZone gate;
            public BoxCollider box;
            public Material preview, surface;
            public RenderTexture texture;
            public Rect rect;
            public bool live;
        }

        static readonly int GateU = Shader.PropertyToID("_GateU");
        static readonly int GateV = Shader.PropertyToID("_GateV");
        // A rectangle clipped by four side planes has at most eight vertices.
        readonly Vector3[] polygon = new Vector3[8], scratch = new Vector3[8];
        readonly List<Window> windows = new();
        readonly Plane[] frustum = new Plane[6];
        readonly Vector3[] nearCorners = new Vector3[4];
        WeatherEffect[] weather;
        readonly List<Renderer> parts = new();
        readonly List<Renderer> occluded = new();
        readonly List<Material> materials = new();
        readonly List<Mesh> poses = new();
        readonly RenderPipeline.StandardRequest request = new();
        MaterialPropertyBlock properties;
        WorldSkyDome sky;
        Camera viewer, linked;
        ChaseCamera chase;
        int poseCount;
        bool liveView, separateSkies;
        int linkedRegion;
        Window occluder;

        internal static void Bind(TrackRuntime track, Camera camera, Shader shader)
        {
            if (camera == null || shader == null || !shader.isSupported) return;
            PortalViews views = null;
            foreach (var gate in track.Portals)
            {
                if (gate.portalWindow == null) continue;
                if (views == null)
                {
                    views = track.gameObject.AddComponent<PortalViews>();
                    views.Initialise(camera, track);
                }
                var surface = new Material(shader) { name = gate.portalWindow.name };
                // The shader keeps drawing in the last few centimetres before the crossing.
                var bounds = gate.portalWindow.localBounds;
                bounds.Expand(camera.nearClipPlane * 2f);
                gate.portalWindow.localBounds = bounds;
                views.windows.Add(new Window
                {
                    gate = gate, box = gate.GetComponent<BoxCollider>(), preview = gate.portalWindow.sharedMaterial, surface = surface
                });
            }
        }

        void Initialise(Camera camera, TrackRuntime track)
        {
            viewer = camera;
            viewer.TryGetComponent(out chase);
            foreach (var root in track.gameObject.scene.GetRootGameObjects())
            {
                var dome = root.GetComponentInChildren<WorldSkyDome>();
                if (dome == null || !dome.HasRegions) continue;
                sky = dome;
                break;
            }
            if (sky != null && sky.HasShelter)
                weather = FindObjectsByType<WeatherEffect>(FindObjectsInactive.Include);
            separateSkies = sky != null && sky.exteriorPanorama.x != 0f && (sky.interiorPanorama.x != 0f || sky.regions is { Length: > 0 });
            RenderPipelineManager.beginCameraRendering += CullOtherWorld;
            RenderPipelineManager.endCameraRendering += RestoreKarts;
            var go = new GameObject("Portal view");
            go.transform.SetParent(transform, false);
            linked = go.AddComponent<Camera>();
            linked.enabled = false;
            RenderDistance.Add(linked);
            var data = linked.GetUniversalAdditionalCameraData();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.requiresColorTexture = false;
            data.requiresDepthTexture = sky != null && sky.FadesToSky;
            properties = new MaterialPropertyBlock();
        }

        // A sky shell or the portal surface can hide a whole second copy of the pack from the main camera.
        void CullOtherWorld(ScriptableRenderContext context, Camera camera)
        {
            if (!liveView || (camera != viewer && camera != linked)) return;
            if (!separateSkies && (camera != viewer || occluder == null)) return;
            var eye = camera.transform.position;
            var world = !separateSkies ? 0 : camera == linked ? linkedRegion : sky.RegionAt(eye);
            for (var i = 0; i < Kart.All.Count; i++)
            {
                var kart = Kart.All[i];
                var centre = kart.transform.position;
                if (separateSkies ? sky.RegionAt(centre) == world : !occluder.gate.TryCrossing(eye, centre, out _)) continue;
                kart.GetComponentsInChildren(false, parts);
                foreach (var part in parts)
                {
                    if (!part.enabled || part.forceRenderingOff) continue;
                    if (!separateSkies && !BehindWindow(part.bounds, eye)) continue;
                    part.forceRenderingOff = true;
                    occluded.Add(part);
                }
            }
        }

        // Reject only bounds wholly behind the plane and inside the cone through the inscribed rectangle.
        // Keep parts that straddle the rim. DrawCrossings submits their other halves separately.
        bool BehindWindow(Bounds bounds, Vector3 eye)
        {
            var delta = bounds.center - eye;
            var depth = Vector3.Dot(delta, gateNormal);
            return depth - Radius(bounds, gateNormal) > gateDistance
                && Vector3.Dot(delta, left) > Radius(bounds, left) && Vector3.Dot(delta, right) > Radius(bounds, right)
                && Vector3.Dot(delta, bottom) > Radius(bounds, bottom) && Vector3.Dot(delta, top) > Radius(bounds, top);
        }

        Vector3 gateNormal, left, right, bottom, top;
        float gateDistance;

        void SetOccluder(Window window, Vector3 eye)
        {
            occluder = window;
            if (window == null) return;
            var entry = window.gate.transform;
            var box = window.box;
            var half = Vector3.Scale(box.size, entry.lossyScale) * (0.5f / Mathf.Sqrt(2f));
            var delta = entry.TransformPoint(box.center) - eye;
            gateNormal = entry.forward;
            gateDistance = Vector3.Dot(entry.position - eye, gateNormal);
            var x = entry.right * gateDistance - gateNormal * Vector3.Dot(delta, entry.right);
            var y = entry.up * gateDistance - gateNormal * Vector3.Dot(delta, entry.up);
            left = gateNormal * half.x + x;
            right = gateNormal * half.x - x;
            bottom = gateNormal * half.y + y;
            top = gateNormal * half.y - y;
        }

        void RestoreKarts(ScriptableRenderContext context, Camera camera)
        {
            if (camera != viewer && camera != linked) return;
            foreach (var part in occluded)
                if (part != null) part.forceRenderingOff = false;
            occluded.Clear();
        }

        void LateUpdate()
        {
            if (viewer == null || !viewer.isActiveAndEnabled) return;
            PlaceEye();
            var eye = viewer.transform.position;
            if (sky != null) sky.SetView(eye);
            var world = sky != null ? sky.RegionAt(eye) : 0;
            GeometryUtility.CalculateFrustumPlanes(viewer, frustum);
            var low = GraphicsQuality.Tier == GraphicsPreset.Low;
            // Low can afford one live view. A distant opening keeps the authored view instead of
            // submitting the entire destination for a few pixels, often behind other scenery.
            Window largest = null;
            float largestArea = 0f;
            foreach (var window in windows)
            {
                window.rect = default;
                var gate = window.gate;
                if (!gate.isActiveAndEnabled || !gate.portalWindow.enabled) continue;
                if (Vector3.Dot(gate.transform.forward, gate.transform.position - eye) <= 0f) continue;
                if (sky != null && world != sky.RegionAt(gate.transform.position)) continue;
                var bounds = gate.portalWindow.bounds;
                if (sky != null && sky.FadesToSky && bounds.SqrDistance(eye) >= sky.panoramaFog.y * sky.panoramaFog.y) continue;
                if (!GeometryUtility.TestPlanesAABB(frustum, bounds)) continue;
                var area = Aperture(gate.transform, bounds, out var rect);
                if (area <= 0f || (low && area < 0.032f)) continue;
                window.rect = rect;
                if (area <= largestArea) continue;
                largest = window;
                largestArea = area;
            }
            poseCount = 0;
            liveView = largest != null;
            if (!separateSkies) SetOccluder(low ? largest : null, eye);

            foreach (var window in windows)
            {
                var live = low ? window == largest : window.rect.width > 0f;
                if (window.live != live)
                {
                    window.live = live;
                    window.gate.portalWindow.sharedMaterial = live ? window.surface : window.preview;
                }
                if (!live) continue;
                DrawCrossings(window.gate);
                Render(window, window.rect);
            }
        }

        // The kart teleports at its centre. Until the chase boom follows, the eye is still on the entry side.
        // A first-person camera or rear view can cross before the kart instead.
        void PlaceEye()
        {
            if (chase == null || !chase.enabled || chase.Target == null) return;
            var eye = viewer.transform;
            var focus = chase.Target.transform.position;
            foreach (var window in windows)
            {
                var gate = window.gate;
                if (!gate.TryCrossing(focus, eye.position, out _)) continue;
                eye.SetPositionAndRotation(gate.ThroughPortal(eye.position), gate.PortalRotation * eye.rotation);
                break;
            }

            // The whole visible frustum can already be in the next world. Hand it off before the off-axis
            // projection collapses at zero eye distance, without advancing the camera by a single centimetre.
            foreach (var window in windows)
            {
                var gate = window.gate;
                var depth = Vector3.Dot(gate.transform.forward, gate.transform.position - eye.position);
                if (depth < 0f || depth > viewer.nearClipPlane || !NearPlaneThrough(gate)) continue;
                eye.SetPositionAndRotation(gate.ThroughPortal(eye.position), gate.PortalRotation * eye.rotation);
                break;
            }
        }

        bool NearPlaneThrough(TrackZone gate)
        {
            viewer.CalculateFrustumCorners(new Rect(0f, 0f, 1f, 1f), viewer.nearClipPlane,
                Camera.MonoOrStereoscopicEye.Mono, nearCorners);
            var eye = viewer.transform;
            foreach (var corner in nearCorners)
                if (!gate.TryCrossing(eye.position, eye.TransformPoint(corner), out _)) return false;
            return true;
        }

        // Intersect the window with the sides of the driving frustum. Don't clip against its near plane:
        // the eye can be closer to the window than the near clip, especially mid-crossing.
        float Aperture(Transform entry, Bounds bounds, out Rect rect)
        {
            rect = default;
            var eye = viewer.transform.position;
            var right = entry.right;
            var up = entry.up;
            var normal = entry.forward;
            var centre = bounds.center - normal * Vector3.Dot(normal, bounds.center - entry.position);
            var x = right * Radius(bounds, right);
            var y = up * Radius(bounds, up);
            polygon[0] = centre - x - y;
            polygon[1] = centre + x - y;
            polygon[2] = centre + x + y;
            polygon[3] = centre - x + y;
            int count = 4;
            var input = polygon;
            var output = scratch;
            for (var i = 0; i < 4; i++)
            {
                var plane = frustum[i];
                int next = 0;
                var a = input[count - 1];
                var da = plane.GetDistanceToPoint(a);
                for (var j = 0; j < count; j++)
                {
                    var b = input[j];
                    var db = plane.GetDistanceToPoint(b);
                    if (da * db < 0f) output[next++] = a + (b - a) * (da / (da - db));
                    if (db >= 0f) output[next++] = b;
                    a = b;
                    da = db;
                }
                if (next < 3) return 0f;
                count = next;
                (input, output) = (output, input);
            }
            var lo = Vector2.positiveInfinity;
            var hi = Vector2.negativeInfinity;
            var min = Vector2.one;
            var max = Vector2.zero;
            for (var i = 0; i < count; i++)
            {
                var offset = input[i] - eye;
                var p = new Vector2(Vector3.Dot(offset, right), Vector3.Dot(offset, up));
                lo = Vector2.Min(lo, p);
                hi = Vector2.Max(hi, p);
                var screen = viewer.WorldToViewportPoint(input[i]);
                min = Vector2.Min(min, screen);
                max = Vector2.Max(max, screen);
            }
            rect = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            if (rect.width < 0.0001f || rect.height < 0.0001f) return 0f;
            return (max.x - min.x) * (max.y - min.y);
        }

        static float Radius(Bounds bounds, Vector3 axis) =>
            Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)));

        static Vector4 Coordinate(Vector3 axis, Vector3 eye, float min, float span) =>
            new Vector4(axis.x, axis.y, axis.z, -Vector3.Dot(axis, eye) - min) / span;

        void Render(Window window, Rect rect)
        {
            var gate = window.gate;
            var exit = gate.respawnPoint;
            var eye = viewer.transform;
            linked.CopyFrom(viewer);
            linked.enabled = false;
            linked.rect = new Rect(0f, 0f, 1f, 1f);
            linked.allowMSAA = false;
            linked.useOcclusionCulling = false;
            // Use the exit as an off-centre near plane. The eye follows the driver, but the lens stays
            // parallel to the gate. This keeps the far plane finite even when looking across a gate.
            var entry = gate.transform;
            var depth = Vector3.Dot(entry.forward, entry.position - eye.position);
            var near = Mathf.Max(depth, 0.01f);
            var scale = near / depth;
            linked.transform.SetPositionAndRotation(gate.ThroughPortal(eye.position), exit.rotation);
            linked.ResetWorldToCameraMatrix();
            linked.ResetCullingMatrix();
            linked.nearClipPlane = near;
            linked.projectionMatrix = Matrix4x4.Frustum(rect.xMin * scale, rect.xMax * scale,
                rect.yMin * scale, rect.yMax * scale, near, viewer.farClipPlane);
            window.surface.SetVector(GateU, Coordinate(entry.right, eye.position, rect.xMin, rect.width));
            window.surface.SetVector(GateV, Coordinate(entry.up, eye.position, rect.yMin, rect.height));
            var size = GraphicsQuality.Tier switch { GraphicsPreset.Low => 384, GraphicsPreset.Medium => 640, _ => 896 };
            if (window.texture == null || window.texture.width != size)
            {
                if (window.texture != null) Destroy(window.texture);
                window.texture = new RenderTexture(size, size, 24) { name = gate.name, wrapMode = TextureWrapMode.Clamp };
                window.surface.mainTexture = window.texture;
            }
            request.destination = window.texture;
            linked.targetTexture = window.texture;
            // No recursion. The window itself must not sample a texture while it is being written.
            gate.portalWindow.forceRenderingOff = true;
            // Weather meshes follow the main eye in LateUpdate, after this offscreen pass. Never reuse the
            // preceding city frame's streaks or splashes when viewing a sheltered exit through a window.
            linkedRegion = sky != null ? sky.RegionAt(exit.position) : 0;
            var dry = weather != null && sky.IsSheltered(linkedRegion);
            if (dry) foreach (var effect in weather) effect.HideForPortal(true);
            try
            {
                if (sky != null) sky.SetView(exit.position);
                RenderPipeline.SubmitRenderRequest(linked, request);
            }
            finally
            {
                gate.portalWindow.forceRenderingOff = false;
                if (dry) foreach (var effect in weather) effect.HideForPortal(false);
                if (sky != null) sky.SetView(eye.position);
                linked.targetTexture = null;
            }
        }

        void DrawCrossings(TrackZone gate)
        {
            var entry = gate.transform;
            var exit = gate.respawnPoint;
            var map = Matrix4x4.TRS(exit.position, gate.PortalRotation, Vector3.one) * Matrix4x4.Translate(-entry.position);
            var inverse = map.inverse;
            for (var i = 0; i < Kart.All.Count; i++)
            {
                var kart = Kart.All[i];
                var centre = kart.transform.position;
                if (gate.Contains(centre)) DrawOtherHalf(kart, entry.position, entry.forward, map, linked);
                else if (gate.Contains(inverse.MultiplyPoint3x4(centre))) DrawOtherHalf(kart, exit.position, -exit.forward, inverse, viewer);
            }
        }

        // A wheel can reach the exit before the chassis. Draw its current pose in the opposite camera only.
        void DrawOtherHalf(Kart kart, Vector3 origin, Vector3 normal, Matrix4x4 map, Camera camera)
        {
            kart.GetComponentsInChildren(false, parts);
            var axis = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
            foreach (var r in parts)
            {
                if (!r.enabled || r.forceRenderingOff) continue;
                var bounds = r.bounds;
                if (Vector3.Dot(normal, origin - bounds.center) > Vector3.Dot(axis, bounds.extents)) continue;
                Mesh mesh;
                if (r is SkinnedMeshRenderer skin && skin.sharedMesh != null)
                {
                    if (poseCount == poses.Count) poses.Add(new Mesh { name = "Portal crossing" });
                    mesh = poses[poseCount++];
                    skin.BakeMesh(mesh);
                }
                else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter)) mesh = filter.sharedMesh;
                else continue;
                if (mesh == null) continue;
                r.GetSharedMaterials(materials);
                r.GetPropertyBlock(properties);
                var matrix = map * r.localToWorldMatrix;
                for (var i = 0; i < materials.Count && i < mesh.subMeshCount; i++)
                {
                    if (materials[i] == null) continue;
                    var draw = new RenderParams(materials[i])
                    {
                        camera = camera, layer = r.gameObject.layer, matProps = properties, receiveShadows = r.receiveShadows
                    };
                    Graphics.RenderMesh(draw, mesh, i, matrix);
                }
            }
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= CullOtherWorld;
            RenderPipelineManager.endCameraRendering -= RestoreKarts;
            RestoreKarts(default, viewer);
            foreach (var window in windows)
            {
                Destroy(window.surface);
                if (window.texture != null) Destroy(window.texture);
            }
            foreach (var mesh in poses) Destroy(mesh);
        }
    }
}
