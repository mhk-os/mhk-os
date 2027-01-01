using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Powerups;
using MHK.Race;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>What a computer driver does in a battle.</summary>
    internal enum BattleMode : byte
    {
        /// <summary>Drives the circuit like a race.</summary>
        Race,
        /// <summary>Turns around on the circuit.</summary>
        Turn,
        /// <summary>Chases an opponent to use its item.</summary>
        Hunt,
        /// <summary>Drives between item boxes and open spots in an arena.</summary>
        Roam,
    }

    /// <summary>Decides what a computer driver does in a battle and where it goes.</summary>
    internal sealed class AIBattlePlanner
    {
        const float DecisionSpread = 0.2f;
        const int ReverseKey = 0x52455653;
        /// <summary>Must match the turn angles of <see cref="AIBattleNavigator"/>.</summary>
        const float TurnEnterAngle = 110f, TurnLeaveAngle = 50f;
        const float DeadEndInterval = 0.1f, DeadEndMin = 12f, DeadEndMargin = 8f;
        const float BehindCost = 25f, HuntedCost = 15f, KeepTargetBonus = 10f, AimTargetBonus = 8f, WoundedBonus = 20f;
        const float LevelHeight = 4f;
        const float MaxLeadSeconds = 1.5f, MinLeadSpeed = 5f;
        const float ProgressStep = 3f, GiveUpSeconds = 4f, IgnoreSeconds = 8f;
        const float TurnCostPerDegree = 0.12f, ContestMargin = 4f, ContestCost = 20f, KeepShare = 0.8f;
        const float RoamCone = 60f, ArriveDistance = 5f, RoamSpeed = 8f, MinRoamSeconds = 4f, MinMoveSpeed = 2f;
        const int RoamTries = 6;
        const float SpecialShare = 0.7f;
        const int EndgameKarts = 3;

        readonly BattleAiSettings skill;
        readonly System.Random rng;
        readonly AIBlackboard board;
        readonly bool arena;
        readonly float reverseAt;
        readonly AIBattleArea.Hints roamHints = new();
        float decideTimer, deadEndTimer, loseTimer, kartIgnoreTimer, boxIgnoreTimer, roamTimer, closest, stallTimer;
        float lastClock = -1f;
        bool started, reversed, turnBack, targetVisible, endgame;
        TrackZone lastPad;
        ItemBox box, ignoredBox;
        Kart ignoredKart;
        Object pursued;
        Vector3 roamPoint;

        public AIBattlePlanner(BattleAiSettings skill, AIBlackboard board, bool arena, int seed)
        {
            this.skill = skill;
            this.board = board;
            this.arena = arena;
            rng = new System.Random(seed);
            reverseAt = Mathf.Lerp(Mathf.Min(skill.reverseMinSeconds, skill.reverseMaxSeconds),
                Mathf.Max(skill.reverseMinSeconds, skill.reverseMaxSeconds), AIRolls.Roll01(seed, ReverseKey));
        }

        public BattleMode Mode { get; private set; }
        /// <summary>1 along the track's direction, -1 against it.</summary>
        public int Direction { get; private set; } = 1;
        /// <summary>Only valid while hunting or roaming.</summary>
        public Vector3 Point { get; private set; }
        /// <summary>Null unless hunting.</summary>
        public Kart Target => Mode == BattleMode.Hunt ? opponent : null;
        /// <summary>Null unless roaming to a box.</summary>
        public ItemBox Box => Mode == BattleMode.Roam ? box : null;

        Kart opponent;

        public void Tick(Kart kart, TrackRuntime track, AIRouteFollower line, float leash, GameConfig cfg, float dt)
        {
            var clock = kart.Progress.RaceClock;
            if (!started || clock < lastClock) Restart(kart, track);
            lastClock = clock;
            decideTimer -= dt;
            deadEndTimer -= dt;
            kartIgnoreTimer -= dt;
            boxIgnoreTimer -= dt;
            roamTimer -= dt;
            var armed = Armed(kart);
            WatchEndgame();
            if (Mode == BattleMode.Hunt && !KeepHunting(kart, armed, dt)) EndHunt(kart, track);
            WatchReverse(kart, clock);
            FollowSpeedPad(kart);
            if (!arena) WatchDirection(kart, track, line, cfg);
            if (decideTimer <= 0f || RoamGoalGone(kart))
            {
                decideTimer = skill.decisionInterval * rng.Range(1f - DecisionSpread, 1f + DecisionSpread);
                Decide(kart, track, armed, leash, cfg);
            }
            Point = Mode switch
            {
                BattleMode.Hunt => Lead(kart, opponent),
                BattleMode.Roam => box != null ? box.transform.position : roamPoint,
                _ => kart.transform.position,
            };
        }

        void Restart(Kart kart, TrackRuntime track)
        {
            started = true;
            reversed = turnBack = endgame = false;
            lastPad = null;
            opponent = null;
            box = null;
            pursued = null;
            decideTimer = roamTimer = deadEndTimer = loseTimer = 0f;
            Mode = arena ? BattleMode.Roam : BattleMode.Race;
            Direction = arena ? 1 : FacingSign(kart, track);
        }

        void WatchReverse(Kart kart, float clock)
        {
            if (reversed || clock < reverseAt || Mode is BattleMode.Hunt or BattleMode.Turn) return;
            reversed = true;
            if (arena)
            {
                turnBack = true;
                box = null;
                roamTimer = decideTimer = 0f;
                return;
            }
            Direction = -Direction;
            Mode = BattleMode.Turn;
        }

        void WatchEndgame()
        {
            if (endgame || AIKartQueries.CountRacing() >= EndgameKarts) return;
            endgame = true;
            decideTimer = 0f;
        }

        void FollowSpeedPad(Kart kart)
        {
            var pad = SpeedPadAt(kart.transform.position);
            var entered = pad != null && pad != lastPad;
            lastPad = pad;
            if (!entered || Mode == BattleMode.Hunt || !arena) return;
            if (box == null) roamTimer = 0f;
        }

        static TrackZone SpeedPadAt(Vector3 position)
        {
            var pads = TrackZone.SpeedPads;
            for (var i = 0; i < pads.Count; i++)
                if (pads[i].Contains(position))
                    return pads[i];
            return null;
        }

        void WatchDirection(Kart kart, TrackRuntime track, AIRouteFollower line, GameConfig cfg)
        {
            if (Mode == BattleMode.Hunt) return;
            var angle = Vector3.Angle(Flat(kart.transform.forward), Flat(LineTangent(kart, track)) * Direction);
            if (Mode == BattleMode.Turn)
            {
                if (angle < TurnLeaveAngle) Mode = BattleMode.Race;
                return;
            }
            if (angle > TurnEnterAngle)
            {
                Mode = BattleMode.Turn;
                return;
            }
            if (deadEndTimer > 0f || line.Direction != Direction) return;
            deadEndTimer = DeadEndInterval;
            var speed = Mathf.Max(0f, kart.Physics.ForwardSpeed);
            var range = Mathf.Max(DeadEndMin, speed * speed / (2f * Mathf.Max(1f, cfg.aiPlanBraking)) + DeadEndMargin);
            if (!line.DeadEndWithin(range)) return;
            Direction = -Direction;
            Mode = BattleMode.Turn;
        }

        void Decide(Kart kart, TrackRuntime track, bool armed, float leash, GameConfig cfg)
        {
            if (Mode != BattleMode.Turn && TryHunt(kart, armed, cfg)) return;
            if (arena) Roam(kart, track, leash, cfg);
        }

        /// <summary>Traps and digs don't count.</summary>
        static bool Armed(Kart kart)
        {
            var inv = kart.Inventory;
            return inv != null && inv.HasItem && inv.Charges > 0 && Attacks(inv.Held);
        }

        static bool Attacks(PowerupDefinition def)
        {
            var item = AIItemProfile.Of(def);
            return item.Kind switch
            {
                AIItemKind.Trap or AIItemKind.Dig => false,
                AIItemKind.Self => item.Rams,
                AIItemKind.Unknown => def.aiUsage == PowerupAiUsage.OffensiveForward,
                _ => true,
            };
        }

        bool TryHunt(Kart kart, bool armed, GameConfig cfg)
        {
            if (!armed) return false;
            Kart best = null;
            var bestCost = float.PositiveInfinity;
            var pos = kart.transform.position;
            var forward = Flat(kart.transform.forward);
            var range = endgame ? float.PositiveInfinity : skill.huntRange;
            if (range <= 0f) return false;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var o = karts[i];
                if (!AIKartQueries.IsOpponent(kart, o) || o.Effects.IsProtected || Ignored(o)) continue;
                var to = o.transform.position - pos;
                if (!endgame && Mathf.Abs(to.y) > LevelHeight) continue;
                var flat = Flat(to);
                var distance = flat.magnitude;
                if (distance > range) continue;
                var behind = Vector3.Dot(flat, forward) < 0f;
                var cost = distance + (behind ? BehindCost : 0f) + HuntedCost * Hunters(kart, o)
                    - skill.aggression * WoundedBonus * (1f - o.Health / (float)Mathf.Max(1, cfg.maxHealth))
                    - (o == board.aimTarget ? AimTargetBonus : 0f) - (o == opponent && Mode == BattleMode.Hunt ? KeepTargetBonus : 0f);
                if (cost >= bestCost || (!endgame && !AIKartQueries.LineOfSight(kart, o))) continue;
                best = o;
                bestCost = cost;
            }
            if (best == null)
            {
                if (Mode == BattleMode.Hunt) targetVisible = opponent != null && AIKartQueries.LineOfSight(kart, opponent);
                return Mode == BattleMode.Hunt;
            }
            if (Mode != BattleMode.Hunt || best != opponent) loseTimer = 0f;
            opponent = best;
            targetVisible = true;
            Mode = BattleMode.Hunt;
            box = null;
            return true;
        }

        bool KeepHunting(Kart kart, bool armed, float dt)
        {
            var o = opponent;
            if (!armed || o == null || !AIKartQueries.IsOpponent(kart, o) || o.Effects.IsProtected || Ignored(o)) return false;
            if (endgame) return true;
            var distance = Flat(o.transform.position - kart.transform.position).magnitude;
            var lost = distance > skill.huntRange * skill.huntLeaveShare || !targetVisible;
            loseTimer = lost ? loseTimer + dt : 0f;
            return loseTimer < skill.huntLoseSeconds;
        }

        void EndHunt(Kart kart, TrackRuntime track)
        {
            opponent = null;
            pursued = null;
            Mode = arena ? BattleMode.Roam : BattleMode.Race;
            if (!arena) Direction = FacingSign(kart, track);
            roamTimer = decideTimer = 0f;
        }

        /// <summary>
        /// Gives up the target or box for a while when the kart gets no closer. <paramref name="way"/> is the distance
        /// left in metres.
        /// </summary>
        public void WatchProgress(float way, bool alongLine, float dt)
        {
            Object goal = Mode == BattleMode.Hunt ? opponent : Mode == BattleMode.Roam ? box : null;
            if (goal != pursued || way < closest - ProgressStep)
            {
                pursued = goal;
                closest = way;
                stallTimer = 0f;
                return;
            }
            stallTimer += dt;
            if (goal == null || stallTimer < GiveUpSeconds) return;
            if (goal == box)
            {
                ignoredBox = box;
                boxIgnoreTimer = IgnoreSeconds;
                box = null;
            }
            else Ignore(opponent, IgnoreSeconds);
            pursued = null;
            decideTimer = 0f;
        }

        void Ignore(Kart o, float seconds)
        {
            ignoredKart = o;
            kartIgnoreTimer = seconds;
        }

        bool Ignored(Kart o) => o == ignoredKart && kartIgnoreTimer > 0f;

        bool RoamGoalGone(Kart kart) => Mode == BattleMode.Roam &&
            (box != null ? !box.Available || !box.isActiveAndEnabled : roamTimer <= 0f || Flat(roamPoint - kart.transform.position).magnitude < ArriveDistance);

        void Roam(Kart kart, TrackRuntime track, float leash, GameConfig cfg)
        {
            var inv = kart.Inventory;
            if (inv != null && inv.Held == null && !inv.Rolling && PowerupRoller.ItemsEnabled && TryBox(kart))
            {
                turnBack = false;
                return;
            }
            box = null;
            if (!turnBack && roamTimer > 0f && Flat(roamPoint - kart.transform.position).magnitude >= ArriveDistance) return;
            PickSpot(kart, track, leash, cfg);
            turnBack = false;
        }

        bool TryBox(Kart kart)
        {
            ItemBox best = null;
            var bestCost = float.PositiveInfinity;
            var pos = kart.transform.position;
            var forward = Flat(kart.transform.forward);
            var boxes = ItemBox.Active;
            for (var i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i];
                if (!b.Available || (b == ignoredBox && boxIgnoreTimer > 0f) || (b != box && Claimed(kart, b))) continue;
                if (!AIBattleBoxes.Reachable(b)) continue;
                var to = Flat(b.transform.position - pos);
                if (turnBack && Vector3.Dot(to, forward) > 0f) continue;
                var cost = to.magnitude + Vector3.Angle(forward, to) * TurnCostPerDegree + Contest(kart, b);
                if (b == box) cost *= KeepShare;
                if (b.GivesSpecial(kart)) cost *= SpecialShare;
                if (cost >= bestCost) continue;
                best = b;
                bestCost = cost;
            }
            box = best;
            return best != null;
        }

        static bool Claimed(Kart kart, ItemBox b)
        {
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
                if (karts[i] != kart && !karts[i].Eliminated && karts[i].Driver is AIKartDriver d && d.BattleBox == b)
                    return true;
            return false;
        }

        static float Contest(Kart kart, ItemBox b)
        {
            var p = b.transform.position;
            var mine = (p - kart.transform.position).sqrMagnitude;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var o = karts[i];
                if (!AIKartQueries.IsOpponent(kart, o) || o.Inventory.Held != null) continue;
                var theirs = Mathf.Sqrt((p - o.transform.position).sqrMagnitude) + ContestMargin;
                if (theirs * theirs < mine) return ContestCost;
            }
            return 0f;
        }

        void PickSpot(Kart kart, TrackRuntime track, float leash, GameConfig cfg)
        {
            var pos = kart.transform.position;
            var heading = kart.Physics.ForwardSpeed > MinMoveSpeed ? Flat(kart.Physics.Body.linearVelocity) : Flat(kart.transform.forward);
            heading = heading.sqrMagnitude > 1e-4f ? heading.normalized : Vector3.forward;
            if (turnBack) heading = -heading;
            var minNormalY = AIBattleArea.MinNormalY(cfg);
            for (var i = 0; i < RoamTries; i++)
            {
                var cone = Mathf.Lerp(RoamCone, 180f, i / (float)(RoamTries - 1));
                var distance = cfg.aiBattleWanderRadius * rng.Range(1f, 2f);
                var p = pos + Quaternion.AngleAxis(rng.Range(-cone, cone), Vector3.up) * heading * distance;
                roamHints.Reset();
                if (!AIBattleArea.Safe(track, p, pos.y, leash, minNormalY, roamHints, out var y)) continue;
                roamPoint = new Vector3(p.x, y, p.z);
                roamTimer = Mathf.Max(MinRoamSeconds, distance / RoamSpeed);
                return;
            }
            var path = track.MainPath;
            roamPoint = path.GetPoint(path.WrapDistance(kart.Progress.PathDistance + cfg.aiBattleWanderRadius));
            roamTimer = MinRoamSeconds;
        }

        static int Hunters(Kart kart, Kart o)
        {
            var n = 0;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
                if (karts[i] != kart && !karts[i].Eliminated && karts[i].Driver is AIKartDriver d && d.BattleTarget == o)
                    n++;
            return n;
        }

        Vector3 Lead(Kart kart, Kart target)
        {
            var p = target.transform.position;
            var distance = Flat(p - kart.transform.position).magnitude;
            var seconds = Mathf.Min(MaxLeadSeconds, distance / Mathf.Max(MinLeadSpeed, kart.Physics.ForwardSpeed));
            return p + Flat(target.Physics.Body.linearVelocity) * (seconds * skill.aimLead);
        }

        static int FacingSign(Kart kart, TrackRuntime track) => Vector3.Dot(kart.transform.forward, LineTangent(kart, track)) >= 0f ? 1 : -1;

        static Vector3 LineTangent(Kart kart, TrackRuntime track)
        {
            var prog = kart.Progress;
            var route = prog.CurrentBranch;
            return route != null ? route.GetTangent(prog.BranchDistance) : track.MainPath.GetTangent(prog.PathDistance);
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
