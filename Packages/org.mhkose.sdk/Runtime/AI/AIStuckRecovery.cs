using MHK.Core;
using MHK.Karts;
using MHK.Powerups;
using MHK.Race;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Frees a computer driver that is stuck by reversing, and respawns it when that doesn't help.</summary>
    internal sealed class AIStuckRecovery
    {
        const float TeleportDistance = 5f;
        const float StallWindow = 1f, BattleStallWindow = 0.6f, StallDistance = 1f;
        const float ReverseTime = 1f, MinReverse = 0.5f, ReverseTargetAhead = 8f;
        const float DriveOffTime = 2f, MinDriveOff = 6f;

        enum Mode { Watch, Reverse, DriveOff, PushForward }

        readonly AIRouteFollower line;
        Mode mode;
        float timer;
        float windowDistance;
        float reverseDistance;
        Vector3 lastPos;
        bool hasLastPos;
        float progressMark;
        float progressTimer;
        float offRouteTimer;
        float lastRaceDistance;
        bool battle, battlePushSafe, battleTurning;
        Vector3 battleAim;
        float roamed;
        int battleStreak;

        public AIStuckRecovery(AIRouteFollower line) => this.line = line;

        /// <summary>
        /// Switches to the battle rules, where karts may drive either way and leave the road. <paramref name="aim"/> is
        /// the point a reversing kart turns towards.
        /// </summary>
        public void SetBattleAim(Vector3 aim, bool forwardSafe, bool turning)
        {
            battle = true;
            battleAim = aim;
            battlePushSafe = forwardSafe;
            battleTurning = turning;
        }

        /// <summary>True while the recovery drives the kart. The normal driving skips the step then.</summary>
        public bool Tick(Kart kart, float dt, GameConfig cfg, ref KartInput input)
        {
            var pos = kart.transform.position;
            if (!hasLastPos) { lastPos = pos; hasLastPos = true; }
            var moved = Vector3.Distance(pos, lastPos);
            lastPos = pos;
            var prog = kart.Progress;
            if (!kart.ControlsEnabled || (kart.Eliminated && !kart.IsGhost) || kart.Effects.ControlsLocked || kart.Effects.Frozen
                || kart.Effects.HasRespawnPending || MagnetPowerup.Holds(kart) || (battle && battleTurning))
            {
                ResetWindow(Mode.Watch);
                ResetProgressWatch(prog);
                roamed = 0f;
                return false;
            }
            if (battle ? WatchRoaming(kart, dt, moved, cfg) : WatchProgress(kart, prog, dt, moved, cfg)) return false;
            timer += dt;
            windowDistance += moved;
            return mode switch
            {
                Mode.Watch => CheckStall(),
                Mode.Reverse => Reverse(kart, moved, ref input),
                Mode.PushForward => PushForward(kart, ref input),
                _ => CheckDriveOff(kart),
            };
        }

        bool CheckStall()
        {
            if (timer >= (battle ? BattleStallWindow : StallWindow))
            {
                if (windowDistance < StallDistance)
                {
                    reverseDistance = 0f;
                    if (battle) battleStreak++;
                    ResetWindow(Mode.Reverse);
                }
                else ResetWindow(Mode.Watch);
            }
            return false;
        }

        bool Reverse(Kart kart, float moved, ref KartInput input)
        {
            reverseDistance += moved;
            input.brake = 1f;
            input.throttle = 0f;
            var local = kart.transform.InverseTransformPoint(battle ? battleAim : line.Point(ReverseTargetAhead, AILanes.Centre));
            input.steer = (local.x > 0 ? -1f : 1f) * BattleSide;
            if (timer >= ReverseTime) ResetWindow(reverseDistance > MinReverse ? Mode.DriveOff : battle && battlePushSafe ? Mode.PushForward : Mode.Watch);
            return true;
        }

        bool PushForward(Kart kart, ref KartInput input)
        {
            input.brake = 0f;
            input.throttle = 1f;
            input.steer = (kart.transform.InverseTransformPoint(battleAim).x > 0 ? 1f : -1f) * BattleSide;
            if (timer >= ReverseTime) ResetWindow(Mode.DriveOff);
            return true;
        }

        float BattleSide => battle && battleStreak % 2 == 0 && battleStreak > 0 ? -1f : 1f;

        bool CheckDriveOff(Kart kart)
        {
            if (timer >= DriveOffTime)
            {
                if (!battle && windowDistance < Mathf.Max(MinDriveOff, 2f * reverseDistance)) kart.RequestRespawn();
                ResetWindow(Mode.Watch);
            }
            return false;
        }

        void ResetWindow(Mode next)
        {
            mode = next;
            timer = 0f;
            windowDistance = 0f;
        }

        void ResetProgressWatch(RacerProgress prog)
        {
            progressMark = lastRaceDistance = prog.RaceDistance;
            progressTimer = 0f;
            offRouteTimer = 0f;
        }

        bool WatchProgress(Kart kart, RacerProgress prog, float dt, float moved, GameConfig cfg)
        {
            var distance = prog.RaceDistance;
            if (moved > TeleportDistance && distance < lastRaceDistance) progressMark = distance;
            lastRaceDistance = distance;
            if (distance - progressMark >= cfg.aiStuckMinProgress)
            {
                progressMark = distance;
                progressTimer = 0f;
            }
            else progressTimer += dt;
            offRouteTimer = prog.OffRouteDistance > cfg.aiOffRouteDistance ? offRouteTimer + dt : 0f;
            if (mode != Mode.Watch) return false;
            if (progressTimer < cfg.stuckRespawnSeconds && offRouteTimer < cfg.stuckRespawnSeconds) return false;
            kart.RequestRespawn();
            ResetWindow(Mode.Watch);
            ResetProgressWatch(prog);
            return true;
        }

        bool WatchRoaming(Kart kart, float dt, float moved, GameConfig cfg)
        {
            roamed += moved > TeleportDistance ? cfg.aiStuckMinProgress : moved;
            if (roamed >= cfg.aiStuckMinProgress)
            {
                roamed = 0f;
                progressTimer = 0f;
                battleStreak = 0;
            }
            else progressTimer += dt;
            if (mode != Mode.Watch || progressTimer < cfg.stuckRespawnSeconds) return false;
            kart.RequestRespawn();
            ResetWindow(Mode.Watch);
            progressTimer = 0f;
            roamed = 0f;
            battleStreak = 0;
            return true;
        }
    }
}
