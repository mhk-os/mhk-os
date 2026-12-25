using System.Collections.Generic;
using UnityEngine;

namespace MHK.Cosmetics
{
    /// <summary>
    /// Keeps a cape out of the driver's back, the kart and the road. The shapes are measured once, in the pose the driver
    /// spawns in.
    /// </summary>
    public sealed class ClothObstacles
    {
        /// <summary>
        /// A grid of depths of the driver's back seen from behind, in kart space. It reaches <see cref="side"/> past the back on
        /// both sides.
        /// </summary>
        internal readonly struct BackProfile
        {
            public readonly float top, bottom, centre, half, side;
            public readonly int columns;
            /// <summary>Z of the back per cell, row by row from the top left. Positive infinity where there is nothing.</summary>
            public readonly float[] depths;

            public BackProfile(float top, float bottom, float centre, float half, float side, int columns, float[] depths)
            {
                this.top = top;
                this.bottom = bottom;
                this.centre = centre;
                this.half = half;
                this.side = side;
                this.columns = columns;
                this.depths = depths;
            }

            public bool IsSet => columns > 0 && depths is { Length: > 0 } && depths.Length % columns == 0 && top > bottom && half > 0f;
            public int Rows => depths.Length / columns;
            public float Left => centre - half - side;
            public float CellWidth => 2f * (half + side) / columns;
        }

        /// <summary>
        /// A grid over X and Y that keeps the highest Z of the triangles added to it. Cells without a triangle are negative
        /// infinity.
        /// </summary>
        internal sealed class Raster
        {
            const float EdgeSlack = 1e-4f;
            const float MinArea = 1e-8f;

            public readonly float originX, originY, cellX, cellY;
            public readonly int columns, rows;
            public readonly float[] values;

            public Raster(float originX, float originY, float cellX, float cellY, int columns, int rows)
            {
                this.originX = originX;
                this.originY = originY;
                this.cellX = cellX;
                this.cellY = cellY;
                this.columns = columns;
                this.rows = rows;
                values = new float[columns * rows];
                for (var i = 0; i < values.Length; i++) values[i] = float.NegativeInfinity;
            }

            /// <summary>Index of the cell at a point, or -1 outside the grid.</summary>
            public int Cell(float x, float y)
            {
                var cx = Mathf.FloorToInt((x - originX) / cellX);
                var cy = Mathf.FloorToInt((y - originY) / cellY);
                return cx < 0 || cy < 0 || cx >= columns || cy >= rows ? -1 : cy * columns + cx;
            }

