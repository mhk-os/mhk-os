using MHK.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MHK.Cosmetics
{
    /// <summary>
    /// A cape that moves with the wind and the kart. Add it to the prefab of a Cosmetic for the back. The top edge is fixed
    /// along the X axis of this object, and the mesh is created for you.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("MHK/Karts and Cosmetics/Cosmetic Cloth")]
    public sealed class CosmeticCloth : MonoBehaviour
    {
        [SerializeField, Tooltip("Width of the top edge in metres.")]
        float topWidth = 0.3f;
        [SerializeField, Tooltip("Width of the bottom edge in metres.")]
        float bottomWidth = 0.46f;
        [SerializeField, Tooltip("Length of the cape in metres.")]
        float length = 0.8f;
        [SerializeField, Range(0f, 80f), Tooltip("Angle of the cape at rest, in degrees. 0 hangs straight down, higher values stand out to the back.")]
        float restAngle = 30f;
        [SerializeField, Tooltip("How far the sides curve forward around the shoulders, in metres.")]
        float wrap = 0.06f;
        [SerializeField, Range(0f, 1f), Tooltip("How strongly the cape is pulled back to its rest shape. 0 is completely limp.")]
        float shapeStiffness = 0.0015f;
        [SerializeField, Range(0f, 180f), Tooltip("Angle of the cape when it first appears, in degrees. It falls into place from there.")]
        float dropAngle = 120f;
        [SerializeField, Tooltip("How quickly the cape calms down, per second.")]
        float drag = 1.8f;
        [SerializeField, Tooltip("How quickly the wind carries the cape along, per second.")]
        float wind = 4.5f;
        [SerializeField, Tooltip("Strongest wind the cape can feel, in m/s.")]
        float maxWind = 30f;
        [SerializeField, Tooltip("Wind in m/s that blows the cape back even when the kart stands still.")]
        float breeze = 0.7f;
        [SerializeField, Range(0f, 1f), Tooltip("How strongly the cape swings when the kart speeds up, brakes or turns. 0 turns it off.")]
        float inertia = 0.6f;
        [SerializeField, Tooltip("How strongly the cape flutters in the wind. 0 turns it off.")]
        float flutter = 1.1f;
        [SerializeField, Tooltip("How far the cape may swing forward past its rest shape, in metres. Only used when it isn't worn " +
                                 "by a driver.")]
        float slack = 0.03f;

        static readonly (int columns, int rows, int passes, float rate)[] Details = { (5, 9, 3, 45f), (6, 13, 4, 60f), (8, 16, 5, 60f) };
        const int MaxStepsPerFrame = 4;
        const float TeleportDistance = 4f;
        /// <summary>Both flutter rates must fit a whole number of times into the period, or the cape jumps when it repeats.</summary>
        const float FlutterHz = 2.3f, FlutterRowHz = 1.7f, FlutterDoublingWind = 9f, FlutterLag = 12f, FlutterPeriod = 10f;
        const float Damping = 0.995f;
        const float MinLength = 1e-5f;
        const float Friction = 0.8f;
        const float MotionSmoothing = 0.12f;
        const float MaxSwing = 25f;
        const float MaxStepTravel = 0.25f;

        int columns, rows, passes;
        float stepTime, accumulated;
        Vector3[] positions, previous, rest;
        Vector3[] squareShift;
        int[] constraintA, constraintB;
        float[] constraintLength;
        int structural;
        Vector3[] vertices, normals;
        Mesh mesh;
        MeshRenderer meshRenderer;
        ClothObstacles obstacles;
        Matrix4x4 lastAnchor, measuredAnchor, lastFrame;
        Vector3 frameVelocity, frameAcceleration, frameTurn;
        float flutterTime;
        bool simulating, started, hasMeasuredAnchor;

        int Count => columns * rows;

        /// <summary>
        /// What the cape stays out of. Set it while the driver is still in the pose the obstacles were measured in.
        /// </summary>
        public ClothObstacles Obstacles
        {
            get => obstacles;
            set
            {
                obstacles = value;
                hasMeasuredAnchor = value != null && value.Frame != null;
                if (hasMeasuredAnchor) measuredAnchor = value.Frame.worldToLocalMatrix * transform.localToWorldMatrix;
                simulating = false;
            }
        }

        /// <summary>
        /// Builds the mesh in its rest shape, with the detail of the current graphics settings. Only editor previews need to call
        /// it, since Awake does it too.
        /// </summary>
        public void Build()
        {
            var detail = Details[Mathf.Clamp((int)GraphicsQuality.Cloth, 0, Details.Length - 1)];
            columns = detail.columns;
            rows = detail.rows;
            passes = detail.passes;
            stepTime = 1f / detail.rate;
            BuildRest();
            BuildConstraints();
            BuildMesh();
            simulating = false;
        }

        void Awake()
        {
            meshRenderer = GetComponent<MeshRenderer>();
            Build();
        }

        void OnDestroy()
        {
            if (mesh == null) return;
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }

        void BuildRest()
        {
            rest = new Vector3[Count];
            for (var k = 0; k < Count; k++) rest[k] = Shape(k, restAngle);
            positions = new Vector3[Count];
            previous = new Vector3[Count];
            squareShift = new Vector3[Count];
        }

        Vector3 Shape(int k, float tilt)
        {
            var along = k / columns / (rows - 1f);
            var across = k % columns / (columns - 1f) * 2f - 1f;
            var width = Mathf.Lerp(topWidth, bottomWidth, along);
            var down = along * length;
            var curve = wrap * across * across * (1f - 0.5f * along);
            var angle = tilt * Mathf.Deg2Rad;
            return new Vector3(across * 0.5f * width, -down * Mathf.Cos(angle), curve - down * Mathf.Sin(angle));
        }

        void BuildConstraints()
        {
            var a = new System.Collections.Generic.List<int>();
            var b = new System.Collections.Generic.List<int>();
            void Add(int i0, int j0, int i1, int j1)
            {
                if (i1 < 0 || i1 >= columns || j1 >= rows) return;
                a.Add(j0 * columns + i0);
                b.Add(j1 * columns + i1);
            }
            for (var j = 0; j < rows; j++)
            for (var i = 0; i < columns; i++)
            {
                Add(i, j, i + 1, j);
                Add(i, j, i, j + 1);
            }
            structural = a.Count;
            for (var j = 0; j < rows; j++)
            for (var i = 0; i < columns; i++)
            {
                Add(i, j, i + 1, j + 1);
                Add(i, j, i - 1, j + 1);
                Add(i, j, i, j + 2);
                Add(i, j, i + 2, j);
            }
            constraintA = a.ToArray();
            constraintB = b.ToArray();
            constraintLength = new float[constraintA.Length];
            for (var c = 0; c < constraintA.Length; c++) constraintLength[c] = Vector3.Distance(rest[constraintA[c]], rest[constraintB[c]]);
        }

        void BuildMesh()
        {
            var n = Count;
            vertices = new Vector3[2 * n];
            normals = new Vector3[2 * n];
            var uv = new Vector2[2 * n];
            for (var j = 0; j < rows; j++)
            for (var i = 0; i < columns; i++)
            {
                var k = j * columns + i;
                uv[k] = uv[n + k] = new Vector2(i / (columns - 1f), 1f - j / (rows - 1f));
                vertices[k] = vertices[n + k] = rest[k];
            }
            var triangles = new int[(columns - 1) * (rows - 1) * 12];
            var t = 0;
            for (var j = 0; j < rows - 1; j++)
            for (var i = 0; i < columns - 1; i++)
            {
                int tl = j * columns + i, tr = tl + 1, bl = tl + columns, br = bl + 1;
                triangles[t++] = tl; triangles[t++] = tr; triangles[t++] = br;
                triangles[t++] = tl; triangles[t++] = br; triangles[t++] = bl;
                triangles[t++] = n + tl; triangles[t++] = n + br; triangles[t++] = n + tr;
                triangles[t++] = n + tl; triangles[t++] = n + bl; triangles[t++] = n + br;
            }
            if (mesh == null)
            {
                mesh = new Mesh { name = "Cape" };
                mesh.MarkDynamic();
            }
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            UpdateNormals();
            mesh.normals = normals;
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        Transform Frame => obstacles != null && obstacles.Frame != null ? obstacles.Frame : transform.parent != null ? transform.parent : transform;

        void LateUpdate()
        {
            if (!meshRenderer.isVisible)
            {
                simulating = false;
                return;
            }
            var dt = Time.deltaTime;
            if (dt <= 0f) return;
            var frame = Frame;
            var frameNow = frame.localToWorldMatrix;
            var anchorNow = frame.worldToLocalMatrix * transform.localToWorldMatrix;
            if (!simulating || (frameNow.GetColumn(3) - lastFrame.GetColumn(3)).sqrMagnitude > TeleportDistance * TeleportDistance)
                Restart(frameNow, anchorNow);
            FollowFrame(frameNow, dt);
            FollowAnchor(anchorNow);
            accumulated = Mathf.Min(accumulated + dt, MaxStepsPerFrame * stepTime);
            var toFrame = frameNow.inverse;
            var gravity = toFrame.MultiplyVector(Physics.gravity);
            var swing = -toFrame.MultiplyVector(Vector3.ClampMagnitude(frameAcceleration, MaxSwing)) * inertia;
            var turn = Quaternion.Inverse(frameNow.rotation) * frameTurn;
            var air = toFrame.MultiplyVector(Vector3.ClampMagnitude(-frameVelocity - (Vector3)frameNow.GetColumn(2).normalized * breeze, maxWind));
            while (accumulated >= stepTime)
            {
                accumulated -= stepTime;
                Step(gravity + swing, turn, air, stepTime);
            }
            WriteMesh();
        }

        /// <summary>The mesh bounds are set once here with room for the cape in any position. They are never recalculated.</summary>
        void Restart(Matrix4x4 frameNow, Matrix4x4 anchorNow)
        {
            for (var k = 0; k < Count; k++) positions[k] = previous[k] = anchorNow.MultiplyPoint3x4(started ? rest[k] : Shape(k, dropAngle));
            started = true;
            lastFrame = frameNow;
            lastAnchor = anchorNow;
            frameVelocity = frameAcceleration = frameTurn = Vector3.zero;
            accumulated = 0f;
            simulating = true;
            var reach = Mathf.Max(topWidth, bottomWidth) + length;
            mesh.bounds = new Bounds(new Vector3(0f, 0f, -length * 0.5f), new Vector3(2f * reach, 2f * reach, 2f * reach));
        }

        void FollowFrame(Matrix4x4 frameNow, float dt)
        {
            var k = 1f - Mathf.Exp(-dt / MotionSmoothing);
            var velocity = (Vector3)(frameNow.GetColumn(3) - lastFrame.GetColumn(3)) / dt;
            var smoothed = Vector3.Lerp(frameVelocity, velocity, k);
            frameAcceleration = Vector3.Lerp(frameAcceleration, (smoothed - frameVelocity) / dt, k);
            frameVelocity = smoothed;
            var turned = frameNow.rotation * Quaternion.Inverse(lastFrame.rotation);
            turned.ToAngleAxis(out var degrees, out var axis);
            if (degrees > 180f) degrees -= 360f;
            var rate = float.IsFinite(axis.x) ? axis * (degrees * Mathf.Deg2Rad / dt) : Vector3.zero;
            frameTurn = Vector3.Lerp(frameTurn, rate, k);
            lastFrame = frameNow;
        }

        void FollowAnchor(Matrix4x4 anchorNow)
        {
            var moved = anchorNow * lastAnchor.inverse;
            for (var k = 0; k < Count; k++)
            {
                positions[k] = moved.MultiplyPoint3x4(positions[k]);
                previous[k] = moved.MultiplyPoint3x4(previous[k]);
            }
            lastAnchor = anchorNow;
        }

        void Step(Vector3 accel, Vector3 turn, Vector3 air, float h)
        {
            var calm = 1f - Mathf.Exp(-drag * h);
            var catchUp = 1f - Mathf.Exp(-wind * h);
            var right = (Vector3)lastAnchor.GetColumn(0).normalized;
            var up = (Vector3)lastAnchor.GetColumn(1).normalized;
            var strength = air.magnitude;
            var gust = strength * flutter;
            flutterTime = Mathf.Repeat(flutterTime + h * (1f + strength / FlutterDoublingWind), FlutterPeriod);
            var time = flutterTime;
            for (var k = columns; k < Count; k++)
            {
                var row = k / columns;
                var along = row / (rows - 1f);
                var shake = right * Mathf.Sin(time * FlutterHz * Mathf.PI * 2f + k * 0.9f) +
                            up * Mathf.Sin(time * FlutterRowHz * Mathf.PI * 2f - along * FlutterLag);
                var p = positions[k];
                var flung = -Vector3.Cross(turn, Vector3.Cross(turn, p)) * inertia;
                var v = (p - previous[k]) * Damping;
                v += (air * h - v) * catchUp - v * calm;
                v = Vector3.ClampMagnitude(v + (accel + flung + shake * (gust * along)) * (h * h), MaxStepTravel);
                previous[k] = p;
                positions[k] = Vector3.LerpUnclamped(p + v, lastAnchor.MultiplyPoint3x4(rest[k]), shapeStiffness);
            }
            for (var k = 0; k < columns; k++) positions[k] = previous[k] = lastAnchor.MultiplyPoint3x4(rest[k]);
            var scale = ((Vector3)lastAnchor.GetColumn(0)).magnitude;
            for (var p = 0; p < passes; p++)
            {
                Solve(scale);
                if (obstacles != null) Collide();
                else KeepOffBody();
            }
        }

        void Solve(float scale)
        {
            for (var c = 0; c < constraintA.Length; c++)
            {
                int a = constraintA[c], b = constraintB[c];
                var delta = positions[b] - positions[a];
                var distance = delta.magnitude;
                if (distance < MinLength) continue;
                var pinnedA = a < columns;
                var pinnedB = b < columns;
                if (pinnedA && pinnedB) continue;
                var correction = delta * ((distance - constraintLength[c] * scale) / distance);
                if (pinnedA) positions[b] -= correction;
                else if (pinnedB) positions[a] += correction;
                else
                {
                    positions[a] += correction * 0.5f;
                    positions[b] -= correction * 0.5f;
                }
            }
        }

        void Collide()
        {
            var toMeasured = hasMeasuredAnchor ? measuredAnchor * lastAnchor.inverse : Matrix4x4.identity;
            for (var k = columns; k < Count; k++)
            {
                var p = positions[k];
                var start = previous[k];
                if (Push(ref p, toMeasured))
                {
                    p.x = Mathf.Lerp(p.x, start.x, Friction);
                    p.z = Mathf.Lerp(p.z, start.z, Friction);
                }
                positions[k] = p;
            }
            for (var c = 0; c < structural; c++)
            {
                int a = constraintA[c], b = constraintB[c];
                var middle = (positions[a] + positions[b]) * 0.5f;
                var pushed = middle;
                Push(ref pushed, toMeasured);
                var shift = pushed - middle;
                if (shift == Vector3.zero) continue;
                if (a >= columns) positions[a] += shift;
                if (b >= columns) positions[b] += shift;
            }
            System.Array.Clear(squareShift, 0, Count);
            for (var j = 0; j < rows - 1; j++)
            for (var i = 0; i < columns - 1; i++)
            {
                int tl = j * columns + i, tr = tl + 1, bl = tl + columns, br = bl + 1;
                var middle = (positions[tl] + positions[tr] + positions[bl] + positions[br]) * 0.25f;
                var pushed = middle;
                obstacles.CollideBack(ref pushed, toMeasured);
                var shift = pushed - middle;
                if (shift == Vector3.zero) continue;
                Keep(tl, shift);
                Keep(tr, shift);
                Keep(bl, shift);
                Keep(br, shift);
            }
            for (var k = columns; k < Count; k++) positions[k] += squareShift[k];
        }

        /// <summary>A particle belongs to up to four squares. It takes the largest of their shifts, never the sum.</summary>
        void Keep(int k, Vector3 shift)
        {
            if (shift.sqrMagnitude > squareShift[k].sqrMagnitude) squareShift[k] = shift;
        }

        bool Push(ref Vector3 point, Matrix4x4 toMeasured)
        {
            obstacles.CollideBack(ref point, toMeasured);
            return obstacles.CollideKart(ref point);
        }

        void KeepOffBody()
        {
            var toLocal = lastAnchor.inverse;
            for (var k = columns; k < Count; k++)
            {
                var local = toLocal.MultiplyPoint3x4(positions[k]);
                var front = rest[k].z + slack;
                if (local.z <= front) continue;
                local.z = front;
                positions[k] = lastAnchor.MultiplyPoint3x4(local);
            }
        }

        void WriteMesh()
        {
            var toLocal = lastAnchor.inverse;
            var n = Count;
            for (var k = 0; k < n; k++) vertices[k] = vertices[n + k] = toLocal.MultiplyPoint3x4(positions[k]);
            UpdateNormals();
            const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
            mesh.SetVertices(vertices, 0, vertices.Length, flags);
            mesh.SetNormals(normals, 0, normals.Length, flags);
        }

        void UpdateNormals()
        {
            var n = Count;
            for (var j = 0; j < rows; j++)
            for (var i = 0; i < columns; i++)
            {
                var k = j * columns + i;
                var across = vertices[j * columns + Mathf.Min(i + 1, columns - 1)] - vertices[j * columns + Mathf.Max(i - 1, 0)];
                var down = vertices[Mathf.Min(j + 1, rows - 1) * columns + i] - vertices[Mathf.Max(j - 1, 0) * columns + i];
                var normal = Vector3.Cross(across, down);
                normal = normal.sqrMagnitude > MinLength * MinLength ? normal.normalized : Vector3.back;
                normals[k] = normal;
                normals[n + k] = -normal;
            }
        }
    }
}
