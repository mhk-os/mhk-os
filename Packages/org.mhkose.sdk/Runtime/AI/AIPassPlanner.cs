using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using MHK.Powerups;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>
    /// Picks a passing side before the driver catches slower traffic and holds it until clear. Follow speed applies
    /// when neither side is free or the driver needs time to move out. A driver that hunts shrunk karts steers
    /// towards one it can flatten (<see cref="DifficultySettings.aiFlattenSeekChance"/>).
    /// </summary>
    internal sealed class AIPassPlanner
    {
        public const float MinClosing = 0.5f;
        const float BlockGap = 3f, ReturnGap = 1.5f, PassClearMargin = 2f, AbortDrop = 2f, AbortSeconds = 0.3f;
        const float FollowGap = 2.5f, FollowHeadway = 0.25f, FollowBackOff = 1f, CrawlSpeed = 2f, LaneLag = 0.3f;
        const float BrakePreview = 0.8f, UrgentSeconds = 1f, LostSeconds = 1f;
        // Don't sit directly behind a kart at about our speed if there's a comfortable lane alongside it.
        const float ShadowGap = 8f, ShadowRelease = 14f, ShadowClosing = 2f, ShadowEdgeMargin = 0.5f;
        const float TrafficReach = 10f, AlongsideMargin = 1f, DefaultHalfWidth = 0.6f, DefaultHalfLength = 1f;
        const float FlattenReach = 30f, FlattenSwerveShare = 0.5f;
        const float JumpApproachSeconds = 1.5f, JumpApproachMin = 25f, JumpSpeedShare = 0.85f;

        public delegate bool HazardCheck(Kart kart, float speed, float range, float roadShift, float lane);

        // All distances are in metres except the lateral clearance Half, in lanes at the other kart.
        readonly struct Traffic
        {
            public readonly Kart Kart;
            public readonly LanePosition At;
            public readonly float Half, Lengths, Speed, Pace;
            public float Gap => At.Ahead - Lengths;
            public bool Overlaps(float lane, float sideGap) => Mathf.Abs(At.Lane - lane) < Half - sideGap / At.Width;
            public bool Between(float from, float to) => (At.Lane - from) * (At.Lane - to) < 0f;

            public Traffic(Kart kart, LanePosition at, float half, float lengths, float speed, float pace)
            {
                Kart = kart;
                At = at;
                Half = half;
                Lengths = lengths;
                Speed = speed;
                Pace = pace;
            }
        }

        readonly AIRouteFollower line;
        readonly AIFeelers feelers;
        readonly bool seekFlatten;
        readonly float laneRate, preferredSide;
        readonly HazardCheck clearOfHazards;
        readonly List<Traffic> near = new();
        Kart kart, target;
        GameConfig cfg;
        float speed, cap, width, roadShift, hazardRange, myU, halfWidth, halfLength;
        float side, lostTime, blockedTime;
        bool shadowing;
        int targetIndex, passDirection;

        public AIPassPlanner(AIRouteFollower line, AIFeelers feelers, bool seekFlatten, float laneRate, float preferredSide,
            HazardCheck clearOfHazards)
        {
            this.line = line;
            this.feelers = feelers;
            this.seekFlatten = seekFlatten;
            this.laneRate = laneRate;
            this.preferredSide = preferredSide;
            this.clearOfHazards = clearOfHazards;
        }

        /// <summary>Speed limit for traffic in m/s, infinity when the way is free.</summary>
        public float FollowSpeed { get; private set; } = float.PositiveInfinity;

        /// <summary>On a late move, aim beside the blocker instead of steering towards a point well past it.</summary>
        public float SteerAhead { get; private set; } = float.PositiveInfinity;

        /// <summary>Small lane corrections count too while passing or aiming at a kart.</summary>
        public bool Engaged { get; private set; }

        public float Plan(Kart self, float kartSpeed, float capSpeed, float roadWidth, float shift, float range, float dt,
            GameConfig config, ref bool urgent, float u)
        {
            FollowSpeed = float.PositiveInfinity;
            SteerAhead = float.PositiveInfinity;
            Engaged = false;
            targetIndex = -1;
            near.Clear();
            if (Kart.All.Count < 2 || PassedThrough(self))
            {
                target = null;
                return u;
            }
            kart = self;
            speed = kartSpeed;
            cap = Mathf.Max(kartSpeed, capSpeed);
            width = roadWidth;
            roadShift = shift;
            hazardRange = range;
            cfg = config;
            myU = line.LaneHere(self.transform.position);
            if (halfWidth <= 0f) HalfSize(self, out halfWidth, out halfLength);
            u = GatherNear(u, ref urgent);
            if (targetIndex < 0 || !KeepPass(dt, ref u, ref urgent))
            {
                target = null;
                targetIndex = -1;
                var blocker = FindBlocker(u, out var shadow);
                if (blocker >= 0) u = StartPass(blocker, u, shadow, ref urgent);
            }
            return GiveRoom(u, ref urgent);
        }

        // A ram dodge or the final wall sweep can put us back behind a kart even after we found a passing lane.
        public void Finish(float lane)
        {
            for (var i = 0; i < near.Count; i++)
            {
                var o = near[i];
                if (o.Gap < 0f || !o.Overlaps(lane, cfg.aiPassSideGap) || !Blocks(o)) continue;
                Follow(o);
            }
            // Don't brake into a jump for a kart that slowed on landing (MHK2 Winter).
            if (float.IsPositiveInfinity(FollowSpeed)) return;
            var floor = Mathf.Min(cap, kart.NormalTopSpeed) * JumpSpeedShare;
            if (FollowSpeed < floor && line.GapWithin(Mathf.Max(JumpApproachMin, speed * JumpApproachSeconds))) FollowSpeed = floor;
        }

        // Project each nearby kart once per plan, including when both sides need several clearance checks.
        float GatherNear(float u, ref bool urgent)
        {
            var position = kart.transform.position;
            var reach = cfg.aiLookAheadRange + TrafficReach;
            var selfCrushable = CrushOnKartContact.IsCrushable(kart);
            var best = FlattenReach;
            var closing = 0f;
            var all = Kart.All;
            for (var i = 0; i < all.Count; i++)
            {
                var o = all[i];
                if (o == kart || o == null) continue;
                var p = o.transform.position;
                if ((p - position).sqrMagnitude > reach * reach || o.Eliminated || !o.isActiveAndEnabled) continue;
                if (o.Effects.Hidden || PassedThrough(o) || !Locate(o, p, reach, out var at)) continue;
                var tangent = line.Tangent(at.Ahead, 2f);
                var forward = o.transform.forward;
                var alignment = Vector3.Dot(tangent, forward);
                // Remote bodies are kinematic. Project their reported forward speed onto our road.
                var v = o.IsRemote ? o.Physics.ForwardSpeed * alignment : Vector3.Dot(o.Physics.Body.linearVelocity, tangent);
                HalfSize(o, out var w, out var l);
                var across = Mathf.Abs(tangent.z * forward.x - tangent.x * forward.z);
                var lengths = halfLength + l * Mathf.Abs(alignment) + w * across;
                if (!selfCrushable && CrushOnKartContact.IsCrushable(o))
                {
                    if (!seekFlatten || at.Ahead <= 0f || at.Ahead - lengths > best || cap - v < MinClosing) continue;
                    if (at.RoadLane < AILanes.TargetMin || at.RoadLane > AILanes.TargetMax) continue;
                    if (Mathf.Abs(at.Lane - myU) * at.Width > at.Ahead * FlattenSwerveShare) continue;
                    best = at.Ahead - lengths;
                    closing = cap - v;
                    u = at.Lane;
                    continue;
                }
                if (kart.Physics.IgnoresRacer(o.Physics)) continue;
                var half = (halfWidth + w * Mathf.Abs(alignment) + l * across + cfg.aiPassSideGap) / at.Width;
                // Start moving when the brake lights come on. Use the measured speed for actual emergency braking.
                var pace = v > 0f ? Mathf.Max(0f, v - o.Physics.BrakeAmount * cfg.aiPlanBraking * BrakePreview) : v;
                if (o == target && line.Direction == passDirection) targetIndex = near.Count;
                near.Add(new Traffic(o, at, half, lengths, v, pace));
            }
            if (closing > 0f)
            {
                Engaged = true;
                if (best < closing * UrgentSeconds) urgent = true;
            }
            return u;
        }

        // Keep progress around bends and the lap seam. Across forks project onto our road, never the kart's local Z.
        bool Locate(Kart o, Vector3 position, float reach, out LanePosition at)
        {
            if (line.TryLaneOf(o, out var lane, out var ahead))
            {
                at = default;
                if (Mathf.Abs(ahead) > reach) return false;
                at = new LanePosition(ahead, lane, lane + line.RoadShift(ahead), line.Width(ahead));
            }
            else if (!line.TryLocate(position, -reach, reach, out at)) return false;
            var road = line.Point(at.Ahead, at.Lane);
            return (position - road).sqrMagnitude <= AILanes.SameLevelHeight * AILanes.SameLevelHeight;
        }

        // A shrunk stand-in is passable so we can actually catch it, but it is still a flattening target.
        static bool PassedThrough(Kart k) => k.Physics.Intangible || k.Effects.Ghost || k.Effects.RunOverActive ||
            k.Effects.PloughActive || (k.Physics.RunOver && !(k.IsRemote && CrushOnKartContact.IsCrushable(k)));

        bool Blocks(in Traffic o)
        {
            var closing = cap - o.Pace;
            return o.Gap <= cfg.aiLookAheadRange && (o.Gap <= BlockGap || closing >= MinClosing && o.Gap <= closing * cfg.aiPassLookSeconds);
        }

        int FindBlocker(float u, out bool shadow)
        {
            var best = -1;
            var gap = float.MaxValue;
            shadow = false;
            for (var i = 0; i < near.Count; i++)
            {
                var o = near[i];
                if (o.At.Ahead <= 0f || o.Gap >= gap) continue;
                if (Mathf.Abs(o.At.Lane - u) >= o.Half && Mathf.Abs(o.At.Lane - myU) >= o.Half && !o.Between(myU, u)) continue;
                // A nose touching the tail can already overlap a little. Karts genuinely alongside get GiveRoom.
                if (o.Gap < 0f && !o.Overlaps(myU, cfg.aiPassSideGap)) continue;
                var blocks = Blocks(o);
                if (!blocks && (o.Gap > ShadowGap || cap - o.Pace <= -MinClosing)) continue;
                best = i;
                gap = o.Gap;
                shadow = !blocks;
            }
            return best;
        }

        float StartPass(int index, float u, bool shadow, ref bool urgent)
        {
            var o = near[index];
            shadowing = shadow;
            var leftFree = TrySide(o, -1f, out var left);
            var rightFree = TrySide(o, 1f, out var right);
            if (!leftFree && !rightFree)
            {
                if (!shadow) Follow(o);
                return u;
            }
            // The seeded starting lane breaks close ties. Don't let a pickup wish pull us across the blocker.
            var leftCost = Mathf.Abs(left - myU) + 0.5f * Mathf.Abs(left - u);
            var rightCost = Mathf.Abs(right - myU) + 0.5f * Mathf.Abs(right - u);
            side = !rightFree || leftFree && leftCost + preferredSide * 0.2f / width < rightCost ? -1f : 1f;
            target = o.Kart;
            targetIndex = index;
            passDirection = line.Direction;
            lostTime = blockedTime = 0f;
            Engaged = true;
            MoveOut(o, ref urgent);
            return side < 0f ? left : right;
        }

        // Hold one side until clear, even if a different kart or pickup would now win a fresh decision.
        bool KeepPass(float dt, ref float u, ref bool urgent)
        {
            var o = near[targetIndex];
            lostTime = o.Gap > BlockGap && o.Pace > cap + MinClosing ? lostTime + dt : 0f;
            if (Blocks(o)) shadowing = false;
            if (o.At.Ahead < -(o.Lengths + ReturnGap) || o.Gap > cfg.aiLookAheadRange || lostTime > LostSeconds ||
                shadowing && o.Gap > ShadowRelease) return false;
            if (TrySide(o, side, out var lane))
            {
                blockedTime = 0f;
                u = lane;
                if (o.At.Ahead > 0f) MoveOut(o, ref urgent);
            }
            else
            {
                blockedTime += dt;
                if (o.Gap > 0f || o.At.Ahead > 0f && o.Overlaps(myU, cfg.aiPassSideGap))
                {
                    if (blockedTime > AbortSeconds) return false;
                    if (!shadowing) Follow(o);
                    u = myU;
                }
                else
                {
                    // Too late to change sides. Stay beside it and drop back if the way stays blocked.
                    u = o.At.Lane + side * o.Half;
                    if (o.At.Ahead > 0f && blockedTime > AbortSeconds) FollowSpeed = Mathf.Max(0f, o.Speed - AbortDrop);
                }
            }
            Engaged = true;
            return true;
        }

        // Ask for the full side gap, but only brake when even an urgent move would leave the chassis overlapping.
        void MoveOut(in Traffic o, ref bool urgent)
        {
            var sideways = (o.Half - side * (myU - o.At.Lane)) * o.At.Width;
            if (sideways <= 0f) return;
            var rate = cfg.aiLaneChangeSpeed * laneRate;
            if ((sideways / rate + LaneLag) * (cap - o.Pace) < o.Gap && o.Pace >= o.Speed) return;
            urgent = true;
            var overlap = sideways - cfg.aiPassSideGap;
            if (overlap <= 0f) return;
            SteerAhead = o.At.Ahead;
            if (speed <= o.Speed || o.Kart.Progress.Finished) return;
            // Once the kart is already moving out, don't charge it the steering lag again every tick.
            var tangent = line.Tangent(0f, 2f);
            var velocity = kart.Physics.Body.linearVelocity;
            var outward = side * (velocity.x * tangent.z - velocity.z * tangent.x);
            var outTime = overlap / (rate * cfg.aiLaneUrgentFactor) + LaneLag * (1f - Mathf.Clamp01(outward / rate));
            var safe = o.Speed + Mathf.Max(0f, o.Gap) / outTime;
            if (speed > safe) FollowSpeed = Mathf.Max(safe, CrawlSpeed);
        }

        void Follow(in Traffic o)
        {
            if (o.Kart.Progress.Finished) return;
            var keep = FollowGap + Mathf.Max(0f, speed) * FollowHeadway;
            var ahead = Mathf.Max(0f, o.Pace);
            var v = o.Gap >= keep ? ahead + Mathf.Sqrt(2f * cfg.aiPlanBraking * (o.Gap - keep)) : ahead - (keep - o.Gap) * FollowBackOff;
            FollowSpeed = Mathf.Min(FollowSpeed, Mathf.Max(v, CrawlSpeed));
        }

        float GiveRoom(float u, ref bool urgent)
        {
            for (var i = 0; i < near.Count; i++)
            {
                var o = near[i];
                if (i == targetIndex || Mathf.Abs(o.At.Ahead) > o.Lengths + AlongsideMargin) continue;
                if (o.At.Ahead > 0f && o.Overlaps(myU, cfg.aiPassSideGap)) continue;
                var limit = o.At.Lane <= myU ? o.At.Lane + o.Half : o.At.Lane - o.Half;
                if (o.At.Lane <= myU ? u >= limit : u <= limit) continue;
                u = limit;
                Engaged = true;
                if (o.Overlaps(myU, cfg.aiPassSideGap)) urgent = true;
            }
            return u;
        }

        // A kart or obstacle just beside the blocker needn't rule out the whole side of a wide road.
        bool TrySide(in Traffic o, float sign, out float lane)
        {
            var left = AILanes.DriveMin - roadShift;
            var right = AILanes.DriveMax - roadShift;
            if (sign < 0f) right = Mathf.Min(right, o.At.Lane - o.Half);
            else left = Mathf.Max(left, o.At.Lane + o.Half);
            lane = default;
            if (left > right) return false;
            var closing = Mathf.Max(cap - o.Pace, shadowing ? ShadowClosing : MinClosing);
            var passTime = (o.At.Ahead + o.Lengths + ReturnGap) / closing;
            var need = Mathf.Max(o.At.Ahead + o.Lengths + PassClearMargin, speed * passTime);
            var reach = Mathf.Min(feelers.Range, need);
            var margin = shadowing ? ShadowEdgeMargin : 0f;
            // A bend can move the racing line across the road. Intersect the drivable bands before trying lanes.
            if (!FitRoad(0f, margin, ref left, ref right) || !FitRoad(Mathf.Max(0f, o.At.Ahead), margin, ref left, ref right) ||
                !FitRoad(reach * 0.5f, margin, ref left, ref right) || !FitRoad(reach, margin, ref left, ref right)) return false;
            lane = sign < 0f ? right : left;
            var limit = sign < 0f ? left : right;
            var step = Mathf.Max(halfWidth / width, 0.1f);
            while (true)
            {
                if (feelers.FreeAhead(lane) >= reach - 0.01f && ClearTraffic(lane, o.Kart, passTime) &&
                    clearOfHazards(kart, speed, hazardRange, roadShift, lane)) return true;
                if (lane == limit) return false;
                lane = Mathf.MoveTowards(lane, limit, step);
            }
        }

        bool FitRoad(float ahead, float edgeMargin, ref float left, ref float right)
        {
            line.RoadEdges(ahead, out var min, out var max);
            var w = (halfWidth + edgeMargin) / line.Width(ahead);
            left = Mathf.Max(left, min + w);
            right = Mathf.Min(right, max - w);
            return left <= right;
        }

        bool ClearTraffic(float lane, Kart passing, float passTime)
        {
            var changeTime = Mathf.Abs(lane - myU) * width / (cfg.aiLaneChangeSpeed * laneRate) + LaneLag;
            for (var i = 0; i < near.Count; i++)
            {
                var o = near[i];
                if (o.Kart == passing) continue;
                var beside = Mathf.Abs(o.At.Lane - lane) < o.Half;
                var crossing = o.Between(myU, lane) && !o.Overlaps(myU, cfg.aiPassSideGap);
                if (!beside && !crossing) continue;
                if (o.At.Ahead < -o.Lengths)
                {
                    if ((o.Speed - speed) * changeTime > -o.At.Ahead - o.Lengths) return false;
                    continue;
                }
                var time = beside ? Mathf.Min(passTime, cfg.aiPassLookSeconds) : changeTime;
                if (o.Gap < Mathf.Max(BlockGap, (cap - o.Pace) * time)) return false;
            }
            return true;
        }

        static void HalfSize(Kart k, out float w, out float l)
        {
            var box = k.Physics.Chassis;
            if (box == null)
            {
                w = DefaultHalfWidth;
                l = DefaultHalfLength;
                return;
            }
            var scale = box.transform.lossyScale;
            w = box.size.x * 0.5f * Mathf.Abs(scale.x);
            l = box.size.z * 0.5f * Mathf.Abs(scale.z);
        }
    }
}
