using MHK.Core;
using MHK.Karts;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Decides when a computer driver looks back and what it sees there. The driver in last place never looks back.</summary>
    internal sealed class AILookBack
    {
        /// <summary>Seconds a driver looks back at least before it uses something to the rear.</summary>
        public const float Warning = 0.5f;
        const float RearFieldOfView = 120f, RearSightRange = 35f, DropReach = 20f;
        const float MinBehind = 1f, RearLineHalfWidth = 3f, RearLineSpread = 0.1f;
        const float FirstLookMin = 3f, FirstLookSpread = 6f;
        const float SlowRearInterval = 6f, FastRearInterval = 2.5f, RearIntervalCap = 1.3f;
        const float MinRearJitter = 0.7f, MaxRearJitter = 1.3f, MinCasualInterval = 8f, MaxCasualInterval = 20f;
        const float MinDuration = 0.8f, MaxDuration = 1.4f;
        const float PlantCheckInterval = 0.2f, PlantLookDuration = 1.2f, PlantLookLead = 0.3f;

        readonly DifficultySettings difficulty;
        readonly AIBlackboard board;
        readonly System.Random rng;
        float next;
        float plantCheckTimer;

        public AILookBack(DifficultySettings difficulty, AIBlackboard board, System.Random rng)
        {
            this.difficulty = difficulty;
            this.board = board;
            this.rng = rng;
            next = FirstLookMin + rng.NextFloat() * FirstLookSpread;
        }

        /// <summary>Seconds left, 0 or less while looking ahead.</summary>
        public float Remaining { get; private set; }
        /// <summary>Seconds since the look back began.</summary>
        public float Elapsed { get; private set; }
        /// <summary>The driver looks back to plant a trap on a narrow stretch.</summary>
        public bool PlantLook { get; private set; }
        /// <summary>Nearest kart seen during this look back.</summary>
        public Kart SeenBehind { get; private set; }
        public bool Active => Remaining > 0f;

        /// <summary>
        /// Drivers look back more often with a <paramref name="rearItem"/>. With <paramref name="plantNarrow"/> they
        /// wait for a narrow stretch.
        /// </summary>
        public void Tick(Kart kart, bool rearItem, bool plantNarrow, float dt)
        {
            if (Remaining > 0f)
            {
                Remaining -= dt;
                Elapsed += dt;
                SeenBehind = NearestBehind(kart);
                return;
            }
            SeenBehind = null;
            PlantLook = false;
            if (!kart.ControlsEnabled || kart.Effects.ControlsLocked || AIKartQueries.IsLast(kart)) return;
            if (plantNarrow && rearItem && TryPlantLook(kart, dt)) return;
            Schedule(rearItem, dt);
        }

        public void CutShort(float seconds) => Remaining = Mathf.Min(Remaining, seconds);

        /// <summary>A <paramref name="trap"/> only counts a target within drop reach.</summary>
        public static bool InRearLine(Kart kart, Kart target, bool trap)
        {
            var l = kart.transform.InverseTransformPoint(target.transform.position);
            var reach = trap ? DropReach : RearSightRange;
            return -l.z < reach && Mathf.Abs(l.x) < RearLineHalfWidth - RearLineSpread * l.z;
        }

        bool TryPlantLook(Kart kart, float dt)
        {
            plantCheckTimer -= dt;
            if (plantCheckTimer > 0f) return false;
            plantCheckTimer = PlantCheckInterval;
            var d = kart.Progress.PathDistance + board.direction * Mathf.Max(0f, kart.Physics.ForwardSpeed) * (Warning + PlantLookLead);
            if (!AIKartQueries.NarrowRoad(kart, board.route, d)) return false;
            Start(PlantLookDuration, true);
            return true;
        }

        void Schedule(bool rearItem, float dt)
        {
            var rearInterval = Mathf.Lerp(SlowRearInterval, FastRearInterval, difficulty.aiPrecision);
            if (rearItem) next = Mathf.Min(next, rearInterval * RearIntervalCap);
            next -= dt;
            if (next > 0f) return;
            next = rearItem ? rearInterval * rng.Range(MinRearJitter, MaxRearJitter) : rng.Range(MinCasualInterval, MaxCasualInterval);
            Start(rng.Range(MinDuration, MaxDuration), false);
        }

        void Start(float duration, bool plant)
        {
            Remaining = duration;
            Elapsed = 0f;
            PlantLook = plant;
        }

        static Kart NearestBehind(Kart kart)
        {
            Kart best = null;
            var bestDistance = RearSightRange;
            var tf = kart.transform;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var o = karts[i];
                if (o == kart || o.Eliminated) continue;
                var l = tf.InverseTransformPoint(o.transform.position);
                l.y = 0f;
                var distance = l.magnitude;
                if (l.z >= -MinBehind || distance >= bestDistance || Vector3.Angle(Vector3.back, l) > RearFieldOfView * 0.5f) continue;
                best = o;
                bestDistance = distance;
            }
            return best;
        }
    }
}
