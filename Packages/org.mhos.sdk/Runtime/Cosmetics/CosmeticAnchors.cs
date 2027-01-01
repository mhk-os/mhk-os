using System.Collections.Generic;
using MHK.Modding;
using UnityEngine;

namespace MHK.Cosmetics
{
    /// <summary>
    /// Finds where hats and back items go on a driver by measuring its meshes in the pose it spawns in. Drivers without a
    /// readable skinned mesh are measured by their bounds.
    /// </summary>
    public sealed class CosmeticAnchors
    {
        /// <summary>
        /// A place on the driver, in the space of a bone so that it follows the animation. The width of the head or back is in
        /// metres.
        /// </summary>
        public readonly struct Anchor
        {
            public readonly Transform bone;
            public readonly Vector3 position;
            public readonly Quaternion rotation;
            public readonly float width;
            /// <summary>Length of one metre in bone space.</summary>
            public readonly float frameToBone;

            public Anchor(Transform bone, Vector3 position, Quaternion rotation, float width, float frameToBone)
            {
                this.bone = bone;
                this.position = position;
                this.rotation = rotation;
                this.width = width;
                this.frameToBone = frameToBone;
            }

            public bool IsSet => bone != null;
        }

        const float HeadBand = 0.25f, HeadShare = 0.5f, FootprintShare = 0.6f;
        const int FootprintCells = 16;
        const float TopPercentile = 0.95f, CapShare = 0.25f, CapEdge = 0.05f;
        const float NeckHeight = 0.68f, NeckBand = 0.06f;
        const float ColumnShare = 0.5f, BackPercentile = 0.1f, SlabDepthShare = 0.3f, MinBodyShare = 0.8f, MaxBodyShare = 1.3f;
        const int BackRows = 16, BackColumns = 12, SideColumns = 3;
        const float MaxBackAngle = 60f;
        /// <summary>Corner numbers must match <see cref="Core.BoundsUtil.Corner"/>.</summary>
        static readonly (int, int, int, int)[] BoxFaces =
        {
            (0, 2, 6, 4), (1, 3, 7, 5), (0, 1, 5, 4), (2, 3, 7, 6), (0, 1, 3, 2), (4, 5, 7, 6),
        };
        const float FallbackHeadWidth = 0.5f, FallbackBackWidth = 0.6f;
        const float MinScale = 1e-6f;

        public Anchor Head { get; }
        public Anchor Back { get; }

        readonly Transform frame, driver;
        readonly ClothObstacles.BackProfile backProfile;
        readonly Vector3 centre;
        ClothObstacles obstacles;

        CosmeticAnchors(Transform frame, Transform driver, Anchor head, Anchor back, ClothObstacles.BackProfile backProfile, Vector3 centre)
        {
            this.frame = frame;
            this.driver = driver;
            Head = head;
            Back = back;
            this.backProfile = backProfile;
            this.centre = centre;
        }

        /// <summary>What a cape on this driver stays out of. Measured on the first call.</summary>
        public ClothObstacles Obstacles => obstacles ??= ClothObstacles.Measure(frame, driver, backProfile, centre);

        public Transform Frame => frame;

        /// <summary>
        /// Z of the rearmost point of the driver's back between two heights, in kart space. Infinity if nothing was measured there.
        /// </summary>
        public float BackDepth(float bottom, float top)
        {
            var p = backProfile;
            if (!p.IsSet || top < p.bottom || bottom > p.top) return float.PositiveInfinity;
            var rows = p.Rows;
            var rowHeight = (p.top - p.bottom) / rows;
            var cellWidth = p.CellWidth;
            var deepest = float.PositiveInfinity;
            for (var r = 0; r < rows; r++)
            {
                var rowTop = p.top - rowHeight * r;
                if (rowTop - rowHeight > top || rowTop < bottom) continue;
                for (var c = 0; c < p.columns; c++)
                    if (Mathf.Abs(p.Left + (c + 0.5f) * cellWidth - p.centre) <= p.half) deepest = Mathf.Min(deepest, p.depths[r * p.columns + c]);
            }
            return deepest;
        }

        public Anchor Of(CosmeticSlot slot) => slot == CosmeticSlot.Hat ? Head : Back;

        /// <summary>
        /// Measures a spawned driver in the space of the kart, which is <paramref name="frame"/>. Null if the driver has nothing
        /// visible.
        /// </summary>
        public static CosmeticAnchors Measure(Transform frame, Transform driver)
        {
            if (frame == null || driver == null) return null;
            var points = new List<Vector3>();
            var bones = new List<Transform>();
            var triangles = new List<int>();
            CollectSkinned(frame, driver, points, bones, triangles);
            if (points.Count > 0) return FromSkin(frame, driver, points, bones, triangles);
            return TryRendererBounds(frame, driver, out var b) ? FromBounds(frame, driver, b) : null;
        }

