using System.Collections.Generic;
using MHK.Race;
using MHK.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MHK.Editor.Tracks
{
    /// <summary>
    /// Bakes a map of the highest solid surface at each point of a track. Rain and snow use it to leave the ground
    /// under roofs dry.
    /// </summary>
    public static class TrackCoverMapBaker
    {
        /// <summary>Texel size in metres, unless the track is too large for <see cref="MaxResolution"/>.</summary>
        public const float Texel = 1f;
        /// <summary>Longest side of the map in texels. Larger tracks get larger texels.</summary>
        public const int MaxResolution = 512;

        const float MinRange = 0.01f;
        const float EdgeTolerance = 1e-5f;

        readonly struct Part
        {
            public readonly MeshRenderer renderer;
            public readonly Mesh mesh;
            public readonly List<int> submeshes;

            public Part(MeshRenderer renderer, Mesh mesh, List<int> submeshes)
            {
                this.renderer = renderer;
                this.mesh = mesh;
                this.submeshes = submeshes;
            }
        }

        sealed class MeshTriangles
        {
            public Vector3[] vertices;
            public int[][] indices;
        }

        /// <summary>The highest surface at each texel. Negative infinity means there is none.</summary>
        sealed class Raster
        {
            public readonly float minX, minZ, texel;
            public readonly int width, height;
            public readonly float[] top;

            public Raster(float minX, float minZ, float texel, int width, int height)
            {
                this.minX = minX;
                this.minZ = minZ;
                this.texel = texel;
                this.width = width;
                this.height = height;
                top = new float[width * height];
                System.Array.Fill(top, float.NegativeInfinity);
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                float ax = (a.x - minX) / texel - 0.5f, az = (a.z - minZ) / texel - 0.5f;
                float bx = (b.x - minX) / texel - 0.5f, bz = (b.z - minZ) / texel - 0.5f;
                float cx = (c.x - minX) / texel - 0.5f, cz = (c.z - minZ) / texel - 0.5f;
                var area = (bx - ax) * (cz - az) - (bz - az) * (cx - ax);
                if (Mathf.Abs(area) < 1e-8f) return;
                var x0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(ax, Mathf.Min(bx, cx))));
                var x1 = Mathf.Min(width - 1, Mathf.FloorToInt(Mathf.Max(ax, Mathf.Max(bx, cx))));
                var z0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(az, Mathf.Min(bz, cz))));
                var z1 = Mathf.Min(height - 1, Mathf.FloorToInt(Mathf.Max(az, Mathf.Max(bz, cz))));
                var inv = 1f / area;
                for (var z = z0; z <= z1; z++)
                for (var x = x0; x <= x1; x++)
                {
                    var wa = ((bx - x) * (cz - z) - (bz - z) * (cx - x)) * inv;
                    var wb = ((cx - x) * (az - z) - (cz - z) * (ax - x)) * inv;
                    var wc = 1f - wa - wb;
                    if (wa < -EdgeTolerance || wb < -EdgeTolerance || wc < -EdgeTolerance) continue;
                    var y = wa * a.y + wb * b.y + wc * c.y;
                    var i = z * width + x;
                    if (y > top[i]) top[i] = y;
                }
            }
        }

        /// <summary>
        /// Bakes the map of a loaded track scene and overwrites an existing map in place. Returns null with a warning
        /// when the scene has no visible solid geometry.
        /// </summary>
        public static TrackCoverMap Bake(Scene trackScene, string assetPath)
        {
            var runtime = TrackScenes.FindRuntime(trackScene);
            var visual = runtime != null ? runtime.transform.Find(TrackRuntime.VisualGroup) : null;
            if (visual == null)
            {
                Debug.LogWarning($"TrackCoverMapBaker: scene '{trackScene.path}' has no TrackRuntime with a {TrackRuntime.VisualGroup} group, no cover map baked.");
                return null;
            }
            var parts = CollectParts(visual, out var bounds);
            if (parts.Count == 0)
            {
                Debug.LogWarning($"TrackCoverMapBaker: the {TrackRuntime.VisualGroup} group of '{trackScene.path}' has no opaque geometry, no cover map baked.");
                return null;
            }
            var texel = Mathf.Max(Texel, Mathf.Max(bounds.size.x, bounds.size.z) / MaxResolution);
            var raster = new Raster(bounds.min.x, bounds.min.z, texel,
                Mathf.Clamp(Mathf.CeilToInt(bounds.size.x / texel), 1, MaxResolution),
                Mathf.Clamp(Mathf.CeilToInt(bounds.size.z / texel), 1, MaxResolution));
            Rasterize(parts, raster);
            foreach (var root in trackScene.GetRootGameObjects())
            foreach (var sky in root.GetComponentsInChildren<WorldSkyDome>())
            foreach (var region in sky.ShelteredRegions)
            {
                var lo = region.min;
                var hi = region.max;
                lo.y = hi.y;
                raster.Triangle(lo, new Vector3(lo.x, hi.y, hi.z), hi);
                raster.Triangle(lo, hi, new Vector3(hi.x, hi.y, lo.z));
                bounds.Encapsulate(hi);
            }
            return Save(raster, bounds.min.y, Mathf.Max(bounds.size.y, MinRange), assetPath);
        }

        static List<Part> CollectParts(Transform visual, out Bounds bounds)
        {
            var parts = new List<Part>();
            var materials = new List<Material>();
            bounds = new Bounds();
            foreach (var r in visual.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled || r.forceRenderingOff || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                if (r.GetComponentInParent<FollowCameraPosition>(true) != null || r.GetComponentInParent<WorldSkyDome>(true) != null) continue;
                if (!r.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
                r.GetSharedMaterials(materials);
                List<int> submeshes = null;
                for (var i = 0; i < materials.Count && i < filter.sharedMesh.subMeshCount; i++)
                {
                    if (!Covers(materials[i])) continue;
                    submeshes ??= new List<int>();
                    submeshes.Add(i);
                }
                if (submeshes == null) continue;
                if (parts.Count == 0) bounds = r.bounds;
                else bounds.Encapsulate(r.bounds);
                parts.Add(new Part(r, filter.sharedMesh, submeshes));
            }
            return parts;
        }

        static bool Covers(Material m)
        {
            if (m == null) return false;
            var queue = m.renderQueue;
            if (queue < (int)RenderQueue.Geometry || queue >= (int)RenderQueue.AlphaTest) return false;
            if (m.IsKeywordEnabled(MHKLitIds.AlphaTestKeyword)) return false;
            return !m.HasProperty(MHKLitIds.Fog) || m.GetFloat(MHKLitIds.Fog) >= 0.5f;
        }

        static void Rasterize(List<Part> parts, Raster raster)
        {
            var meshes = new Dictionary<Mesh, MeshTriangles>();
            var world = new Vector3[0];
            foreach (var part in parts)
            {
                if (!meshes.TryGetValue(part.mesh, out var triangles))
                {
                    triangles = Read(part.mesh);
                    meshes.Add(part.mesh, triangles);
                }
                var local = triangles.vertices;
                if (world.Length < local.Length) world = new Vector3[local.Length];
                var toWorld = part.renderer.localToWorldMatrix;
                for (var v = 0; v < local.Length; v++) world[v] = toWorld.MultiplyPoint3x4(local[v]);
                foreach (var submesh in part.submeshes)
                {
                    var indices = triangles.indices[submesh];
                    if (indices == null) continue;
                    for (var t = 0; t + 2 < indices.Length; t += 3)
                        raster.Triangle(world[indices[t]], world[indices[t + 1]], world[indices[t + 2]]);
                }
            }
        }

        static MeshTriangles Read(Mesh mesh)
        {
            using var readback = MeshReadback.Of(mesh);
            var indices = new int[readback.SubMeshCount][];
            for (var s = 0; s < indices.Length; s++)
                if (readback.SubMesh(s).topology == MeshTopology.Triangles) indices[s] = readback.Indices(s);
            return new MeshTriangles { vertices = readback.Vertices(), indices = indices };
        }

        /// <summary>Stores heights from 1 upwards, because <see cref="TrackCoverMap"/> reads 0 as no surface.</summary>
        static TrackCoverMap Save(Raster raster, float minY, float range, string assetPath)
        {
            var data = new ushort[raster.top.Length];
            var scale = ushort.MaxValue / range;
            for (var i = 0; i < data.Length; i++)
                if (!float.IsNegativeInfinity(raster.top[i]))
                    data[i] = (ushort)Mathf.Clamp(Mathf.RoundToInt((raster.top[i] - minY) * scale), 1, ushort.MaxValue);

            var map = AssetDatabase.LoadAssetAtPath<TrackCoverMap>(assetPath);
            if (map == null)
            {
                if (AssetDatabase.LoadMainAssetAtPath(assetPath) != null) AssetDatabase.DeleteAsset(assetPath);
                map = ScriptableObject.CreateInstance<TrackCoverMap>();
                AssetDatabase.CreateAsset(map, assetPath);
            }
            var texture = HeightsTexture(map, assetPath, raster.width, raster.height);
            texture.SetPixelData(data, 0);
            texture.Apply(false, false);
            map.Assign(new Vector2(raster.minX, raster.minZ), new Vector2(raster.width, raster.height) * raster.texel, minY, range, texture);
            EditorUtility.SetDirty(texture);
            EditorUtility.SetDirty(map);
            AssetDatabase.SaveAssetIfDirty(map);
            return map;
        }

        static Texture2D HeightsTexture(TrackCoverMap map, string assetPath, int width, int height)
        {
            var texture = map.heights != null && AssetDatabase.GetAssetPath(map.heights) == assetPath ? map.heights : null;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                if (asset is not Texture2D stray || stray == texture) continue;
                AssetDatabase.RemoveObjectFromAsset(stray);
                Object.DestroyImmediate(stray, true);
            }
            if (texture == null)
            {
                texture = new Texture2D(width, height, TextureFormat.R16, false, true);
                AssetDatabase.AddObjectToAsset(texture, map);
            }
            else texture.Reinitialize(width, height, TextureFormat.R16, false);
            texture.name = map.name + " heights";
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            return texture;
        }
    }
}
