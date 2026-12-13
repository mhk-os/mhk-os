using MHK.Core;
using MHK.Karts;
using MHK.Powerups;
using MHK.Race;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>
    /// Lane choice of a computer driver: the MHK2 centre band with its wobble, item boxes (a character special box
    /// preferred), a lined-up shot, speed pads, a missile yield, berths around melee holders, kart traffic
    /// (<see cref="AIPassPlanner"/>: passing, or flattening a shrunk kart), a dodge out of a rammer's way
    /// (<see cref="AIRamThreat"/>), planted traps, track hazards coming along the road (<see cref="TrackHazard.aiAvoids"/>)
    /// and finally a lane free of walls and props.
    /// </summary>
    internal sealed class AILanePlanner
    {
        const float WobbleRate = 0.2f, WobbleAmplitude = 0.3f;
        const float LookBase = 8f, LookPerSpeed = 1.5f, MinRoadWidth = 2f;
        const float SlowLaneChange = 0.8f, FastLaneChange = 1.2f, LaneToleranceShare = 0.1f;
        const float YieldLeftLane = 0.8f, YieldRightLane = 0.2f;
        const float PickupReachShare = 0.7f, PickupDistanceCost = 0.2f;
        // A box with the character's special costs this share of a normal one: preferred when about as easy to reach.
        const float SpecialShare = 0.5f;
        const float PadLaneReach = 3.5f, MinPadAlignment = 0.7f, PadTangentSmoothing = 4f;
        const float HazardMargin = 0.6f;
        // Seconds of closing in on a track hazard the drivers look ahead for it, from the least to the most precise.
        const float MinHazardWarning = 0.8f, MaxHazardWarning = 1.6f;
        // The berth they give a track hazard, which still counts that far behind them so they stay clear as it passes.
        const float TrackHazardMargin = 1.4f, TrackHazardBeside = 5f;
        // A track hazard faster than this (m/s) within 60 degrees of the kart's heading or its reverse runs along the road.
        const float MinAlongSpeed = 1f, AlongShare = 0.5f;
        const float MeleeEdge = 0.15f, MeleeLead = 1.2f, MaxMeleeLead = 20f;

        readonly DifficultySettings difficulty;
        readonly AIBlackboard board;
        readonly AIRouteFollower line;
        readonly AIFeelers feelers;
        readonly AIRamThreat rams;
        readonly AIPassPlanner traffic;
        readonly int rollSeed;
        readonly float noiseSeed;
        readonly float laneRate;
        float time;
        // The last plan's lane wish, the road width it was planned for and whether it was urgent.
        float wish, wishWidth = MinRoadWidth;
        bool wishUrgent;

        public AILanePlanner(DifficultySettings difficulty, AIBlackboard board, AIRouteFollower line, AIFeelers feelers, AIRamThreat rams,
            int rollSeed, float noiseSeed, float laneU)
        {
            this.difficulty = difficulty;
            this.board = board;
            this.line = line;
            this.feelers = feelers;
            this.rams = rams;
            // Rolled once per driver and race (the roll seed is new every race).
            var seekFlatten = AIRolls.Roll01(rollSeed ^ AIRolls.FlattenSalt, 0) < difficulty.aiFlattenSeekChance;
            laneRate = Mathf.Lerp(SlowLaneChange, FastLaneChange, difficulty.aiPrecision);
            traffic = new AIPassPlanner(line, feelers, seekFlatten, laneRate, laneU < AILanes.Centre ? -1f : 1f, ClearOfHazards);
            this.rollSeed = rollSeed;
            this.noiseSeed = noiseSeed;
            Lane = wish = laneU;
        }

        /// <summary>Planned lane (relative to the racing line, 0.5 = on it) the steering follows.</summary>
        public float Lane { get; private set; }

        /// <summary>Half width (m) of the kart's chassis, set once its collider is known.</summary>
        public float KartHalfWidth { get; set; }

        /// <summary>Speed (m/s) that keeps the kart behind a kart ahead it cannot pass, infinity when the way is free.</summary>
        public float FollowSpeed => traffic.FollowSpeed;
        public float SteerAhead => traffic.SteerAhead;

        /// <summary>Advances the clock of the lane wobble by one physics step.</summary>
        public void Advance(float dt) => time += dt;

        /// <summary>
        /// Picks the lane wish in priority order, with traps last because bumping a kart beats driving onto a mine. Then it
        /// takes the freest lane the feelers found. <see cref="Glide"/> moves the lane towards it. <paramref name="roadShift"/> converts
        /// lanes to road lanes, <paramref name="capSpeed"/> is the speed the kart would drive at without traffic and
        /// <paramref name="dt"/> the time since the last plan. Returns the distance to the first wall or solid body in the
        /// chosen lane (<see cref="AIFeelers.Range"/> when none).
        /// </summary>
        public float Plan(Kart kart, float speed, float capSpeed, float dt, float roadShift, GameConfig cfg)
        {
            var width = Mathf.Max(MinRoadWidth, line.Width(0f));
            var range = Mathf.Min(cfg.aiLookAheadRange, LookBase + Mathf.Abs(speed) * LookPerSpeed);
            var urgent = false;
            var desired = Wish(kart, range, roadShift, capSpeed);
            if (difficulty.aiAvoidHammerChance > 0f) desired = AvoidMelee(kart, speed, width, roadShift, desired);
            desired = traffic.Plan(kart, speed, capSpeed, width, roadShift, range, dt, cfg, ref urgent, desired);
            desired = AvoidRam(width, roadShift, desired, ref urgent);
            desired = DodgeHazards(kart, speed, range, roadShift, desired, ref urgent);
            desired = feelers.ChooseLane(Mathf.Clamp(desired, AILanes.DriveMin - roadShift, AILanes.DriveMax - roadShift), width, out var clear,
                out var obstructed);
            traffic.Finish(desired);
            wish = desired;
            wishWidth = width;
            wishUrgent = urgent || obstructed;
            return clear;
        }

        // Reject a passing side that this driver would immediately dodge out of. The same per-object rolls apply.
        bool ClearOfHazards(Kart kart, float speed, float range, float roadShift, float lane)
        {
            var dodge = false;
            DodgeHazards(kart, speed, range, roadShift, lane, ref dodge);
            return !dodge;
        }

        float DodgeHazards(Kart kart, float speed, float range, float roadShift, float lane, ref bool urgent)
        {
            lane = AvoidHazards(kart, range, lane, ref urgent);
            return AvoidTrackHazards(kart, speed, range, roadShift, lane, ref urgent);
        }

        /// <summary>Moves the lane one physics step of <paramref name="dt"/> towards the last <see cref="Plan"/>'s wish.</summary>
        public void Glide(float dt, GameConfig cfg) => Glide(wish, wishWidth, wishUrgent, traffic.Engaged, dt, cfg);

        // Speed pads only while nothing ahead needs braking (capSpeed at top speed): a boost into a bend is braked away
        // or carries the kart into the wall.
        float Wish(Kart kart, float range, float roadShift, float capSpeed)
        {
            var wobble = (Mathf.PerlinNoise(noiseSeed, time * WobbleRate) - 0.5f) * WobbleAmplitude * (1f - difficulty.aiPrecision);
            var desired = AILanes.Centre + wobble;
            if (WantsItem(kart) && FindPickup(kart, range, out var pickLane)) desired = pickLane;
            else if (board.aimRequested && line.Route == null) desired = line.FollowedRoadLane(board.aimLaneU) - roadShift;
            else if (capSpeed >= kart.NormalTopSpeed)
            {
                if (FindSpeedPad(kart, range, desired, out var padLane)) desired = padLane;
                else desired = SeekWake(kart, range, desired);
            }
            if (board.yieldRequested && board.yieldTo != null)
                desired = (kart.transform.InverseTransformPoint(board.yieldTo.transform.position).x < 0f ? YieldLeftLane : YieldRightLane) - roadShift;
            return desired;
        }

        // Even a perfect driver still passes a blocker, dodges traps and yields to threats.
        float SeekWake(Kart kart, float range, float desired)
        {
            var leader = kart.Slipstream.Aim;
            if (leader == null || leader.Physics.BrakeAmount > 0f || leader.Physics.ForwardSpeed <= 0f
                || kart.Physics.ForwardSpeed - leader.Physics.ForwardSpeed >= AIPassPlanner.MinClosing
                || !line.TryLocate(leader.transform.position, range, out var at)
                || at.RoadLane < AILanes.TargetMin || at.RoadLane > AILanes.TargetMax) return desired;
            var skill = Mathf.Clamp01(difficulty.aiPrecision * Mathf.InverseLerp(60f, 125f, difficulty.topSpeedKmh));
            if (Mathf.Abs(at.Lane - Lane) * at.Width > Mathf.Lerp(1.5f, 4f, skill)) return desired;
            return Mathf.Lerp(desired, at.Lane, Mathf.Lerp(0.35f, 1f, skill));
        }

        // Small lane wishes are ignored (not when keeping clear of a kart) and lane changes glide, so frame-to-frame lane
        // picks don't make the kart weave. On a narrow road the tolerance shrinks with its width: there a small offset
        // already costs the racing line.
        void Glide(float desired, float width, bool urgent, bool exact, float dt, GameConfig cfg)
        {
            if (!urgent && !exact && Mathf.Abs(desired - Lane) * width < Mathf.Min(cfg.aiLaneTolerance, LaneToleranceShare * width)) desired = Lane;
            var rate = cfg.aiLaneChangeSpeed / width * laneRate * (urgent ? cfg.aiLaneUrgentFactor : 1f);
            Lane = Mathf.MoveTowards(Lane, desired, dt * rate);
        }

        static bool WantsItem(Kart kart)
        {
            var inv = kart.Inventory;
            return inv != null && inv.CanReceive && !inv.Rolling && PowerupRoller.ItemsEnabled;
        }

        // Empty karts seek normal boxes; a held ordinary item can still be upgraded at a character-special box when
        // pickups may replace it. Both use the same reachability, lane steering and obstacle avoidance below.
        bool FindPickup(Kart kart, float range, out float lane)
        {
            lane = Lane;
            var best = float.MaxValue;
            var pos = kart.transform.position;
            var held = kart.Inventory.Held;
            var boxes = ItemBox.Active;
            for (var i = 0; i < boxes.Count; i++)
            {
                var box = boxes[i];
                if (!box.Available || !box.GivesPowerups()) continue;
                var special = box.GivesSpecial(kart);
                if (held != null && (!special || string.Equals(held.Id, kart.Character.specialPowerup.Id,
                        System.StringComparison.OrdinalIgnoreCase))) continue;
                ConsiderPickup(box.transform.position, pos, range, special ? SpecialShare : 1f, ref best, ref lane);
            }
            var hazards = PlantedHazards.All;
            for (var i = 0; held == null && i < hazards.Count; i++)
            {
                var h = hazards[i];
                if (h.LooksLikeItemBox && h.DangerRadius > 0f && !SeesThrough(h)) ConsiderPickup(h.Position, pos, range, 1f, ref best, ref lane);
            }
            return best < float.MaxValue;
        }

        // costShare scales the cost of reaching the box (below 1: a preferred box).
        void ConsiderPickup(Vector3 p, Vector3 kartPos, float range, float costShare, ref float best, ref float lane)
        {
            if ((p - kartPos).sqrMagnitude > range * range) return;
            if (!line.TryLocate(p, range, out var at) || at.RoadLane < AILanes.TargetMin || at.RoadLane > AILanes.TargetMax) return;
            var swerve = Mathf.Abs(at.Lane - Lane) * at.Width;
            if (swerve > at.Ahead * PickupReachShare) return;
            var cost = (swerve + at.Ahead * PickupDistanceCost) * costShare;
            if (cost >= best) return;
            best = cost;
            lane = at.Lane;
        }

        bool SeesThrough(IPlantedHazard fake) => AIRolls.Once(rollSeed ^ AIRolls.FakeSalt, fake) < difficulty.aiAvoidFakeBoxChance;

        // Nearest speed pad ahead along the road, close to the planned lane, that the driver notices (its precision, per pad and lap).
        bool FindSpeedPad(Kart kart, float range, float desired, out float lane)
        {
            lane = desired;
            var pads = TrackZone.SpeedPads;
            var nearest = float.MaxValue;
            var pos = kart.transform.position;
            for (var i = 0; i < pads.Count; i++)
            {
                var pad = pads[i];
                var p = pad.transform.position;
                if ((p - pos).sqrMagnitude > range * range) continue;
                if (AIRolls.PerLap(rollSeed ^ AIRolls.PadSalt, pad, kart.Progress.Lap) >= difficulty.aiPrecision) continue;
                if (!line.TryLocate(p, range, out var at) || at.Ahead >= nearest) continue;
                if (at.RoadLane < AILanes.TargetMin || at.RoadLane > AILanes.TargetMax || Mathf.Abs(at.Lane - desired) * at.Width > PadLaneReach) continue;
                if (Vector3.Dot(pad.transform.forward, line.Tangent(at.Ahead, PadTangentSmoothing)) < MinPadAlignment) continue;
                nearest = at.Ahead;
                lane = at.Lane;
            }
            return nearest < float.MaxValue;
        }

        float AvoidHazards(Kart kart, float range, float u, ref bool urgent)
        {
            var hazards = PlantedHazards.All;
            var pos = kart.transform.position;
            for (var i = 0; i < hazards.Count; i++)
            {
                var h = hazards[i];
                var radius = h.DangerRadius;
                if (radius <= 0f) continue;
                var p = h.Position;
                if ((p - pos).sqrMagnitude > range * range) continue;
                var avoid = h.LooksLikeItemBox ? SeesThrough(h) : AIRolls.Once(rollSeed ^ AIRolls.TrapSalt, h) < difficulty.aiAvoidTrapChance;
                if (!avoid || !line.TryLocate(p, range, out var at)) continue;
                var half = (radius + KartHalfWidth + HazardMargin) / at.Width;
                if (Mathf.Abs(u - at.Lane) >= half) continue;
                u = DodgeLane(u, at.Lane, half, at.RoadLane - at.Lane);
                urgent = true;
            }
            return u;
        }

        // Every driver steers out of the lane of a track hazard ahead, seen as far as the kart and the hazard close in on
        // each other within the driver's warning time (a train coming the other way is seen from much further). One that
        // runs along the road, such as a train on a railroad, is passed at the road's edge on the kart's side of it (the
        // other edge when that side is too narrow), so a kart off its lane still clears it. The side compares road lanes,
        // as the racing line swings across the road between the kart and the hazard in a bend. For a crossing hazard,
        // aim past the lane it will occupy when the kart gets there.
        float AvoidTrackHazards(Kart kart, float speed, float range, float roadShift, float u, ref bool urgent)
        {
            var hazards = TrackHazard.Avoided;
            if (hazards.Count == 0) return u;
            var pos = kart.transform.position;
            var forward = kart.transform.forward;
            var warning = Mathf.Lerp(MinHazardWarning, MaxHazardWarning, difficulty.aiPrecision);
            for (var i = 0; i < hazards.Count; i++)
            {
                var h = hazards[i];
                var p = h.Position;
                var velocity = h.Velocity;
                var reach = range + Mathf.Max(0f, speed - Vector3.Dot(velocity, forward)) * warning;
                if ((p - pos).sqrMagnitude > reach * reach || !line.TryLocate(p, -TrackHazardBeside, reach, out var at)) continue;
                var half = (h.HalfWidth + KartHalfWidth + TrackHazardMargin) / at.Width;
                var shift = at.RoadLane - at.Lane;
                var along = velocity.sqrMagnitude > MinAlongSpeed * MinAlongSpeed &&
                            Mathf.Abs(Vector3.Dot(velocity.normalized, forward)) > AlongShare;
                if (along && at.RoadLane > -2f * half && at.RoadLane < 1f + 2f * half)
                {
                    var right = AILanes.DriveMax - shift;
                    var left = AILanes.DriveMin - shift;
                    var roomRight = right - at.Lane >= half;
                    var roomLeft = at.Lane - left >= half;
                    if (roomRight || roomLeft)
                    {
                        u = (Lane + roadShift >= at.RoadLane ? roomRight : !roomLeft) ? right : left;
                        urgent = true;
                        continue;
                    }
                }
                var lane = at.Lane;
                if (!along && h.kind == HazardKind.Touch && at.Ahead > 0f && speed > MinAlongSpeed)
                {
                    var tangent = line.Tangent(at.Ahead, PadTangentSmoothing);
                    var lateral = velocity.x * tangent.z - velocity.z * tangent.x;
                    if (Mathf.Abs(lateral) > MinAlongSpeed)
                    {
                        var closing = speed - Vector3.Dot(velocity, tangent);
                        if (at.Ahead > closing * warning) continue;
                        lane += lateral * (at.Ahead / closing) / at.Width;
                    }
                }
                if (Mathf.Abs(u - lane) >= half) continue;
                u = DodgeLane(u, lane, half, shift);
                urgent = true;
            }
            return u;
        }

        static float DodgeLane(float u, float hazardLane, float half, float shift)
        {
            var right = hazardLane + half;
            var left = hazardLane - half;
            if (u >= hazardLane) return right + shift <= AILanes.DodgeMax ? right : left;
            return left + shift >= AILanes.DodgeMin ? left : right;
        }

        // Keeps the item's reach plus the kart's half width sideways from opponents holding a melee item, a plain lane
        // preference that kart, trap and wall avoidance override.
        float AvoidMelee(Kart kart, float speed, float width, float roadShift, float u)
        {
            var all = Kart.All;
            for (var i = 0; i < all.Count; i++)
            {
                var other = all[i];
                if (!IsMeleeThreat(kart, other, speed, out var reach, out var local)) continue;
                var otherU = Lane + local.x / width + roadShift;
                var half = (reach + KartHalfWidth) / width;
                var r = u + roadShift;
                if (Mathf.Abs(r - otherU) >= half) continue;
                u = BerthLane(r, otherU, half) - roadShift;
            }
            return u;
        }

        bool IsMeleeThreat(Kart kart, Kart other, float speed, out float reach, out Vector3 local)
        {
            reach = 0f;
            local = default;
            if (other == kart || other.Eliminated || other.Effects.HasRespawnPending) return false;
            var inv = other.Inventory;
            if (inv == null || !inv.HasItem || inv.Charges <= 0) return false;
            var item = AIItemProfile.Of(inv.Held);
            if (item.Kind != AIItemKind.Melee || item.Reach <= 0f) return false;
            reach = item.Reach;
            var tf = kart.transform;
            local = tf.InverseTransformPoint(other.transform.position);
            if (local.z < -reach || Mathf.Abs(local.y) > AILanes.SameLevelHeight) return false;
            var closing = Mathf.Max(0f, speed - Vector3.Dot(other.Physics.Body.linearVelocity, tf.forward));
            if (local.z > reach + Mathf.Min(closing * MeleeLead, MaxMeleeLead)) return false;
            return AIRolls.PerLap(rollSeed ^ AIRolls.MeleeSalt, other, kart.Progress.Lap) < difficulty.aiAvoidHammerChance;
        }

        // Out of the way of the opponent about to ram the kart (AIRamThreat), urgently: the danger distance beside where it
        // would meet the kart, on the kart's side of it. Overrides passing, not trap and wall avoidance.
        float AvoidRam(float width, float roadShift, float u, ref bool urgent)
        {
            if (rams.Rammer == null) return u;
            var otherU = Lane + rams.Side / width + roadShift;
            var half = rams.Danger / width;
            var r = u + roadShift;
            if (Mathf.Abs(r - otherU) >= half) return u;
            urgent = true;
            return BerthLane(r, otherU, half) - roadShift;
        }

        // Road lane beside a melee holder or a rammer: the side it is on unless that runs out of road, else as far out as
        // the road allows.
        static float BerthLane(float r, float otherU, float half)
        {
            var right = otherU + half;
            var left = otherU - half;
            if (r >= otherU)
            {
                if (right <= 1f - MeleeEdge) return right;
                if (left >= MeleeEdge) return left;
                return 1f - otherU >= otherU ? 1f - MeleeEdge : MeleeEdge;
            }
            if (left >= MeleeEdge) return left;
            if (right <= 1f - MeleeEdge) return right;
            return otherU >= 1f - otherU ? MeleeEdge : 1f - MeleeEdge;
        }
    }
}