        static void CollectSkinned(Transform frame, Transform driver, List<Vector3> points, List<Transform> bones, List<int> triangles)
        {
            var baked = new Mesh { name = "Cosmetic anchors" };
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            try
            {
                foreach (var skin in driver.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var mesh = skin.sharedMesh;
                    if (!skin.enabled || mesh == null || !mesh.isReadable) continue;
                    var skinBones = skin.bones;
                    var weights = mesh.boneWeights;
                    if (skinBones.Length == 0 || weights.Length != mesh.vertexCount) continue;
                    skin.BakeMesh(baked, true);
                    baked.GetVertices(vertices);
                    var toFrame = frame.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                    var remap = new int[vertices.Count];
                    for (var i = 0; i < vertices.Count; i++)
                    {
                        remap[i] = -1;
                        var index = i < weights.Length ? weights[i].boneIndex0 : -1;
                        var bone = index >= 0 && index < skinBones.Length ? skinBones[index] : null;
                        if (bone == null) continue;
                        remap[i] = points.Count;
                        points.Add(toFrame.MultiplyPoint3x4(vertices[i]));
                        bones.Add(bone);
                    }
                    for (var s = 0; s < mesh.subMeshCount; s++)
                    {
                        if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                        mesh.GetIndices(indices, s);
                        for (var t = 0; t + 2 < indices.Count; t += 3)
                        {
                            if (indices[t] >= remap.Length || indices[t + 1] >= remap.Length || indices[t + 2] >= remap.Length) continue;
                            int a = remap[indices[t]], b = remap[indices[t + 1]], c = remap[indices[t + 2]];
                            if (a < 0 || b < 0 || c < 0) continue;
                            triangles.Add(a);
                            triangles.Add(b);
                            triangles.Add(c);
                        }
                    }
                }
            }
            finally
            {
                if (Application.isPlaying) Object.Destroy(baked);
                else Object.DestroyImmediate(baked);
            }
        }

