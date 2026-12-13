using MHK.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MHK.Karts
{
    /// <summary>Two streams of wind shared by all racers and views. Each active mesh advances once per frame.</summary>
    internal sealed class SlipstreamWind : System.IDisposable
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        readonly MaterialPropertyBlock tint = new();
        readonly Material material;
        readonly bool low = GraphicsQuality.Tier == GraphicsPreset.Low;
        Stream flecks, tunnel;

        internal SlipstreamWind()
        {
            var cfg = GameRoot.Instance.Config;
            material = cfg.engineArcMaterial != null ? cfg.engineArcMaterial : cfg.engineSparkMaterial;
        }

        public void Dispose()
        {
            flecks?.Dispose();
            tunnel?.Dispose();
        }

        internal void ShowWorld(Camera cam, Transform kart, bool boosting, float strength)
        {
            // In other views the wind travels from the follower's front wheels to just behind its tail.
            var start = new Vector3(0f, 0.76f, boosting ? 0.9f : 0.65f);
            var size = new Vector3(1.16f, 0.87f, boosting ? 3f : 1.65f);
            var pose = kart.localToWorldMatrix * Matrix4x4.TRS(start, Quaternion.identity, size);
            Draw(cam, boosting, pose, strength, GameLayers.Kart);
        }

        internal void ShowChase(Camera cam, Transform kart, bool pov, bool boosting, float strength)
        {
            // Start at the driver's depth, not out on the road. Limit the opening as the boom pulls in or out.
            var eye = cam.transform;
            var centre = pov ? Vector3.forward : eye.InverseTransformPoint(kart.TransformPoint(Vector3.up * 0.76f));
            centre.z = Mathf.Max(centre.z, cam.nearClipPlane * 10f);
            var halfHeight = centre.z * Mathf.Tan(0.5f * Mathf.Deg2Rad * cam.fieldOfView);
            var halfWidth = halfHeight * cam.aspect;
            centre.x = Mathf.Clamp(centre.x, -0.16f * halfWidth, 0.16f * halfWidth);
            centre.y = Mathf.Clamp(centre.y, -0.2f * halfHeight, 0.2f * halfHeight);
            var width = Mathf.Clamp(1.16f, (boosting ? 0.2f : 0.12f) * halfWidth, 0.48f * halfWidth);
            var height = Mathf.Clamp(0.91f, (boosting ? 0.32f : 0.2f) * halfHeight, 0.66f * halfHeight);

            // The mesh runs from z = 0 to -1. Aim its axis at the eye so every lane keeps the same
            // vanishing point, even when the kart sits below the middle of the viewport.
            var travel = boosting ? 0.9f : 0.28f;
            var pose = Matrix4x4.TRS(centre, Quaternion.identity, new Vector3(width, height, centre.z * travel));
            pose.m02 = centre.x * travel;
            pose.m12 = centre.y * travel;
            Draw(cam, boosting, eye.localToWorldMatrix * pose, strength, GameLayers.Default);
        }

        void Draw(Camera cam, bool boosting, Matrix4x4 pose, float alpha, int layer)
        {
            var stream = boosting
                ? (tunnel ??= new Stream(true, low ? 24 : 48))
                : (flecks ??= new Stream(false, low ? 8 : 16));
            tint.SetColor(BaseColor, new Color(0.96f, 0.985f, 1f, alpha));
            var draw = new RenderParams(material)
            {
                camera = cam, layer = layer, matProps = tint,
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
            };
            Graphics.RenderMesh(draw, stream.CurrentMesh(), 0, pose);
        }

        sealed class Stream : System.IDisposable
        {
            const int Steps = 4;
            readonly Mesh mesh;
            readonly Vector3[] vertices;
            readonly Lane[] lanes;
            int frame = -1;

            readonly struct Lane
            {
                public readonly Vector3 radial, edge;
                public readonly float phase, rate, length;

                public Lane(int i, int count, bool boosting)
                {
                    // Irregular spacing and independent phases without touching the race's random state.
                    var variation = Mathf.Sin(13.71f * i);
                    var angle = 2f * Mathf.PI * (i + 0.34f * variation) / count;
                    var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                    radial = direction * (1f + 0.08f * Mathf.Sin(4.39f * i));
                    var width = (i & 1) == 0 ? 0.065f : 0.16f;
                    edge = new Vector3(-direction.y, direction.x, 0f) * (boosting ? width : width * 0.6f);
                    phase = Mathf.Repeat(0.618034f * i, 1f);
                    rate = (boosting ? 3.2f : 2.4f) + 0.44f * Mathf.Sin(2.23f * i);
                    length = (boosting ? 0.29f : 0.23f) + 0.09f * variation;
                }
            }

            internal Stream(bool boosting, int count)
            {
                lanes = new Lane[count];
                vertices = new Vector3[count * (Steps + 1) * 2];
                var uv = new Vector2[vertices.Length];
                var colors = new Color32[vertices.Length];
                var triangles = new int[count * Steps * 6];
                var v = 0;
                var index = 0;
                for (var i = 0; i < count; i++)
                {
                    lanes[i] = new Lane(i, count, boosting);
                    var alpha = (i & 1) == 0 ? 0.46f : 0.2f;
                    for (var j = 0; j <= Steps; j++)
                    {
                        var t = (float)j / Steps;
                        uv[v] = new Vector2(t, 0f);
                        uv[v + 1] = new Vector2(t, 1f);
                        colors[v] = colors[v + 1] = new Color(1f, 1f, 1f, alpha * Mathf.Sin(Mathf.PI * t));
                        if (j > 0)
                        {
                            triangles[index++] = v - 2;
                            triangles[index++] = v - 1;
                            triangles[index++] = v;
                            triangles[index++] = v;
                            triangles[index++] = v - 1;
                            triangles[index++] = v + 1;
                        }
                        v += 2;
                    }
                }
                mesh = new Mesh { name = boosting ? "Slipstream Tunnel" : "Slipstream Flecks" };
                mesh.MarkDynamic();
                CurrentMesh();
                mesh.uv = uv;
                mesh.colors32 = colors;
                mesh.triangles = triangles;
                mesh.bounds = new Bounds(Vector3.back * 0.5f, new Vector3(3f, 3f, 1f));
            }

            internal Mesh CurrentMesh()
            {
                if (frame == Time.frameCount) return mesh;
                frame = Time.frameCount;
                var time = Time.time;
                var v = 0;
                for (var i = 0; i < lanes.Length; i++)
                {
                    ref readonly var lane = ref lanes[i];
                    var head = Mathf.Repeat(time * lane.rate + lane.phase, 1f) * (1f + lane.length);
                    var start = Mathf.Max(0f, head - lane.length);
                    var span = Mathf.Min(head, 1f) - start;
                    var edge = lane.edge * (span / lane.length);
                    for (var j = 0; j <= Steps; j++)
                    {
                        var t = (float)j / Steps;
                        var travel = start + span * t;
                        var centre = lane.radial * (1f + 0.22f * travel);
                        centre.z = -travel;
                        var taper = edge * (4f * t * (1f - t));
                        vertices[v++] = centre - taper;
                        vertices[v++] = centre + taper;
                    }
                }
                mesh.SetVertices(vertices, 0, vertices.Length, MeshUpdateFlags.DontRecalculateBounds);
                return mesh;
            }

            public void Dispose() => Object.Destroy(mesh);
        }
    }
}
