using UnityEngine;
using UnityEngine.Rendering;

namespace MHK.Powerups
{
    /// <summary>
    /// Draws a round texture on the ground below it, following slopes and bumps. Its size is set by the
    /// <see cref="BlackHoleTrap"/> or <see cref="TrackLobPowerup"/> that uses it.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("MHK/Powerups/Ground Decal")]
    public class GroundDecal : MonoBehaviour
    {
        const float MinVisibleRadius = 0.001f;
        const int Rings = 6;
        const float Lift = 0.04f, ProbeHeight = 1f, ProbeDepth = 3f;

        [Tooltip("Number of corners of the outline. More corners make it rounder.")]
        [SerializeField, Range(6, 64)] int segments = 24;
        [Tooltip("Layers the texture is drawn on.")]
        [SerializeField] LayerMask groundMask = ~0;

        Mesh mesh;
        MeshRenderer meshRenderer;
        Vector3[] vertices;
        float radius = -1f;

        /// <summary>Radius in metres. Changing it projects the decal onto the ground again. 0 hides it.</summary>
        public float Radius
        {
            get => Mathf.Max(0f, radius);
            set
            {
                value = Mathf.Max(0f, value);
                if (Mathf.Approximately(value, radius)) return;
                radius = value;
                Project();
            }
        }

        /// <summary>Moves the decal and projects it onto the ground again, even if the radius stays the same.</summary>
        public void Stamp(Vector3 position, Quaternion rotation, float radius)
        {
            transform.SetPositionAndRotation(position, rotation);
            this.radius = Mathf.Max(0f, radius);
            Project();
        }

        void Awake()
        {
            meshRenderer = GetComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            BuildTopology();
            if (radius < 0f) Radius = 0f;
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }

        void BuildTopology()
        {
            mesh = new Mesh { name = "GroundDecal" };
            mesh.MarkDynamic();
            var count = 1 + Rings * segments;
            vertices = new Vector3[count];
            var colors = new Color32[count];
            for (var i = 0; i < count; i++) colors[i] = new Color32(255, 255, 255, 255);
            mesh.vertices = vertices;
            mesh.uv = BuildUvs(count);
            mesh.colors32 = colors;
            mesh.triangles = BuildTriangles();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        Vector2[] BuildUvs(int count)
        {
            var uvs = new Vector2[count];
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (var r = 1; r <= Rings; r++)
            for (var s = 0; s < segments; s++)
            {
                var a = s * Mathf.PI * 2f / segments;
                var f = 0.5f * r / Rings;
                uvs[Index(r, s)] = new Vector2(0.5f + Mathf.Cos(a) * f, 0.5f + Mathf.Sin(a) * f);
            }
            return uvs;
        }

        int[] BuildTriangles()
        {
            var tris = new int[(segments + (Rings - 1) * segments * 2) * 3];
            var t = 0;
            for (var s = 0; s < segments; s++)
            {
                var n = (s + 1) % segments;
                tris[t++] = 0; tris[t++] = Index(1, n); tris[t++] = Index(1, s);
            }
            for (var r = 1; r < Rings; r++)
            for (var s = 0; s < segments; s++)
            {
                var n = (s + 1) % segments;
                int a = Index(r, s), b = Index(r, n), c = Index(r + 1, s), d = Index(r + 1, n);
                tris[t++] = a; tris[t++] = b; tris[t++] = c;
                tris[t++] = b; tris[t++] = d; tris[t++] = c;
            }
            return tris;
        }

        int Index(int ring, int segment) => 1 + (ring - 1) * segments + segment;

        void Project()
        {
            if (mesh == null) return;
            meshRenderer.enabled = radius > MinVisibleRadius;
            if (!meshRenderer.enabled) return;
            var up = transform.up;
            var right = transform.right;
            var forward = transform.forward;
            var centre = transform.position;
            vertices[0] = Ground(centre, up);
            for (var r = 1; r <= Rings; r++)
            for (var s = 0; s < segments; s++)
            {
                var a = s * Mathf.PI * 2f / segments;
                var planar = centre + (right * Mathf.Cos(a) + forward * Mathf.Sin(a)) * (radius * r / Rings);
                vertices[Index(r, s)] = Ground(planar, up);
            }
            mesh.SetVertices(vertices);
            mesh.RecalculateBounds();
        }

        Vector3 Ground(Vector3 planar, Vector3 up)
        {
            var world = ItemPhysics.TryGroundAlong(planar, up, ProbeHeight, ProbeDepth, out var hit, groundMask)
                ? hit.point + hit.normal * Lift
                : planar + up * Lift;
            return transform.InverseTransformPoint(world);
        }
    }
}
