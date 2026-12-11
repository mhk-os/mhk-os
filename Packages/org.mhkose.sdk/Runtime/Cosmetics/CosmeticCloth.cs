using MHK.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace MHK.Cosmetics
{
    /// <summary>
    /// A cape of cloth on a body cosmetic. Its top edge runs along x through this transform's origin and stays pinned
    /// there, the rest is a grid of particles moved by Verlet steps. Gravity pulls them, air drag takes them towards the
    /// wind of the kart's speed and a breeze, and they flutter in ripples that run down to the hem, quicker and stronger
    /// the stronger the wind. When the kart changes speed or turns they swing. Distance constraints hold it together.
    /// Dressed on a driver it is simulated in the kart's frame (<see cref="Obstacles"/>),
    /// so the driver's bob and the engine's shake carry it along without shaking it. It keeps behind the driver's back,
    /// which follows the bone it hangs from, and lies on the kart and the road, edges included, so it falls onto the engine.
    /// Without obstacles no particle swings further towards the driver than its rest shape allows. The detail of the
    /// grid, the number of constraint passes and the step rate follow <see cref="GraphicsQuality.Cloth"/>, read when the
    /// cape is built. A new cape starts raised and falls into place. A cape that no camera draws is not simulated and
    /// starts again from its rest shape once it is drawn.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [DefaultExecutionOrder(100)]
    public sealed class CosmeticCloth : MonoBehaviour
    {
        [SerializeField, Tooltip("Width of the top edge (m, model space).")]
        float topWidth = 0.3f;
        [SerializeField, Tooltip("Width of the bottom edge (m, model space).")]
        float bottomWidth = 0.46f;
        [SerializeField, Tooltip("Length from the top edge to the bottom edge (m, model space).")]
        float length = 0.8f;
        [SerializeField, Range(0f, 80f), Tooltip("Degrees the cape stands back from hanging straight down in its rest shape.")]
        float restAngle = 30f;
        [SerializeField, Tooltip("How far (m, model space) the side edges curve forward around the shoulders in the rest shape.")]
        float wrap = 0.06f;
        [SerializeField, Range(0f, 1f), Tooltip("How strongly each step pulls the cloth back to its rest shape (0 = limp).")]
        float shapeStiffness = 0.0015f;
        [SerializeField, Range(0f, 180f), Tooltip("Degrees the cape stands back from hanging straight down when it appears, so it falls into place.")]
        float dropAngle = 120f;
        [SerializeField, Tooltip("Air drag (1/s) that calms the cloth's own movement.")]
        float drag = 1.8f;
        [SerializeField, Tooltip("How quickly the cloth takes on the speed of the wind (1/s), which blows it back.")]
        float wind = 4.5f;
        [SerializeField, Tooltip("Strongest wind (m/s), from the kart's speed and the breeze.")]
        float maxWind = 30f;
        [SerializeField, Tooltip("Wind (m/s) from behind the driver that the cape always feels, so it stirs while standing.")]
        float breeze = 0.7f;
        [SerializeField, Range(0f, 1f), Tooltip("How strongly the cape swings when the kart speeds up, brakes or turns (1 = as loose cloth would).")]
        float inertia = 0.6f;
        [SerializeField, Tooltip("Flutter in the wind (m/s² per m/s of wind).")]
        float flutter = 1.1f;
        [SerializeField, Tooltip("How far (m, model space) the cloth may swing forward of its rest shape towards the driver " +
                                 "when it has no obstacles, which keeps it out of the driver's back and the seat.")]
        float slack = 0.03f;

        // Columns and rows of the grid, constraint passes per step and steps per second, per ClothDetail. Low stays at
        // about the particles and steps a short cape had on Low, for weak devices.
        static readonly (int columns, int rows, int passes, float rate)[] Details = { (5, 9, 3, 45f), (6, 13, 4, 60f), (8, 16, 5, 60f) };
        const int MaxStepsPerFrame = 4;
        // A jump further than this in one frame (respawn) starts the cloth again from its rest shape.
        const float TeleportDistance = 4f;
        // Flutter across and along the cloth (Hz in still air), the wind (m/s) that doubles how quickly it flutters, the
        // phase (radians) the ripples lag from the neck to the hem, so they run down the cape, and the seconds after which
        // both flutters repeat, which keeps the flutter's clock small.
        const float FlutterHz = 2.3f, FlutterRowHz = 1.7f, FlutterDoublingWind = 9f, FlutterLag = 12f, FlutterPeriod = 10f;
        const float Damping = 0.995f;
        const float MinLength = 1e-5f;
        // Share of the way along the surface a particle lying on the kart moves back to where its step began, per
        // constraint pass, so the cape stays where it fell instead of sliding off.
        const float Friction = 0.8f;
        // Seconds over which the kart's velocity and turn rate are smoothed before the cape feels them, which filters out
        // hops, bumps and the body's shake, and the strongest swing (m/s²) they may cause.
        const float MotionSmoothing = 0.12f;
        const float MaxSwing = 25f;
        // Furthest a particle moves relative to the kart in one step (m in the frame), so a bad step cannot fling it off.
        const float MaxStepTravel = 0.25f;

        int columns, rows, passes;
        float stepTime, accumulated;
        // Particles in the space of the frame they are simulated in (the kart's, else this transform's at the last frame).
        Vector3[] positions, previous, rest;
        // The shift each particle takes from the squares around it kept out of the obstacles (Collide).
        Vector3[] squareShift;
        int[] constraintA, constraintB;
        float[] constraintLength;
        // Constraints along a row or down a column, whose middles are kept out of the obstacles too.
        int structural;
        Vector3[] vertices, normals;
        Mesh mesh;
        MeshRenderer meshRenderer;
        ClothObstacles obstacles;
        // This transform in the frame's space at the last frame, when the obstacles were given (the pose the driver's back
        // was measured in) and the frame's world pose at the last frame.
        Matrix4x4 lastAnchor, measuredAnchor, lastFrame;
        Vector3 frameVelocity, frameAcceleration, frameTurn;
        // Seconds of flutter so far, which run faster in stronger wind.
        float flutterTime;
        bool simulating, started, hasMeasuredAnchor;

        int Count => columns * rows;

        /// <summary>
        /// What the cape stays out of, the driver's back and the kart, and the kart's frame it is simulated in. Given in
        /// the pose the obstacles were measured in. Null keeps it behind its rest shape.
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
        /// Builds the cloth mesh in its rest shape. The cape does it on Awake, and the editor's icon renderer calls it on
        /// a preview instance. The grid detail is <see cref="GraphicsQuality.Cloth"/>'s at this moment.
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

        // Particle k of the cape standing back tilt degrees from hanging straight down.
        Vector3 Shape(int k, float tilt)
        {
            var along = k / columns / (rows - 1f);
            var across = k % columns / (columns - 1f) * 2f - 1f;
            var width = Mathf.Lerp(topWidth, bottomWidth, along);
            var down = along * length;
            // The edges curve forward around the shoulders, less so towards the bottom.
            var curve = wrap * across * across * (1f - 0.5f * along);
            var angle = tilt * Mathf.Deg2Rad;
            return new Vector3(across * 0.5f * width, -down * Mathf.Cos(angle), curve - down * Mathf.Sin(angle));
        }

        // Rows and columns first (structural), then both diagonals against shearing and every second particle down and
        // across against folding.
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

        // Two sides with their own vertices, so both are lit from their own side.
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
                // Front faces away from the back (-z), the back side the other way.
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

        // The kart's frame with obstacles. Without, this transform's parent stands in (the prefab root in a preview).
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

        // The first start is raised, so the cape falls into place. Later ones (drawn again, respawned) start at rest.
        void Restart(Matrix4x4 frameNow, Matrix4x4 anchorNow)
        {
            for (var k = 0; k < Count; k++) positions[k] = previous[k] = anchorNow.MultiplyPoint3x4(started ? rest[k] : Shape(k, dropAngle));
            started = true;
            lastFrame = frameNow;
            lastAnchor = anchorNow;
            frameVelocity = frameAcceleration = frameTurn = Vector3.zero;
            accumulated = 0f;
            simulating = true;
            // Room for the cape blown back and up, so its bounds never need recalculating (built, they fit the rest shape).
            var reach = Mathf.Max(topWidth, bottomWidth) + length;
            mesh.bounds = new Bounds(new Vector3(0f, 0f, -length * 0.5f), new Vector3(2f * reach, 2f * reach, 2f * reach));
        }

        // The frame's smoothed world velocity and acceleration, and its turn rate (rad/s about each world axis). The cape
        // swings from these instead of being carried along with every jolt.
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

        // The bone moved in the frame (the driver's bob, a lean into a turn). The whole cape goes along as it is.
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
                // Turning, the cloth is flung outwards from the axis through the frame's origin.
                var p = positions[k];
                var flung = -Vector3.Cross(turn, Vector3.Cross(turn, p)) * inertia;
                var v = (p - previous[k]) * Damping;
                // Drag takes the cloth towards the wind's speed, so it streams back instead of being pushed ever harder.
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

        // Moves the cloth out of the driver's back and up onto the kart. The back moved with the bone the cape hangs from
        // since it was measured, at the neck more than further down (ClothObstacles.CollideBack). A particle the kart
        // holds up keeps most of its place along the surface, as cloth does with friction. The middles of the rows and
        // columns and of each square between them are kept out too, so the kart's edges and a round back do not poke
        // between particles.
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
            // The squares keep out of the back only (a round back pokes between particles, the kart's edges are held by the
            // rows and columns). A particle shares up to four squares and takes the biggest of their shifts, never their sum.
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

        void Keep(int k, Vector3 shift)
        {
            if (shift.sqrMagnitude > squareShift[k].sqrMagnitude) squareShift[k] = shift;
        }

        // True when the kart holds the point up.
        bool Push(ref Vector3 point, Matrix4x4 toMeasured)
        {
            obstacles.CollideBack(ref point, toMeasured);
            return obstacles.CollideKart(ref point);
        }

        // A cape without obstacles keeps out of the driver's back and the seat, which are in front of its rest shape (+z),
        // so no particle swings further forward than its rest place and the slack.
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

        // Normals from the neighbours along the row and down the column. The front side faces -z at rest.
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
