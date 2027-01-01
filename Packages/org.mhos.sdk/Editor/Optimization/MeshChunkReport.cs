using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace MHK.Editor.Optimization
{
    /// <summary>What <see cref="MeshChunker.ChunkScene"/> did to one scene.</summary>
    public sealed class MeshChunkReport
    {
        public sealed class Entry
        {
            /// <summary>Path of the object below the Visual group.</summary>
            public string sourceName;
            public string meshName;
            /// <summary>Destroyed when <see cref="sourceMeshRemoved"/> is true.</summary>
            public Mesh sourceMesh;
            public string libraryPath;
            public int vertices, triangles;
            /// <summary>Vertices that at least one triangle uses.</summary>
            public int usedVertices;
            /// <summary>Longer horizontal side of the mesh in metres.</summary>
            public float extent;
            public int leafCount;
            public float minLeafSize, maxLeafSize;
            public int chunkCount, chunkVertices, chunkTriangles;
            public int minChunkTriangles, maxChunkTriangles;
            /// <summary>Components left on the original object, which is now the parent of the chunks.</summary>
            public List<string> keptComponents = new();
            public bool sourceMeshRemoved;
            public string sourceMeshNote = "kept: the scene has not been saved and checked yet";
        }

        public string scenePath;
        public readonly List<Entry> chunked = new();
        /// <summary>Meshes left unchanged, each with the reason.</summary>
        public readonly List<string> skipped = new();
        /// <summary>Number of renderers left out of the report because they are small.</summary>
        public int ignored;

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append($"[Optimize] {scenePath}: chunked {chunked.Count} meshes, skipped {skipped.Count}, ignored {ignored} small meshes.");
            foreach (var e in chunked) AppendEntry(sb, e);
            foreach (var s in skipped) sb.Append("\n  skipped " + s);
            return sb.ToString();
        }

        static void AppendEntry(StringBuilder sb, Entry e)
        {
            sb.Append($"\n  {e.sourceName} (mesh '{e.meshName}', {e.libraryPath}): {e.vertices} vertices ({e.usedVertices} used), " +
                      $"{e.triangles} triangles, extent {e.extent:0.#} m -> {e.leafCount} leaves of {e.minLeafSize:0.#}-{e.maxLeafSize:0.#} m, " +
                      $"{e.chunkCount} chunks, {e.chunkVertices} vertices, {e.chunkTriangles} triangles " +
                      $"(per chunk {e.minChunkTriangles}/{e.chunkTriangles / Mathf.Max(1, e.chunkCount)}/{e.maxChunkTriangles} min/avg/max); " +
                      $"source mesh {(e.sourceMeshRemoved ? "removed" : "kept")} ({e.sourceMeshNote})");
            if (e.keptComponents.Count > 0) sb.Append("; components kept on the parent: " + string.Join(", ", e.keptComponents));
        }
    }
}
