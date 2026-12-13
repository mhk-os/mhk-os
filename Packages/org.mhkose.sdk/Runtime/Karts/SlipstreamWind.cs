using MHK.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MHK.Karts
{
    /// <summary>One set of tapered white ribbons shared by all racers and views for the race.</summary>
    internal sealed class SlipstreamWind : System.IDisposable
    {
        enum Shape { Flecks, Tunnel, Rim }

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        readonly MaterialPropertyBlock tint = new();
        readonly Material material;
        readonly bool low = GraphicsQuality.Tier == GraphicsPreset.Low;
        Mesh flecks, tunnel, rim;

        internal SlipstreamWind()
        {
            var cfg = GameRoot.Instance.Config;
            material = cfg.engineArcMaterial != null ? cfg.engineArcMaterial : cfg.engineSparkMaterial;
        }

        public void Dispose()
        {
            Object.Destroy(flecks);
            Object.Destroy(tunnel);
            Object.Destroy(rim);
        }

        internal void ShowFlecks(Camera cam, Transform kart, float strength)
        {
            flecks ??= Build(Shape.Flecks, low ? 3 : 5, 4);
            var pose = kart.localToWorldMatrix;
            // Two staggered flights slip from the road ahead towards the nose, never behind the driver.
            for (var i = 0; i < 2; i++)
            {
                var t = Mathf.Repeat(Time.time * 3.2f + i * 0.5f, 1f);
                var offset = new Vector3(0f, 0.76f, 3.9f - 2.45f * t);
                var roll = Quaternion.AngleAxis(32f * i + 17f * t, Vector3.forward);
                var scale = new Vector3(0.82f + 0.45f * t, 0.53f, 1f);
                Draw(cam, flecks, pose * Matrix4x4.TRS(offset, Quaternion.identity, scale) * Matrix4x4.Rotate(roll),
                    strength * 4f * t * (1f - t), GameLayers.Kart);
            }
        }

        internal void ShowTunnel(Camera cam, Transform kart, float strength)
        {
            tunnel ??= Build(Shape.Tunnel, low ? 4 : 7, low ? 14 : 24);
            var pose = kart.localToWorldMatrix * Matrix4x4.TRS(Vector3.up * 0.72f, Quaternion.identity, new Vector3(1.13f, 0.8f, 1f));
            Draw(cam, tunnel, pose * Spin(410f), strength, GameLayers.Kart);
        }

        internal void ShowRim(Camera cam, float strength)
        {
            rim ??= Build(Shape.Rim, low ? 8 : 14, low ? 8 : 14);
            var depth = cam.nearClipPlane * 1.5f;
            var halfHeight = depth * Mathf.Tan(0.5f * Mathf.Deg2Rad * cam.fieldOfView);
            var scale = new Vector3(halfHeight * cam.aspect, halfHeight, 1f);
            // Spin in viewport space before stretching to the view's aspect so the inner ellipse stays clear.
            var pose = cam.transform.localToWorldMatrix * Matrix4x4.TRS(Vector3.forward * depth, Quaternion.identity, scale);
            Draw(cam, rim, pose * Spin(195f), strength * 0.82f, GameLayers.Default);
        }

        static Matrix4x4 Spin(float rate) => Matrix4x4.Rotate(Quaternion.AngleAxis(-Time.time * rate, Vector3.forward));

        void Draw(Camera cam, Mesh mesh, Matrix4x4 pose, float alpha, int layer)
        {
            tint.SetColor(BaseColor, new Color(1f, 1f, 1f, alpha));
            var draw = new RenderParams(material)
            {
                camera = cam, layer = layer, matProps = tint,
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
            };
            Graphics.RenderMesh(draw, mesh, 0, pose);
        }

        static Mesh Build(Shape shape, int count, int steps)
        {
            var vertices = new Vector3[count * (steps + 1) * 2];
            var uv = new Vector2[vertices.Length];
            var colors = new Color32[vertices.Length];
            var triangles = new int[count * steps * 6];
            var v = 0;
            var index = 0;
            for (var i = 0; i < count; i++)
            {
                var fine = (i & 1) != 0;
                var start = (float)i / count;
                for (var j = 0; j <= steps; j++)
                {
                    var t = (float)j / steps;
                    float sweep, radius, depth, width;
                    switch (shape)
                    {
                        case Shape.Flecks:
                            sweep = 0.035f;
                            radius = 0.78f + 0.24f * t;
                            depth = 0.19f * (i % 3) - (fine ? 0.36f : 0.56f) * t;
                            width = 0.036f;
                            break;
                        case Shape.Tunnel:
                            sweep = fine ? 0.4f : 0.62f;
                            radius = 0.91f + 0.42f * t;
                            depth = 2.5f - (fine ? 3.9f : 5.3f) * t;
                            width = 0.075f;
                            break;
                        default:
                            sweep = fine ? 0.065f : 0.14f;
                            radius = (fine ? 0.65f : 0.76f) + 0.62f * t;
                            depth = 0f;
                            width = 0.028f;
                            break;
                    }
                    var angle = 2f * Mathf.PI * (start + t * sweep);
                    var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                    var centre = radial * radius + Vector3.forward * depth;
                    var edge = radial * (width * (fine ? 0.48f : 1f) * Mathf.Sin(Mathf.PI * t));
                    vertices[v] = centre - edge;
                    vertices[v + 1] = centre + edge;
                    uv[v] = new Vector2(t, 0f);
                    uv[v + 1] = new Vector2(t, 1f);
                    colors[v] = colors[v + 1] = new Color(1f, 1f, 1f, 1f - t * t);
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
            var mesh = new Mesh { name = $"Slipstream {shape}", vertices = vertices, uv = uv, colors32 = colors, triangles = triangles };
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
