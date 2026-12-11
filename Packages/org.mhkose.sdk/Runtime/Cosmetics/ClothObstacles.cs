using System.Collections.Generic;
using UnityEngine;

namespace MHK.Cosmetics
{
    /// <summary>
    /// What a cape (<see cref="CosmeticCloth"/>) stays out of, in the space of the kart's frame. The driver's back is a
    /// field of depths seen from behind, in rows below the neck and columns across the back, each the rearmost surface
    /// of the driver there (<see cref="CosmeticAnchors"/> measures it). The kart is a height field that holds the
    /// highest surface of its meshes in each cell of a grid, so a cape lies on the engine and over the backrest. A mesh
    /// that is not readable counts as the top of its bounds, except the hull the driver sits in, whose top would cover
    /// the seat. Nothing goes below the lowest point of the kart and the driver, the wheels on the road, so a long cape
    /// on a driver without a kart does not sink into the road. Measured once in the pose of the spawn, for the first
    /// cape a driver wears (<see cref="CosmeticAnchors.Obstacles"/>).
    /// </summary>
    public sealed class ClothObstacles
    {
        /// <summary>
        /// The driver's back as depths seen from behind, in cells of equal rows from the neck (top) down to the bottom
        /// and equal columns across the back, which reach <see cref="side"/> further to each side (frame space).
        /// </summary>
        internal readonly struct BackProfile
        {
            public readonly float top, bottom, centre, half, side;
            public readonly int columns;
            /// <summary>Depth (z) per cell, row by row from the top, each row from the left. Positive infinity where nothing holds the cloth.</summary>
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
        /// The highest value (z) of triangles over the cells of a grid in their x and y, which the kart's height field and
        /// the driver's back are measured with. A triangle raises the cells whose centres it covers to its value there,
        /// and its corners raise their own cells, so small and upright triangles count too. Negative infinity where no
        /// triangle reaches.
        /// </summary>
        internal sealed class Raster
        {
            // Slack of the inside test, so a cell centre on an edge shared by two triangles counts for both.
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

            /// <summary>Index of the cell holding (x, y), or -1 outside the grid.</summary>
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

        // Cells of the height field along the kart's longest side.
        const int Cells = 32;
        // Distance (m in the frame) the cloth keeps from the kart and the road, and from the back. The back keeps more,
        // since the cloth's triangles span its particles and would cut into a round back between them.
        const float Gap = 0.015f, BackGap = 0.035f;
        const float MinCell = 1e-3f;

        /// <summary>The kart's frame (+y up, +z forward) the obstacles are measured in.</summary>
        public Transform Frame { get; }

        readonly BackProfile back;
        // The kart's heights over x (columns) and z (rows), null without a kart, and the lowest point of kart and driver.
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
        /// Moves <paramref name="point"/> (frame space) behind the driver's back, the cell of the back's field it is in. True
        /// when the point moved. <paramref name="toMeasured"/> takes the bone the cape hangs from back to its pose when the
        /// back was measured. The back follows that bone at the neck and the kart at its bottom, in between in shares, as
        /// a body sitting in its seat leans and nods from the hips (and a robot's head turns on its body).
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

        // CollideBack for a point in the pose the back was measured in.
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

        /// <summary>Moves <paramref name="point"/> (frame space) up onto the kart or the road. True when they hold it up.</summary>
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
        /// Measures the kart's renderers below <paramref name="frame"/> but outside <paramref name="driver"/> and its
        /// cosmetics. <paramref name="driverCentre"/> (frame space) finds the hull the driver sits in. The road is the
        /// lowest of the kart's bounds and the back's bottom, the driver's lowest point.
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
            // The raster's plane is x and z, its value the height.
            for (var t = 0; t + 2 < corners.Count; t += 3)
                kart.Add(new Vector3(corners[t].x, corners[t].z, corners[t].y), new Vector3(corners[t + 1].x, corners[t + 1].z, corners[t + 1].y),
                    new Vector3(corners[t + 2].x, corners[t + 2].z, corners[t + 2].y));
            return new ClothObstacles(frame, back, kart, ground);
        }

        // Frame-space corners of the kart's triangles, three per triangle. Returns the lowest height (frame y) of the
        // renderers' bounds, positive infinity without renderers.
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

        // The mesh of r with readable vertices, baked into baked for a skinned one (as CosmeticAnchors bakes them).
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

        // The top of the bounds (frame space) as two triangles, left out when they hold the driver's middle.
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
