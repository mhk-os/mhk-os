using MHK.Core;
using MHK.Karts;
using MHK.Race;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Works out how fast a computer driver can go and still brake in time for the bends ahead.</summary>
    internal sealed class AICornerPlanner
    {
        const float Step = 2f;
        const float MinHorizon = 12f, HorizonMargin = 10f;
        const float SideTangentSmoothing = 2f, MinBendRadius = 0.5f;
        const float BendSpeedFloor = 12f;

        readonly AIRouteFollower line;
        readonly AITurnLimit turn;

        public AICornerPlanner(AIRouteFollower line, AITurnLimit turn)
        {
            this.line = line;
            this.turn = turn;
        }

        public void Refresh(Kart kart, DifficultySettings difficulty, GameConfig cfg) =>
            turn.Refresh(kart, kart.NormalTopSpeed, cfg.aiTurnRadiusMargin * Mathf.Lerp(cfg.aiImpreciseTurnMargin, 1f, difficulty.aiPrecision),
                cfg.aiCornerGrip, cfg.aiBrakeGrip);

        /// <summary>
        /// Highest speed for the bends ahead in m/s, or infinity when nothing needs braking. Metres over a gap don't
        /// count as braking distance, because the kart flies there.
        /// </summary>
        public float CornerSpeed(Kart kart, float speed, float speedScale, float laneU)
        {
            if (!turn.Ready) return float.PositiveInfinity;
            var floor = BendSpeedFloor * speedScale;
            var turnIn = turn.LockTime;
            var horizon = Mathf.Max(MinHorizon, turn.BrakingDistance(speed, floor) + speed * turnIn + HorizonMargin);
            var aside = (laneU - AILanes.Centre) * line.Width(0f);
            var miss = OffLane(kart, laneU);
            var best = float.PositiveInfinity;
            var flown = 0f;
            for (var d = Step; d <= horizon; d += Step)
            {
                if (line.GapAt(d)) flown += Step;
                var radius = line.Radius(d, out var friction, out var side);
                var bend = turn.SpeedFor(Mathf.Max(MinBendRadius, radius - Mathf.Max(0f, aside * side) - miss), friction);
                if (float.IsPositiveInfinity(bend)) continue;
                bend = Mathf.Max(floor, bend);
                best = Mathf.Min(best, turn.SpeedBefore(bend, d - Step - flown - bend * turnIn));
            }
            return best;
        }

        float OffLane(Kart kart, float laneU)
        {
            var side = TrackPath.RightOf(line.Tangent(0f, SideTangentSmoothing));
            return Mathf.Abs(Vector3.Dot(kart.transform.position - line.Point(0f, laneU), side));
        }
    }
}
