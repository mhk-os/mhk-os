using System.Collections.Generic;
using System.Linq;
using MHK.Race;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Editor.Tracks
{
    /// <summary>A flat road that follows the main racing line, for tracks without a modelled one.</summary>
    public static class RoadMesh
    {
        public const string RoadName = "Road";

        /// <summary>Fits the Road object of the open track scene to the main racing line again, after the line was edited.</summary>
        [MenuItem("MHK/Tracks/Update Road From Racing Line", priority = 1)]
        static void UpdateOpen() => TrackScenes.ForEachLoaded(scene =>
        {
            var filter = Find(scene);
            var runtime = TrackScenes.FindRuntime(scene);
            if (filter == null || runtime == null || runtime.MainPath == null) return null;
            Undo.RecordObject(filter.sharedMesh, "Update road");
            Fill(filter.sharedMesh, runtime.MainPath);
            filter.GetComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            EditorUtility.SetDirty(filter.sharedMesh);
            AssetDatabase.SaveAssetIfDirty(filter.sharedMesh);
            return $"[Tracks] {scene.path}: the road follows the racing line again.";
        });

        static MeshFilter Find(Scene scene) =>
            scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshFilter>(true))
                .FirstOrDefault(f => f.name == RoadName && f.sharedMesh != null && f.TryGetComponent<MeshCollider>(out _));

        /// <summary>Writes a strip along the closed line into the mesh, as wide as the line's nodes say.</summary>
        public static void Fill(Mesh mesh, TrackPath path)
        {
            var count = path.Count;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var distance = 0f;
            for (var i = 0; i <= count; i++)
            {
                var node = path.Nodes[i % count];
                var before = path.Nodes[(i + count - 1) % count].position;
                var after = path.Nodes[(i + 1) % count].position;
                var side = Vector3.Cross(Vector3.up, after - before).normalized * (node.width * 0.5f);
                if (i > 0) distance += Vector3.Distance(before, node.position);
                vertices.Add(node.position - side);
                vertices.Add(node.position + side);
                uvs.Add(new Vector2(0f, distance / node.width));
                uvs.Add(new Vector2(1f, distance / node.width));
                if (i == count) break;
                var v = i * 2;
                triangles.AddRange(new[] { v, v + 2, v + 1, v + 1, v + 2, v + 3 });
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }
    }
}
