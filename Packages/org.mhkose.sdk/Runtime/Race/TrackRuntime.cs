using System.Collections.Generic;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Root object of a track scene with its start grid, kill height and camera settings. The closed Track Path below it
    /// is the main racing line, and open ones are alternative routes.
    /// </summary>
    [AddComponentMenu("MHK/Track/Track Runtime")]
    public partial class TrackRuntime : MonoBehaviour
    {
        /// <summary>Smallest share of the lap an alternative route may bypass.</summary>
        public const float MinBypassLapFraction = 0.01f;
        /// <summary>Largest share of the lap an alternative route may bypass.</summary>
        public const float MaxBypassLapFraction = 0.5f;

        [Tooltip("Start positions, beginning with the pole. The forward axis of each points in driving direction.")]
        public List<Transform> startGrid = new();
        [Tooltip("A kart in the air falls off the track when there is no ground within this many metres below it. Zero turns this off.")]
        [Min(0f)] public float fallDepth;
        [Tooltip("Karts below this world height in metres are respawned.")]
        public float killHeight = -30f;
        [Tooltip("Layers that count as ground when karts are placed and for Fall Depth.")]
        public LayerMask groundMask = ~0;

        [Header("Race camera")]
        [Tooltip("Distance in metres beyond which the race camera draws nothing.")]
        public float farClip = 1000f;
        [Tooltip("Distance in metres at which fog hides everything. Objects on the Scenery layer are not drawn beyond it. Zero uses Far Clip. The player's render distance setting scales it.")]
        [Min(0f)] public float renderDistance;
        [Tooltip("Background colour where nothing is drawn. Used when the scene has no skybox.")]
        public Color backgroundColor = new(0.5f, 0.67f, 0.85f);

        /// <summary>The sky itself hides everything beyond <see cref="renderDistance"/>, so no fog is needed.</summary>
        internal bool SkyHidesDistance { get; set; }

        /// <summary>Name of the child group holding the render geometry.</summary>
        public const string VisualGroup = "Visual";
        /// <summary>Name of the child group holding the collision geometry.</summary>
        public const string CollisionGroup = "Collision";

        [AutoStaticsCleanup] public static TrackRuntime Current { get; private set; }

        [AutoStaticsCleanup] static readonly List<TrackPath> scratchPaths = new();

        TrackPath mainPath;
        readonly List<TrackPath> routes = new();
        bool linesFound;
        float[] joinStart;
        float[] joinSpan;

        TrackZone[] portals;

        public IReadOnlyList<TrackZone> Portals
        {
            get
            {
                if (portals != null) return portals;
                var zones = GetComponentsInChildren<TrackZone>(true);
                portals = System.Array.FindAll(zones, z => z.kind == TrackZoneKind.Portal && z.respawnPoint != null);
                return portals;
            }
        }

        /// <summary>Finds the first portal crossed on the way. The fraction is the share of the way before it.</summary>
        public bool TryCrossPortal(Vector3 from, Vector3 to, out TrackZone gate, out float fraction)
        {
            gate = null;
            fraction = 1f;
            var gates = Portals;
            for (var i = 0; i < gates.Count; i++)
            {
                var candidate = gates[i];
                if (!candidate.TryCrossing(from, to, out var t) || (gate != null && t >= fraction)) continue;
                fraction = t;
                gate = candidate;
            }
            return gate != null;
        }

        void Awake() => Current = this;

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

#if UNITY_EDITOR
        static int editorLinesVersion;
        int foundLinesVersion = -1;

        [UnityEditor.InitializeOnLoadMethod]
        static void WatchHierarchy() => UnityEditor.EditorApplication.hierarchyChanged += MarkLinesEdited;

        /// <summary>Makes every track look for its racing lines again. Does nothing in play mode.</summary>
        public static void MarkLinesEdited()
        {
            if (!Application.isPlaying) editorLinesVersion++;
        }
#endif

        /// <summary>The first enabled closed path below this object, null when there is none.</summary>
        public TrackPath MainPath
        {
            get
            {
                FindLines();
                return mainPath;
            }
        }

        /// <summary>The enabled open paths below this object that pass <see cref="RouteProblem"/>.</summary>
        public IReadOnlyList<TrackPath> Routes
        {
            get
            {
                FindLines();
                return routes;
            }
        }

        /// <summary>Index in <see cref="Routes"/>, or -1.</summary>
        public int RouteIndex(TrackPath route)
        {
            FindLines();
            return route != null ? routes.IndexOf(route) : -1;
        }

        public static bool TryGetMainPath(out TrackPath mainPath)
        {
            var track = Current;
            mainPath = track != null && track.HasMainPath ? track.MainPath : null;
            return mainPath != null;
        }

        public bool HasMainPath => MainPath != null && MainPath.Count > 1;

        public static bool IsBelowKillHeight(Vector3 position)
        {
            var track = Current;
            return track != null && position.y < track.killHeight;
        }

        /// <summary>The ground layers without karts and items.</summary>
        public int ObstacleMask => groundMask & ~GameLayers.KartAndItemMask;

        /// <summary>Main-line distance in metres where the route leaves the main line.</summary>
        public float BranchJoinStart(int index)
        {
            BakeJoins();
            return joinStart[index];
        }

        /// <summary>Metres of the main line that the route bypasses.</summary>
        public float BranchSpan(int index)
        {
            BakeJoins();
            return joinSpan[index];
        }

        /// <summary>Main-line distance in metres where the route rejoins the main line.</summary>
        public float BranchJoinEnd(int index) => MainPath.WrapDistance(BranchJoinStart(index) + BranchSpan(index));

        /// <summary>Converts a distance along a route to the matching distance on the main line.</summary>
        public float MapToMain(int index, float branchDistance)
        {
            BakeJoins();
            var branch = routes[index];
            var t = branch != null && branch.Length > 0.01f ? Mathf.Clamp01(branchDistance / branch.Length) : 0f;
            return mainPath.WrapDistance(joinStart[index] + joinSpan[index] * t);
        }

        /// <summary>Whether a collapsing bridge that was set off lies on the route at or after the given distance.</summary>
        public bool IsRouteCut(int index, float fromDistance = 0f) =>
            index >= 0 && index < Routes.Count && CollapsingBridge.CutsRoute(routes[index], fromDistance);

        /// <summary>Call this after changing paths, so the racing lines are looked up again.</summary>
        public void InvalidateLines()
        {
            linesFound = false;
            joinStart = null;
            portals = null;
        }

        void FindLines()
        {
#if UNITY_EDITOR
            if (foundLinesVersion != editorLinesVersion)
            {
                foundLinesVersion = editorLinesVersion;
                linesFound = false;
            }
#endif
            if (linesFound) return;
            linesFound = true;
            joinStart = null;
            mainPath = null;
            routes.Clear();
            GetComponentsInChildren(false, scratchPaths);
            foreach (var p in scratchPaths)
                if (p.closed && p.enabled)
                {
                    mainPath = p;
                    break;
                }
            foreach (var p in scratchPaths)
            {
                if (p.closed || !p.enabled) continue;
                var problem = RouteProblem(mainPath, p);
                if (problem == null) routes.Add(p);
                else if (Application.isPlaying) Debug.LogWarning($"[Track] '{p.name}' is not used as an alternative route: {problem}.", p);
            }
            scratchPaths.Clear();
        }

        void BakeJoins()
        {
            FindLines();
            if (joinStart != null && joinStart.Length == routes.Count) return;
            var n = routes.Count;
            joinStart = new float[n];
            joinSpan = new float[n];
            for (var i = 0; i < n; i++) ComputeJoin(mainPath, routes[i], out joinStart[i], out joinSpan[i]);
        }

        public const string ReversedRouteProblem = "it is drawn against the driving direction";

        /// <summary>Why an open path cannot be an alternative route, or null when it can.</summary>
        public static string RouteProblem(TrackPath main, TrackPath route)
        {
            if (main == null || main.Count < 2) return "the track has no closed main racing line";
            if (route.Count < 2) return "it needs at least 2 nodes";
            ComputeJoin(main, route, out var start, out var span);
            var lap = main.Length;
            if (span >= MinBypassLapFraction * lap && span <= MaxBypassLapFraction * lap) return null;
            var reverse = lap - span;
            if (reverse >= MinBypassLapFraction * lap && reverse <= MaxBypassLapFraction * lap) return ReversedRouteProblem;
            return $"it joins the main line at {start:0} -> {main.WrapDistance(start + span):0} m and must bypass " +
                   $"{MinBypassLapFraction:P0} to {MaxBypassLapFraction:P0} of the lap in driving direction";
        }

        /// <summary>Measures where a route leaves the main line and how many metres of it the route bypasses.</summary>
        public static void ComputeJoin(TrackPath main, TrackPath branch, out float start, out float span)
        {
            start = 0f;
            span = 0f;
            if (main == null || branch == null || main.Count < 2 || branch.Count < 2) return;
            start = main.Project(branch.GetNodePosition(0));
            var end = main.Project(branch.GetNodePosition(branch.Count - 1));
            span = main.WrapDistance(end - start);
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            if (MainPath != null) mainPath.DrawGizmoLines();
            foreach (var route in routes)
                if (route != null) route.DrawGizmoLines();
        }
#endif
    }
}
