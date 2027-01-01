using System;
using System.Collections.Generic;
using MHK.Audio;
using MHK.Ghosts;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Audio;

namespace MHK.Race
{
    /// <summary>Bridge that collapses after the first kart drives onto it and stays down for the rest of the race.</summary>
    /// <remarks>Must run after the karts have moved and before the ghost recorder.</remarks>
    [DefaultExecutionOrder(900)]
    [AddComponentMenu("MHK/Track/Collapsing Bridge")]
    public partial class CollapsingBridge : MonoBehaviour
    {
        /// <summary>A line across the road. The bridge covers the area between its gates.</summary>
        [Serializable]
        public struct Gate
        {
            [Tooltip("Left end of the line, relative to the bridge object.")]
            public Vector3 left;
            [Tooltip("Right end of the line, relative to the bridge object.")]
            public Vector3 right;
        }

        /// <summary>A piece of the bridge that falls.</summary>
        [Serializable]
        public struct Segment
        {
            [Tooltip("Object that falls. It must not be marked as Batching Static.")]
            public Transform piece;
            [Tooltip("Seconds from the start of the collapse until this piece falls.")]
            [Min(0f)] public float delay;
        }

        [Tooltip("Alternative route that the bridge is on. Computer drivers avoid it after the collapse starts. Leave empty if the bridge is not on a route.")]
        public TrackPath route;
        [Tooltip("Lines across the road in driving order. At least two are needed. Karts between them set off the bridge and later fall.")]
        public List<Gate> gates = new();
        [Tooltip("Metres by which the bridge area reaches past both ends of the gates.")]
        [Min(0f)] public float sideMargin = 1f;
        [Tooltip("Metres above and below the gates within which a kart counts as on the bridge.")]
        [Min(0f)] public float heightRange = 3f;
        [Tooltip("Seconds from the first kart on the bridge to the start of the collapse.")]
        [Min(0f)] public float triggerWait = 1f;
        [Tooltip("Seconds from the start of the collapse until karts on the bridge fall.")]
        [Min(0f)] public float dropWait = 0.5f;
        [Tooltip("How fast the pieces speed up as they fall, in metres per second squared.")]
        [Min(0.01f)] public float fallAcceleration = 150f;
        [Tooltip("Metres a piece falls before it disappears.")]
        [Min(0f)] public float fallDepth = 40f;
        [Tooltip("Pieces of the bridge that fall.")]
        public List<Segment> segments = new();

        [Header("Sound")]
        [Tooltip("Sound played at the bridge when the collapse starts. Can be empty.")]
        public AudioResource sound;
        [Tooltip("Volume of the collapse sound.")]
        [Range(0f, 1f)] public float soundVolume = 1f;
        [Tooltip("How far the collapse sound carries.")]
        public SoundRange soundRange = new();

        const float SoundLateness = 0.5f;

        enum Phase { Rest, Falling, Gone }

        [AutoStaticsCleanup] static readonly List<CollapsingBridge> Active = new();

        Vector2[] corners = Array.Empty<Vector2>();
        Vector2 boundsMin, boundsMax;
        float minY, maxY;
        float routeStart, routeEnd;
        Vector3 centre;
        Vector3[] restPositions = Array.Empty<Vector3>();
        Renderer[] renderers = Array.Empty<Renderer>();
        float goneAfter;
        Phase shown = Phase.Rest;
        bool soundPlayed;
        int liveTrigger = -1;
        GhostData replayData;
        int replayTrigger = -1;

        [Tooltip("ID of the bridge in online races. It must be unique in the track and its overlays. Leave it empty and it is filled in for you.")]
        public string gameplayId;

        /// <summary>Index of the bridge in the online race, -1 until it is assigned.</summary>
        public int NetId { get; internal set; } = -1;

        void Awake()
        {
            BakeCorridor();
            BakeRoute();
            BakeSegments();
        }

        void OnEnable() => Active.Add(this);
        void OnDisable() => Active.Remove(this);