            public void Add(Vector3 a, Vector3 b, Vector3 c)
            {
                Raise(a);
                Raise(b);
                Raise(c);
                var area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                if (Mathf.Abs(area) < MinArea) return;
                var x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - originX) / cellX));
                var x1 = Mathf.Min(columns - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - originX) / cellX));
                var y0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - originY) / cellY));
                var y1 = Mathf.Min(rows - 1, Mathf.FloorToInt((Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - originY) / cellY));
                for (var y = y0; y <= y1; y++)
                for (var x = x0; x <= x1; x++)
                {
                    var px = originX + (x + 0.5f) * cellX;
                    var py = originY + (y + 0.5f) * cellY;
                    var wb = ((px - a.x) * (c.y - a.y) - (c.x - a.x) * (py - a.y)) / area;
                    var wc = ((b.x - a.x) * (py - a.y) - (px - a.x) * (b.y - a.y)) / area;
                    var wa = 1f - wb - wc;
                    if (wa < -EdgeSlack || wb < -EdgeSlack || wc < -EdgeSlack) continue;
                    var i = y * columns + x;
                    values[i] = Mathf.Max(values[i], wa * a.z + wb * b.z + wc * c.z);
                }
            }

            void Raise(Vector3 p)
            {
                var i = Cell(p.x, p.y);
                if (i >= 0) values[i] = Mathf.Max(values[i], p.z);
            }
        }

        const int Cells = 32;
        const float Gap = 0.015f, BackGap = 0.035f;
        const float MinCell = 1e-3f;

        /// <summary>The kart. All points are in its space.</summary>
        public Transform Frame { get; }

        readonly BackProfile back;
        readonly Raster kart;
        readonly float ground;

        ClothObstacles(Transform frame, BackProfile back, Raster kart, float ground)
        {
            Frame = frame;
            this.back = back;
            this.kart = kart;
            this.ground = ground;
        }

        /// <summary>
        /// Moves a point out of the driver's back and returns true if it had to. <paramref name="toMeasured"/> undoes the movement
        /// of the cape's bone since the back was measured. The back follows that bone at the neck and less further down.
        /// </summary>
        public bool CollideBack(ref Vector3 point, Matrix4x4 toMeasured)
        {
            if (!back.IsSet) return false;
            var follow = Mathf.Clamp01((point.y - back.bottom) / (back.top - back.bottom));
            var onBack = Vector3.LerpUnclamped(point, toMeasured.MultiplyPoint3x4(point), follow);
            var before = onBack;
            if (!CollideBack(ref onBack)) return false;
            point += onBack - before;
            return true;
        }

        bool CollideBack(ref Vector3 point)
        {
            if (!back.IsSet || point.y > back.top || point.y < back.bottom) return false;
            var column = Mathf.FloorToInt((point.x - back.Left) / back.CellWidth);
            if (column < 0 || column >= back.columns) return false;
            var rows = back.Rows;
            var row = Mathf.Min(rows - 1, (int)((back.top - point.y) / (back.top - back.bottom) * rows));
            var limit = back.depths[row * back.columns + column] - BackGap;
            if (point.z <= limit) return false;
            point.z = limit;
            return true;
        }

        /// <summary>Lifts a point onto the kart or the road and returns true if it had to.</summary>
        public bool CollideKart(ref Vector3 point)
        {
            var surface = ground;
            var cell = kart?.Cell(point.x, point.z) ?? -1;
            if (cell >= 0) surface = Mathf.Max(surface, kart.values[cell]);
            var floor = surface + Gap;
            if (point.y >= floor) return false;
            point.y = floor;
            return true;
        }

        /// <summary>
        /// Measures the kart below <paramref name="frame"/>, leaving out the driver and its cosmetics. The road is taken to be at
        /// the lowest point of the kart and driver.
        /// </summary>
        internal static ClothObstacles Measure(Transform frame, Transform driver, BackProfile back, Vector3 driverCentre)
        {
            var corners = new List<Vector3>();
            var lowest = CollectKart(frame, driver, driverCentre, corners);
            if (back.IsSet) lowest = Mathf.Min(lowest, back.bottom);
            var ground = float.IsPositiveInfinity(lowest) ? float.NegativeInfinity : lowest;
            if (corners.Count == 0) return new ClothObstacles(frame, back, null, ground);
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var p in corners)
            {
                minX = Mathf.Min(minX, p.x);
                maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z);
                maxZ = Mathf.Max(maxZ, p.z);
            }
            var cell = Mathf.Max(MinCell, Mathf.Max(maxX - minX, maxZ - minZ) / Cells);
            var columns = Mathf.FloorToInt((maxX - minX) / cell) + 1;
            var rows = Mathf.FloorToInt((maxZ - minZ) / cell) + 1;
            var kart = new Raster(minX, minZ, cell, cell, columns, rows);
            for (var t = 0; t + 2 < corners.Count; t += 3)
                kart.Add(new Vector3(corners[t].x, corners[t].z, corners[t].y), new Vector3(corners[t + 1].x, corners[t + 1].z, corners[t + 1].y),
                    new Vector3(corners[t + 2].x, corners[t + 2].z, corners[t + 2].y));
            return new ClothObstacles(frame, back, kart, ground);
        }

        static float CollectKart(Transform frame, Transform driver, Vector3 driverCentre, List<Vector3> corners)
        {
            var baked = new Mesh { name = "Cloth obstacles" };
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            var lowest = float.PositiveInfinity;
            try
            {
                foreach (var r in frame.GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled || r is not (MeshRenderer or SkinnedMeshRenderer)) continue;
                    if (r.transform.IsChildOf(driver) || r.GetComponentInParent<CosmeticItem>() != null) continue;
                    var box = FrameBounds(frame, r.bounds);
                    lowest = Mathf.Min(lowest, box.min.y);
                    var mesh = ReadableMesh(r, baked);
                    if (mesh == null)
                    {
                        AddTop(box, driverCentre, corners);
                        continue;
                    }
                    var toFrame = frame.worldToLocalMatrix * r.transform.localToWorldMatrix;
                    mesh.GetVertices(vertices);
                    for (var s = 0; s < mesh.subMeshCount; s++)
                    {
                        if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                        mesh.GetIndices(indices, s);
                        foreach (var index in indices) corners.Add(toFrame.MultiplyPoint3x4(vertices[index]));
                    }
                }
            }
            finally
            {
                if (Application.isPlaying) Object.Destroy(baked);
                else Object.DestroyImmediate(baked);
            }
            return lowest;
        }

        static Mesh ReadableMesh(Renderer r, Mesh baked)
        {
            if (r is SkinnedMeshRenderer skin)
            {
                if (skin.sharedMesh == null || !skin.sharedMesh.isReadable) return null;
                skin.BakeMesh(baked, true);
                return baked;
            }
            var mesh = r.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            return mesh != null && mesh.isReadable ? mesh : null;
        }

        static Bounds FrameBounds(Transform frame, Bounds world)
        {
            var box = new Bounds(frame.InverseTransformPoint(Core.BoundsUtil.Corner(world, 0)), Vector3.zero);
            for (var k = 1; k < 8; k++) box.Encapsulate(frame.InverseTransformPoint(Core.BoundsUtil.Corner(world, k)));
            return box;
        }

        /// <summary>
        /// Stands in for a mesh that can't be read. Skips the one the driver sits in, because its top would cover the seat.
        /// </summary>
        static void AddTop(Bounds box, Vector3 driverCentre, List<Vector3> corners)
        {
            if (box.Contains(driverCentre)) return;
            var y = box.max.y;
            Vector3 a = new(box.min.x, y, box.min.z), b = new(box.max.x, y, box.min.z), c = new(box.max.x, y, box.max.z), d = new(box.min.x, y, box.max.z);
            corners.Add(a);
            corners.Add(b);
            corners.Add(c);
            corners.Add(a);
            corners.Add(c);
            corners.Add(d);
        }
    }
}
