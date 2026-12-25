using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Powerups;
using MHK.Race;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Drives a computer driver in battles whenever it leaves the racing line.</summary>
    internal sealed class AIBattleDriving
    {
        const float SharpTurn = 60f, GentleTurn = 25f, StopMargin = 2f, HardBrakeExcess = 1.2f, LightBrake = 0.3f, CrawlShare = 0.15f;
        const float TurnRoom = 5f, BackUpAngle = 45f, BackUpSpeed = 2f, BackUpSeconds = 0.8f, UTurn = 150f, UTurnShare = 0.5f;
        const float BackUpMinMove = 0.5f, PushSeconds = 1.5f, RollingBack = 1f;
        const float TurnGoalAhead = 25f;

        readonly AIBattlePlanner planner;
        readonly AIBattleNavigator navigator;
        readonly AIBattleTurn turner = new();
        readonly bool arena;
        float backUpTimer, pushTimer;
        bool backingUp, navigating;
        Vector3 backUpStart;

        public AIBattleDriving(DifficultySettings difficulty, BattleAiSettings skill, bool arena, AIBlackboard board, AIRamThreat rams, int seed)
        {
            planner = new AIBattlePlanner(skill, board, arena, seed);
            navigator = new AIBattleNavigator(difficulty, rams);
            this.arena = arena;
        }

        /// <summary>False while the race driving steers the kart.</summary>
        public bool Navigating => planner.Mode != BattleMode.Race;
        /// <summary>1 along the track's direction, -1 against it.</summary>
        public int Direction => planner.Direction;
        public bool FollowsRoutes => !arena;
        public Vector3 SteerPoint => navigator.SteerPoint;
        /// <summary>Null when the kart is not heading for a box.</summary>
        public ItemBox Box => planner.Box;
        /// <summary>Null when the kart hunts nobody.</summary>
        public Kart Target => planner.Target;
        /// <summary>Whether the kart can push forward without falling off.</summary>
        public bool ForwardSafe => navigator.GroundAhead > StopMargin;
        /// <summary>The stuck recovery leaves the kart alone while this is true.</summary>
        public bool Turning => turner.Active;

        /// <summary>Runs before the line follower ticks.</summary>
        public void Think(Kart kart, TrackRuntime track, AIRouteFollower line, GameConfig cfg, float dt)
        {
            planner.Tick(kart, track, line, Leash(cfg), cfg, dt);
            if (Navigating == navigating) return;
            navigating = Navigating;
            turner.Reset();
            if (!navigating) return;
            navigator.Reset(kart.transform.position);
            backUpTimer = pushTimer = 0f;
            backingUp = false;
        }

        public void Drive(Kart kart, TrackRuntime track, AIRouteFollower line, AISteering steering, AITurnLimit limit, float radius, GameConfig cfg,
            float dt, ref KartInput input)
        {
            var turn = planner.Mode == BattleMode.Turn;
            var goal = turn ? line.Point(TurnGoalAhead, AILanes.Centre) : planner.Point;
            var leash = Leash(cfg);
            navigator.Tick(kart, planner.Target, track, goal, arena, leash, radius, turn, cfg, dt);
            planner.WatchProgress(navigator.Way, navigator.AlongLine, navigator.Turning || turner.Active ? 0f : dt);
            steering.SteerAt(kart, navigator.SteerPoint, cfg, dt, ref input);
            if (navigator.Jumping)
            {
                turner.Reset();
                input.throttle = 1f;
                return;
            }
            var room = navigator.TurnRoom(leash, arena, out var paved);
            if (turner.Drive(kart, track, limit, navigator.WantedDirection, radius, room, paved, TurnAroundSpeed(kart, cfg), cfg, dt, ref input)) return;
            var angle = TurnAngle(kart);
            if (BackingUp(kart, angle, dt, ref input)) return;
            var speed = kart.Physics.ForwardSpeed;
            var vmax = Mathf.Min(TurnSpeed(kart, angle, cfg),
                Mathf.Max(CrawlShare * kart.NormalTopSpeed, StoppingSpeed(navigator.WallAhead, cfg)), StoppingSpeed(navigator.GroundAhead, cfg));
            input.throttle = speed < vmax ? 1f : 0f;
            if (speed > vmax) input.brake = speed > vmax * HardBrakeExcess ? 1f : LightBrake;
        }

        float Leash(GameConfig cfg) => arena ? cfg.aiBattleArenaLeash : cfg.aiBattleOffroadLeash;

        bool BackingUp(Kart kart, float angle, float dt, ref KartInput input)
        {
            backUpTimer -= dt;
            pushTimer -= dt;
            if (backUpTimer > 0f)
            {
                if (kart.Physics.ForwardSpeed < -RollingBack && navigator.GroundAhead < TurnRoom)
                {
                    backUpTimer = 0f;
                    backingUp = false;
                    return false;
                }
            }
            else
            {
                if (backingUp && (kart.transform.position - backUpStart).sqrMagnitude < BackUpMinMove * BackUpMinMove) pushTimer = PushSeconds;
                backingUp = false;
                var blocked = Mathf.Min(navigator.WallAhead, navigator.GroundAhead);
                var speed = kart.Physics.ForwardSpeed;
                if (pushTimer > 0f || speed < -RollingBack || Mathf.Abs(speed) > BackUpSpeed || blocked > TurnRoom || (angle < BackUpAngle && blocked > StopMargin))
                    return false;
                backUpTimer = BackUpSeconds;
                backingUp = true;
                backUpStart = kart.transform.position;
            }
            var local = kart.transform.InverseTransformPoint(navigator.SteerPoint);
            input.steer = local.x > 0f ? -1f : 1f;
            input.throttle = 0f;
            input.brake = 1f;
            return true;
        }

        float TurnAngle(Kart kart)
        {
            var to = navigator.SteerPoint - kart.transform.position;
            var forward = kart.transform.forward;
            return Vector3.Angle(new Vector3(forward.x, 0f, forward.z), new Vector3(to.x, 0f, to.z));
        }

        static float TurnAroundSpeed(Kart kart, GameConfig cfg) => cfg.aiBattleTurnSpeedShare * kart.NormalTopSpeed * UTurnShare;

        static float StoppingSpeed(float distance, GameConfig cfg) =>
            float.IsPositiveInfinity(distance) ? float.PositiveInfinity : Mathf.Sqrt(2f * cfg.aiPlanBraking * Mathf.Max(0f, distance - StopMargin));

        static float TurnSpeed(Kart kart, float angle, GameConfig cfg)
        {
            var t = Mathf.InverseLerp(GentleTurn, SharpTurn, angle);
            if (t <= 0f) return float.PositiveInfinity;
            var top = kart.NormalTopSpeed;
            var turn = Mathf.Lerp(cfg.aiBattleTurnSpeedShare * top, TurnAroundSpeed(kart, cfg), Mathf.InverseLerp(SharpTurn, UTurn, angle));
            return Mathf.Lerp(top, turn, t);
        }
    }
}