        void BakeCorridor()
        {
            var n = gates.Count;
            corners = new Vector2[2 * n];
            boundsMin = new Vector2(float.MaxValue, float.MaxValue);
            boundsMax = new Vector2(float.MinValue, float.MinValue);
            minY = float.MaxValue;
            maxY = float.MinValue;
            var sum = Vector3.zero;
            for (var i = 0; i < n; i++)
            {
                var l = transform.TransformPoint(gates[i].left);
                var r = transform.TransformPoint(gates[i].right);
                var across = new Vector2(r.x - l.x, r.z - l.z);
                var length = across.magnitude;
                var grow = length > 1e-4f ? across * (sideMargin / length) : Vector2.zero;
                corners[2 * i] = new Vector2(l.x, l.z) - grow;
                corners[2 * i + 1] = new Vector2(r.x, r.z) + grow;
                for (var k = 2 * i; k <= 2 * i + 1; k++)
                {
                    boundsMin = Vector2.Min(boundsMin, corners[k]);
                    boundsMax = Vector2.Max(boundsMax, corners[k]);
                }
                minY = Mathf.Min(minY, Mathf.Min(l.y, r.y));
                maxY = Mathf.Max(maxY, Mathf.Max(l.y, r.y));
                sum += l + r;
            }
            minY -= heightRange;
            maxY += heightRange;
            centre = n > 0 ? sum / (2 * n) : transform.position;
        }

        /// <summary>Call this after the nodes of <see cref="route"/> changed.</summary>
        public void RebakeRoute() => BakeRoute();

        void BakeRoute()
        {
            routeStart = float.MaxValue;
            routeEnd = float.MinValue;
            if (route == null || route.Count < 2) return;
            foreach (var g in gates)
            {
                var d = route.Project(transform.TransformPoint((g.left + g.right) * 0.5f));
                routeStart = Mathf.Min(routeStart, d);
                routeEnd = Mathf.Max(routeEnd, d);
            }
        }

        void BakeSegments()
        {
            var n = segments.Count;
            restPositions = new Vector3[n];
            renderers = new Renderer[n];
            var lastDelay = 0f;
            for (var i = 0; i < n; i++)
            {
                var piece = segments[i].piece;
                if (piece == null) continue;
                restPositions[i] = piece.position;
                renderers[i] = piece.GetComponent<Renderer>();
                lastDelay = Mathf.Max(lastDelay, segments[i].delay);
            }
            goneAfter = lastDelay + Mathf.Sqrt(2f * fallDepth / fallAcceleration);
        }

        /// <summary>Race tick at which the bridge was set off, or -1 if that has not happened by the given tick.</summary>
        public int TriggerTickAt(int ticks)
        {
            if (TryGetReplay(out var data))
            {
                if (data != replayData) FindReplayTrigger(data);
                return replayTrigger >= 0 && ticks >= replayTrigger ? replayTrigger : -1;
            }
            return liveTrigger >= 0 && ticks >= liveTrigger ? liveTrigger : -1;
        }

        /// <summary>True from the moment the first kart sets it off, before anything falls.</summary>
        public bool Triggered => TriggerTickAt(RaceClock.Ticks) >= 0;

        /// <summary>True once karts on the bridge fall.</summary>
        public bool IsDown
        {
            get
            {
                var ticks = RaceClock.Ticks;
                var trigger = TriggerTickAt(ticks);
                return trigger >= 0 && RaceClock.SecondsAt(ticks - trigger) > triggerWait + dropWait;
            }
        }

        public bool Contains(Vector3 position)
        {
            if (corners.Length < 4 || position.y < minY || position.y > maxY) return false;
            var p = new Vector2(position.x, position.z);
            if (p.x < boundsMin.x || p.y < boundsMin.y || p.x > boundsMax.x || p.y > boundsMax.y) return false;
            for (var i = 0; i + 3 < corners.Length; i += 2)
                if (InQuad(p, corners[i], corners[i + 1], corners[i + 3], corners[i + 2])) return true;
            return false;
        }

        /// <summary>Whether a point lies on any bridge that is down.</summary>
        public static bool IsDownAt(Vector3 position)
        {
            for (var i = 0; i < Active.Count; i++)
                if (Active[i].Contains(position) && Active[i].IsDown) return true;
            return false;
        }

