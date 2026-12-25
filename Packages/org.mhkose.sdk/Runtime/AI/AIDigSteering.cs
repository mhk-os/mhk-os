using MHK.Karts;
using MHK.Powerups;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Steers a computer driver while it tunnels under the track with a molehill.</summary>
    internal sealed class AIDigSteering
    {
        const float AheadSeconds = 0.45f, MinAhead = 6f, MaxAhead = 24f;
        const float ChaseShare = 0.9f;
        const float MinReach = 1f;

        readonly AIRouteFollower line;

        public AIDigSteering(AIRouteFollower line) => this.line = line;

        /// <summary>Aims at an opponent ahead when the dig can still catch one.</summary>
        public void Steer(Kart kart, MolehillPowerup dig, float laneU, ref KartInput input)
        {
            var ahead = Mathf.Clamp(dig.Speed * AheadSeconds, MinAhead, MaxAhead);
            var target = AIItemJudge.DigTarget(kart, dig.Remaining * ChaseShare, dig.Speed, line.Direction, out var caught);
            if (target != null && line.TryLaneOf(target, out var lane, out _))
            {
                laneU = lane;
                ahead = Mathf.Min(ahead, caught);
            }
            SteerAt(dig, line.Point(ahead, laneU), ref input);
        }

        public void SteerAt(MolehillPowerup dig, Vector3 target, ref KartInput input)
        {
            var to = target - dig.Head;
            to.y = 0f;
            var reach = Mathf.Max(MinReach, to.magnitude);
            var alpha = Mathf.Clamp(Vector3.SignedAngle(dig.Heading, to, Vector3.up), -90f, 90f) * Mathf.Deg2Rad;
            var yawRate = dig.Speed * 2f * Mathf.Sin(alpha) / reach * Mathf.Rad2Deg;
            input.steer = dig.TurnRate > 0f ? Mathf.Clamp(yawRate / dig.TurnRate, -1f, 1f) : 0f;
            input.throttle = 1f;
            input.brake = 0f;
        }
    }
}
