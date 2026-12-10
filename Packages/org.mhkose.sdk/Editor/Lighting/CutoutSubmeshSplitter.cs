using System.Collections.Generic;
using System.Linq;
using MHK.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MHK.Editor.Lighting
{
    /// <summary>Moves cut-out submeshes of baked renderers into child renderers that keep realtime shadows.</summary>
    internal static class CutoutSubmeshSplitter
    {
        const string CutoutSuffix = "_cutout";
        const string LibrarySuffix = "_CutoutSplits.asset";
        const string UndoName = "Split cut-out submeshes";
        const int UvChannels = 4;

        readonly struct CutMesh
        {
            public readonly Mesh Mesh;
            // The opaque rest of a mesh that cannot be changed in place (an imported model's), null when the source lost the cut-out submeshes.
            public readonly Mesh Opaque;
            public readonly int[] Submeshes;

            public CutMesh(Mesh mesh, Mesh opaque, int[] submeshes)
            {
                Mesh = mesh;
                Opaque = opaque;
                Submeshes = submeshes;
            }
        }

        /// <summary>
        /// Moves the cut-out submeshes of static renderers that also have opaque ones into a <c>_cutout</c> child. A mesh
        /// in a model library loses those submeshes and the cut-out mesh is stored next to it, so other scenes sharing the
        /// library reuse it. An imported model (FBX, glTF) cannot be changed, so its renderers get an opaque copy instead,
        /// stored with the cut-out mesh in <c>&lt;scene folder&gt;/&lt;scene&gt;/&lt;scene&gt;_CutoutSplits.asset</c>, which keeps only the
        /// meshes the scene uses. Returns the number of renderers split, 0 on a second run.
        /// </summary>
        public static int Split(Transform root)
        {
            var split = 0;
            var cutMeshes = new Dictionary<Mesh, CutMesh>();
            var library = new SplitLibrary(root.gameObject.scene);
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer == null) continue; // a lost cut-out child that RepairLostSplit removed
                RepairLostSplit(renderer);
                if (!TrackBakePreparer.NeverMoves(renderer, root)) continue;
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                var materials = renderer.sharedMaterials;
                if (!TryGetCutMesh(mesh, materials, cutMeshes, library, out var entry)) continue;
                CreateCutoutChild(renderer, materials, entry);
                split++;
            }
            library.DropUnused();
            return split;
        }

        // A split that removed the cut-out submeshes from an imported model's mesh lasted only until the model was
        // imported again. The cut-out child then has no mesh and the renderer too few materials for its submeshes, so the
        // renderer gets the model's materials back and is split again.
        static void RepairLostSplit(MeshRenderer renderer)
        {
            var child = renderer.transform.Find(renderer.name + CutoutSuffix);
            if (child == null || !child.TryGetComponent(out MeshFilter cutFilter) || cutFilter.sharedMesh != null) return;
            if (!renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return;
            var materials = ModelMaterials(filter.sharedMesh);
            if (materials == null || materials.Length != filter.sharedMesh.subMeshCount) return;
            Undo.DestroyObjectImmediate(child.gameObject);
            Undo.RecordObject(renderer, UndoName);
            renderer.sharedMaterials = materials;
        }

        // The materials the imported model gives the renderer of mesh, null when the mesh is not from a model.
        static Material[] ModelMaterials(Mesh mesh)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(mesh));
            if (model == null) return null;
            foreach (var f in model.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh == mesh && f.TryGetComponent(out MeshRenderer r)) return r.sharedMaterials;
            return null;
        }

        static bool TryGetCutMesh(Mesh mesh, Material[] materials, Dictionary<Mesh, CutMesh> cutMeshes, SplitLibrary library, out CutMesh entry)
        {
            if (cutMeshes.TryGetValue(mesh, out entry))
                return materials.Length == (entry.Opaque != null ? mesh.subMeshCount : entry.Mesh.subMeshCount + mesh.subMeshCount);
            var cut = Enumerable.Range(0, materials.Length).Where(i => TrackBakePreparer.IsCutout(materials[i])).ToArray();
            if (cut.Length == 0 || cut.Length == materials.Length || !GetOrCreateCutMesh(mesh, cut, materials.Length, library, out entry)) return false;
            cutMeshes[mesh] = entry;
            return true;
        }

        static bool GetOrCreateCutMesh(Mesh mesh, int[] cut, int materialCount, SplitLibrary library, out CutMesh entry)
        {
            var path = AssetDatabase.GetAssetPath(mesh);
            if (!string.IsNullOrEmpty(path) && !AssetDatabase.IsNativeAsset(mesh)) return SplitImported(mesh, cut, materialCount, library, out entry);
            // Split before by another scene sharing the model library (the mesh lost its cut-out submeshes): reuse that cut-out mesh.
            var existing = string.IsNullOrEmpty(path) ? null
                : AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().FirstOrDefault(m => m.name == mesh.name + CutoutSuffix);
            if (existing != null && cut.Length == existing.subMeshCount && materialCount == mesh.subMeshCount + existing.subMeshCount)
            {
                entry = new CutMesh(existing, null, cut);
                return true;
            }
            entry = default;
            if (materialCount != mesh.subMeshCount) return false;
            entry = new CutMesh(ExtractSubmeshes(mesh, cut, mesh.name + CutoutSuffix), null, cut);
            if (!string.IsNullOrEmpty(path)) AssetDatabase.AddObjectToAsset(entry.Mesh, path);
            if (!mesh.isReadable) MeshWriteScope.SetReadable(entry.Mesh, false);
            using (MeshWriteScope.Open(mesh)) RemoveSubmeshes(mesh, cut);
            EditorUtility.SetDirty(mesh);
            return true;
        }

        static bool SplitImported(Mesh mesh, int[] cut, int materialCount, SplitLibrary library, out CutMesh entry)
        {
            entry = default;
            if (materialCount != mesh.subMeshCount || !library.CanStore) return false;
            var opaque = Enumerable.Range(0, mesh.subMeshCount).Where(s => !cut.Contains(s)).ToArray();
            entry = new CutMesh(ExtractSubmeshes(mesh, cut, mesh.name + CutoutSuffix), ExtractSubmeshes(mesh, opaque, mesh.name), cut);
            if (!mesh.isReadable)
            {
                MeshWriteScope.SetReadable(entry.Mesh, false);
                MeshWriteScope.SetReadable(entry.Opaque, false);
            }
            library.Add(entry.Mesh);
            library.Add(entry.Opaque);
            return true;
        }

        static void CreateCutoutChild(MeshRenderer renderer, Material[] materials, CutMesh entry)
        {
            var go = renderer.gameObject;
            var flags = GameObjectUtility.GetStaticEditorFlags(go) & ~StaticEditorFlags.ContributeGI;
            var cutRenderer = RendererSettingsUtil.CreateChildRenderer(go, go.name + CutoutSuffix, entry.Mesh, flags);
            Undo.RegisterCreatedObjectUndo(cutRenderer.gameObject, UndoName);
            RendererSettingsUtil.CopyDrawSettings(renderer, cutRenderer);
            cutRenderer.sharedMaterials = entry.Submeshes.Select(i => materials[i]).ToArray();
            if (entry.Opaque != null)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                Undo.RecordObject(filter, UndoName);
                filter.sharedMesh = entry.Opaque;
            }
            Undo.RecordObject(renderer, UndoName);
            renderer.sharedMaterials = Enumerable.Range(0, materials.Length).Where(i => !entry.Submeshes.Contains(i)).Select(i => materials[i]).ToArray();
        }

        /// <summary>The scene's own mesh file for the split meshes of imported models, created on the first one.</summary>
        sealed class SplitLibrary
        {
            readonly Scene scene;
            readonly string folder;
            readonly string path;
            ModelLibrary asset;

            public SplitLibrary(Scene scene)
            {
                this.scene = scene;
                if (string.IsNullOrEmpty(scene.path)) return;
                folder = scene.path.Substring(0, scene.path.Length - ".unity".Length);
                path = folder + "/" + scene.name + LibrarySuffix;
                asset = AssetDatabase.LoadAssetAtPath<ModelLibrary>(path);
            }

            public bool CanStore => path != null;

            public void Add(Mesh mesh)
            {
                if (asset == null)
                {
                    if (!AssetDatabase.IsValidFolder(folder))
                        AssetDatabase.CreateFolder(folder.Substring(0, folder.LastIndexOf('/')), scene.name);
                    asset = ScriptableObject.CreateInstance<ModelLibrary>();
                    AssetDatabase.CreateAsset(asset, path);
                }
                AssetDatabase.AddObjectToAsset(mesh, asset);
                EditorUtility.SetDirty(asset);
            }

            // Removes the meshes that no renderer of the scene uses, such as those of a scene built again from its models.
            public void DropUnused()
            {
                if (asset == null) return;
                var used = new HashSet<Mesh>(scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshFilter>(true)).Select(f => f.sharedMesh));
                foreach (var mesh in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().Where(m => !used.Contains(m)).ToList())
                {
                    AssetDatabase.RemoveObjectFromAsset(mesh);
                    Object.DestroyImmediate(mesh, true);
                }
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
        }

        static Mesh ExtractSubmeshes(Mesh source, int[] submeshes, string name)
        {
            using var data = MeshReadback.Of(source);
            var indexLists = RemapIndices(data, submeshes, out var order);
            List<T> Pick<T>(IList<T> all) => order.Select(i => all[i]).ToList();

            var mesh = new Mesh { name = name, indexFormat = order.Length > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(Pick(data.Vertices()));
            if (data.Has(VertexAttribute.Normal)) mesh.SetNormals(Pick(data.Normals()));
            if (data.Has(VertexAttribute.Tangent)) mesh.SetTangents(Pick(data.Tangents()));
            if (data.Has(VertexAttribute.Color)) mesh.SetColors(Pick(data.Colors32()));
            for (var channel = 0; channel < UvChannels; channel++)
            {
                if (!data.Has(VertexAttribute.TexCoord0 + channel)) continue;
                var uvs = new List<Vector4>();
                data.GetUVs(channel, uvs);
                mesh.SetUVs(channel, Pick(uvs));
            }
            mesh.subMeshCount = submeshes.Length;
            for (var i = 0; i < submeshes.Length; i++)
                mesh.SetIndices(indexLists[i], source.GetTopology(submeshes[i]), i);
            mesh.RecalculateBounds();
            return mesh;
        }

        // New vertex numbers in first-use order. order[new] is the source vertex.
        static List<List<int>> RemapIndices(MeshReadback data, int[] submeshes, out int[] order)
        {
            var remap = new Dictionary<int, int>();
            var indexLists = new List<List<int>>();
            foreach (var s in submeshes)
            {
                var list = new List<int>();
                foreach (var i in data.Indices(s))
                {
                    if (!remap.TryGetValue(i, out var n)) remap[i] = n = remap.Count;
                    list.Add(n);
                }
                indexLists.Add(list);
            }
            order = new int[remap.Count];
            foreach (var (from, to) in remap) order[to] = from;
            return indexLists;
        }

        static void RemoveSubmeshes(Mesh mesh, int[] submeshes)
        {
            var keep = Enumerable.Range(0, mesh.subMeshCount).Where(s => !submeshes.Contains(s))
                .Select(s => (indices: mesh.GetIndices(s), topology: mesh.GetTopology(s))).ToList();
            mesh.subMeshCount = keep.Count;
            for (var i = 0; i < keep.Count; i++) mesh.SetIndices(keep[i].indices, keep[i].topology, i);
            mesh.RecalculateBounds();
        }
    }
}