        /// <summary>Whether a bridge that was set off lies on the route at or after the given distance in metres.</summary>
        public static bool CutsRoute(TrackPath line, float fromDistance)
        {
            if (line == null) return false;
            for (var i = 0; i < Active.Count; i++)
            {
                var b = Active[i];
                if (b.route == line && b.routeEnd >= fromDistance && b.Triggered) return true;
            }
            return false;
        }

        void FixedUpdate()
        {
            var ticks = RaceClock.Ticks;
            var online = Powerups.OnlineItems.Active;
            if ((liveTrigger > ticks && !online) || !RaceClock.Running) liveTrigger = -1;
            if (liveTrigger >= 0 || !RaceClock.Running || TryGetReplay(out _)) return;
            var race = RaceManager.Current;
            var karts = race.Karts;
            for (var i = 0; i < karts.Count; i++)
            {
                var kart = karts[i];
                var body = kart != null && kart.Physics != null ? kart.Physics.Body : null;
                if (body == null || (online && kart.IsRemote) || !Contains(body.position)) continue;
                liveTrigger = ticks;
                if (online) Powerups.OnlineItems.SendBridgeTrigger(this, ticks);
                return;
            }
        }

        /// <summary>Takes the tick the server chose, which counts for all players.</summary>
        internal void SetSharedTrigger(int tick) => liveTrigger = Mathf.Max(0, tick);

        static bool TryGetReplay(out GhostData data)
        {
            var race = RaceManager.Current;
            var run = race != null ? race.TimeTrial : null;
            var ghost = run != null && run.IsReplay ? run.Spectated : null;
            data = ghost != null ? ghost.Data : null;
            return data != null;
        }

        void FindReplayTrigger(GhostData data)
        {
            replayData = data;
            replayTrigger = -1;
            var frames = data.frames;
            for (var i = 1; i < frames.Length; i++)
            {
                if (!Contains(frames[i].position)) continue;
                replayTrigger = i;
                return;
            }
        }

        void Update()
        {
            var race = RaceManager.Current;
            var trigger = race != null && race.ClockRunning ? TriggerTickAt(race.RaceTicks) : -1;
            var t = trigger >= 0 ? RaceClock.RenderSeconds - RaceClock.SecondsAt(trigger) - triggerWait : double.NegativeInfinity;
            UpdateSound(t);
            var phase = t <= 0.0 ? Phase.Rest : t >= goneAfter ? Phase.Gone : Phase.Falling;
            if (phase == shown && phase != Phase.Falling) return;
            shown = phase;
            PlacePieces(t);
        }

        void UpdateSound(double t)
        {
            if (t < 0.0)
            {
                soundPlayed = false;
                return;
            }
            if (soundPlayed) return;
            soundPlayed = true;
            if (t < SoundLateness) AudioManager.PlaySfx(sound, centre, soundVolume, 1f, soundRange);
        }

        void PlacePieces(double t)
        {
            for (var i = 0; i < segments.Count; i++)
            {
                var piece = segments[i].piece;
                if (piece == null) continue;
                var u = (float)(t - segments[i].delay);
                var drop = u > 0f ? Mathf.Min(0.5f * fallAcceleration * u * u, fallDepth) : 0f;
                piece.position = restPositions[i] + Vector3.down * drop;
                if (renderers[i] != null) renderers[i].enabled = drop < fallDepth;
            }
        }

        static bool InQuad(Vector2 p, Vector2 a, Vector2 b, Vector2 c, Vector2 d) =>
            Crosses(p, a, b) ^ Crosses(p, b, c) ^ Crosses(p, c, d) ^ Crosses(p, d, a);

        static bool Crosses(Vector2 p, Vector2 a, Vector2 b) =>
            (a.y > p.y) != (b.y > p.y) && p.x < a.x + (p.y - a.y) * (b.x - a.x) / (b.y - a.y);

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.1f);
            for (var i = 0; i < gates.Count; i++)
            {
                var l = transform.TransformPoint(gates[i].left);
                var r = transform.TransformPoint(gates[i].right);
                Gizmos.DrawLine(l, r);
                if (i == 0) continue;
                Gizmos.DrawLine(transform.TransformPoint(gates[i - 1].left), l);
                Gizmos.DrawLine(transform.TransformPoint(gates[i - 1].right), r);
            }
        }
#endif
    }
}