        static void CollectRigid(Transform frame, Transform driver, List<Vector3> corners)
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            foreach (var r in driver.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled || r.GetComponentInParent<CosmeticItem>() != null || !r.TryGetComponent(out MeshFilter filter)) continue;
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var toFrame = frame.worldToLocalMatrix * r.transform.localToWorldMatrix;
                if (!mesh.isReadable)
                {
                    AddBox(toFrame, mesh.bounds, corners);
                    continue;
                }
                mesh.GetVertices(vertices);
                for (var s = 0; s < mesh.subMeshCount; s++)
                {
                    if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                    mesh.GetIndices(indices, s);
                    foreach (var index in indices) corners.Add(toFrame.MultiplyPoint3x4(vertices[index]));
                }
            }
        }

        static void AddBox(Matrix4x4 toFrame, Bounds box, List<Vector3> corners)
        {
            var c = new Vector3[8];
            for (var k = 0; k < 8; k++) c[k] = toFrame.MultiplyPoint3x4(Core.BoundsUtil.Corner(box, k));
            foreach (var (a, b, d, e) in BoxFaces)
            {
                corners.Add(c[a]);
                corners.Add(c[b]);
                corners.Add(c[d]);
                corners.Add(c[a]);
                corners.Add(c[d]);
                corners.Add(c[e]);
            }
        }

        static CosmeticAnchors FromSkin(Transform frame, Transform driver, List<Vector3> points, List<Transform> bones, List<int> triangles)
        {
            float minY = float.MaxValue, maxY = float.MinValue;
            var sum = Vector3.zero;
            foreach (var p in points)
            {
                minY = Mathf.Min(minY, p.y);
                maxY = Mathf.Max(maxY, p.y);
                sum += p;
            }
            var height = maxY - minY;
            var head = HeadBone(driver, points, bones, maxY - HeadBand * height);
            MeasureHead(points, bones, head, out var top, out var headWidth);
            var neck = head != driver ? frame.InverseTransformPoint(head.position).y : minY + NeckHeight * height;
            var back = BackAnchor(frame, points, bones, Spine(driver, head), top.x, headWidth, neck, NeckBand * height);
            var profile = default(ClothObstacles.BackProfile);
            if (back.IsSet)
            {
                var neckDepth = frame.InverseTransformPoint(back.bone.TransformPoint(back.position)).z;
                var corners = new List<Vector3>(triangles.Count);
                foreach (var index in triangles) corners.Add(points[index]);
                CollectRigid(frame, driver, corners);
                profile = BackField(corners, top.x, 0.5f * back.width, minY, neck, neckDepth);
            }
            return new CosmeticAnchors(frame, driver, ToBone(frame, head, top, headWidth), back, profile, sum / points.Count);
        }

        /// <summary>
        /// Measures the back below the neck. Thin spikes such as antennas are ignored and big tails are limited, so the cape
        /// doesn't hover far behind the driver.
        /// </summary>
        static ClothObstacles.BackProfile BackField(List<Vector3> corners, float centre, float half, float bottom, float neck, float neckDepth)
        {
            if (neck <= bottom || half <= 0f) return default;
            const int columns = BackColumns + 2 * SideColumns;
            var cell = 2f * half / BackColumns;
            var side = SideColumns * cell;
            var rowHeight = (neck - bottom) / BackRows;
            var raster = new ClothObstacles.Raster(centre - half - side, 0f, cell, rowHeight, columns, BackRows);
            Vector3 Seen(Vector3 p) => new(p.x, neck - p.y, -p.z);
            for (var t = 0; t + 2 < corners.Count; t += 3)
                raster.Add(Seen(corners[t]), Seen(corners[t + 1]), Seen(corners[t + 2]));
            var behind = raster.values;
            var kept = new float[behind.Length];
            var slope = Mathf.Tan(MaxBackAngle * Mathf.Deg2Rad);
            var any = false;
            for (var r = 0; r < BackRows; r++)
            for (var c = 0; c < columns; c++)
            {
                var i = r * columns + c;
                var v = behind[i];
                if (c > 0 && c < columns - 1) v = Mathf.Min(v, Mathf.Max(behind[i - 1], behind[i + 1]));
                kept[i] = Mathf.Min(v, slope * (r + 1) * rowHeight - neckDepth);
                any |= !float.IsNegativeInfinity(kept[i]);
            }
            if (!any) return default;
            var depths = new float[kept.Length];
            for (var r = 0; r < BackRows; r++)
            for (var c = 0; c < columns; c++)
            {
                var nearest = float.NegativeInfinity;
                for (var d = 0; d <= SideColumns && float.IsNegativeInfinity(nearest); d++)
                {
                    var left = c - d >= 0 ? kept[r * columns + c - d] : float.NegativeInfinity;
                    var right = c + d < columns ? kept[r * columns + c + d] : float.NegativeInfinity;
                    nearest = float.IsNegativeInfinity(left) ? right : float.IsNegativeInfinity(right) ? left : Mathf.Min(left, right);
                }
                depths[r * columns + c] = float.IsNegativeInfinity(nearest) ? float.PositiveInfinity : -nearest;
            }
            return new ClothObstacles.BackProfile(neck, bottom, centre, half, side, columns, depths);
        }

        /// <summary>
        /// Finds the deepest bone that moves most of the top of the driver. It must also cover most of the area seen from above,
        /// or an eye or a pair of glasses could be picked.
        /// </summary>
        static Transform HeadBone(Transform driver, List<Vector3> points, List<Transform> bones, float bandBottom)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var p in points)
            {
                if (p.y < bandBottom) continue;
                minX = Mathf.Min(minX, p.x);
                maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z);
                maxZ = Mathf.Max(maxZ, p.z);
            }
            var cell = Mathf.Max(maxX - minX, maxZ - minZ, MinScale) / FootprintCells;
            var carried = new Dictionary<Transform, int>();
            var covered = new Dictionary<Transform, HashSet<int>>();
            var bandCells = new HashSet<int>();
            var band = 0;
            for (var i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (p.y < bandBottom) continue;
                band++;
                var index = Mathf.FloorToInt((p.x - minX) / cell) * (FootprintCells + 1) + Mathf.FloorToInt((p.z - minZ) / cell);
                bandCells.Add(index);
                for (var t = bones[i]; t != null && t != driver.parent; t = t.parent)
                {
                    carried[t] = carried.TryGetValue(t, out var n) ? n + 1 : 1;
                    if (!covered.TryGetValue(t, out var cells)) covered[t] = cells = new HashSet<int>();
                    cells.Add(index);
                }
            }
            Transform best = driver;
            var bestDepth = -1;
            foreach (var (bone, count) in carried)
            {
                if (count < band * HeadShare || covered[bone].Count < bandCells.Count * FootprintShare) continue;
                var depth = Depth(bone, driver);
                if (depth <= bestDepth) continue;
                best = bone;
                bestDepth = depth;
            }
            return best;
        }

        static int Depth(Transform t, Transform root)
        {
            var depth = 0;
            for (; t != null && t != root; t = t.parent) depth++;
            return depth;
        }

        static void MeasureHead(List<Vector3> points, List<Transform> bones, Transform head, out Vector3 top, out float width)
        {
            var heights = new List<float>();
            for (var i = 0; i < points.Count; i++)
                if (bones[i].IsChildOf(head)) heights.Add(points[i].y);
            heights.Sort();
            var bottom = heights[0];
            var crown = heights[(int)(TopPercentile * (heights.Count - 1))];
            var capBottom = crown - CapShare * (crown - bottom);
            var middle = (crown + bottom) * 0.5f;
            var capX = new List<float>();
            var capZ = new List<float>();
            float left = float.MaxValue, right = float.MinValue;
            for (var i = 0; i < points.Count; i++)
            {
                if (!bones[i].IsChildOf(head)) continue;
                var p = points[i];
                if (p.y >= capBottom)
                {
                    capX.Add(p.x);
                    capZ.Add(p.z);
                }
                if (p.y < middle) continue;
                left = Mathf.Min(left, p.x);
                right = Mathf.Max(right, p.x);
            }
            top = new Vector3(MidExtent(capX), crown, MidExtent(capZ));
            width = right - left;
        }

        static float MidExtent(List<float> values)
        {
            values.Sort();
            var last = values.Count - 1;
            return 0.5f * (values[(int)(CapEdge * last)] + values[(int)((1f - CapEdge) * last)]);
        }

        static HashSet<Transform> Spine(Transform driver, Transform head)
        {
            var spine = new HashSet<Transform>();
            for (var t = head; t != null && t != driver.parent; t = t.parent) spine.Add(t);
            return spine;
        }

        static Anchor BackAnchor(Transform frame, List<Vector3> points, List<Transform> bones, HashSet<Transform> spine, float centre,
            float headWidth, float neck, float band)
        {
            var half = ColumnShare * headWidth;
            bool InBand(int i, bool strict) => Mathf.Abs(points[i].y - neck) <= band && (!strict || spine.Contains(bones[i]));
            var spineOnly = false;
            for (var i = 0; i < points.Count && !spineOnly; i++) spineOnly = InBand(i, true) && Mathf.Abs(points[i].x - centre) <= half;
            var depths = new List<float>();
            for (var i = 0; i < points.Count; i++)
                if (InBand(i, spineOnly) && Mathf.Abs(points[i].x - centre) <= half) depths.Add(points[i].z);
            if (depths.Count == 0) return default;
            depths.Sort();
            var back = depths[(int)(BackPercentile * (depths.Count - 1))];
            var slabFront = back + SlabDepthShare * headWidth;
            float left = float.MaxValue, right = float.MinValue;
            var carriers = new Dictionary<Transform, int>();
            for (var i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (!InBand(i, spineOnly) || p.z < back || p.z > slabFront) continue;
                left = Mathf.Min(left, p.x);
                right = Mathf.Max(right, p.x);
                if (Mathf.Abs(p.x - centre) <= half) carriers[bones[i]] = carriers.TryGetValue(bones[i], out var n) ? n + 1 : 1;
            }
            Transform carrier = null;
            var most = 0;
            foreach (var (bone, count) in carriers)
            {
                if (count <= most) continue;
                carrier = bone;
                most = count;
            }
            var width = Mathf.Clamp(right - left, MinBodyShare * headWidth, MaxBodyShare * headWidth);
            return ToBone(frame, carrier, new Vector3(centre, neck, back), width);
        }

        static bool TryRendererBounds(Transform frame, Transform driver, out Bounds bounds)
        {
            bounds = default;
            var found = false;
            foreach (var r in driver.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is not (MeshRenderer or SkinnedMeshRenderer)) continue;
                var world = r.bounds;
                for (var c = 0; c < 8; c++)
                {
                    var p = frame.InverseTransformPoint(Core.BoundsUtil.Corner(world, c));
                    if (found) bounds.Encapsulate(p);
                    else bounds = new Bounds(p, Vector3.zero);
                    found = true;
                }
            }
            return found;
        }

        static CosmeticAnchors FromBounds(Transform frame, Transform driver, Bounds b)
        {
            var neck = b.min.y + NeckHeight * b.size.y;
            var half = 0.5f * FallbackBackWidth * b.size.x;
            var head = ToBone(frame, driver, new Vector3(b.center.x, b.max.y, b.center.z), FallbackHeadWidth * b.size.x);
            var back = ToBone(frame, driver, new Vector3(b.center.x, neck, b.min.z), 2f * half);
            var profile = new ClothObstacles.BackProfile(neck, b.min.y, b.center.x, half, 2f * half * SideColumns / BackColumns, 1, new[] { b.min.z });
            return new CosmeticAnchors(frame, driver, head, back, profile, b.center);
        }

        static Anchor ToBone(Transform frame, Transform bone, Vector3 framePoint, float width)
        {
            if (bone == null) return default;
            var frameToBone = MeanScale(frame) / Mathf.Max(MinScale, MeanScale(bone));
            return new Anchor(bone, bone.InverseTransformPoint(frame.TransformPoint(framePoint)), Quaternion.Inverse(bone.rotation) * frame.rotation,
                Mathf.Max(0f, width), frameToBone);
        }

        static float MeanScale(Transform t)
        {
            var s = t.lossyScale;
            return (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f;
        }
    }
}
