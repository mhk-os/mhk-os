using System;
using MHK.Ghosts;
using MHK.Karts;
using MHK.Race;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>
    /// Another online racer's kart, or an AI kart another client hosts: a real <see cref="Kart"/> (targeting, minimap,
    /// ranking and hits see it) whose kinematic body follows the received states about <see cref="DelayTicks"/> behind
    /// the race clock. Positions are Hermite-interpolated with the sent velocities, rotations slerped. A gap is bridged
    /// by extrapolation that slows down the longer it runs, a cut (respawn, teleport) snaps, and a moderate jump of the
    /// followed pose (resync, late states) is blended out over a few steps. The render clock runs at the physics rate and
    /// follows the shared clock while keeping a short buffer for late packets. Rigidbody interpolation
    /// smooths the frames between physics steps.
    /// </summary>
    [DefaultExecutionOrder(-80)]
    public sealed class RemoteKart : MonoBehaviour
    {
        /// <summary>Target delay on the shared race clock (100 ms at 60 ticks/s).</summary>
        public const double DelayTicks = 6;
        const int BufferSize = 32;
        // Extrapolation runs at full speed for ExtrapolateFullSeconds, then the velocity decays with ExtrapolateDamping
        // (time constant, s) up to MaxExtrapolateTicks (750 ms), where the kart holds.
        const double MaxExtrapolateTicks = 45;
        const float ExtrapolateFullSeconds = 0.1f, ExtrapolateDamping = 0.25f;
        // A jump of the followed pose between two steps is blended out with this time constant (s) when it is above the
        // minimum and below the maximum (m, degrees). A larger one snaps.
        const float BlendSeconds = 0.1f;
        const float BlendMinError = 0.05f, BlendMaxError = 6f, BlendMinAngle = 15f, BlendMaxAngle = 120f;
        const double ResyncTicks = 30;
        const double ClockGain = 0.1, MaxClockSlew = 0.3;
        // A missing cut flag can still be detected from displacement unexplained by either endpoint's speed.
        const float CutSlack = 3f;
        const float LeaveFadeSeconds = 0.8f;
        const double HermiteMaxTicks = 20;

        Kart kart;
        OnlineRace race;
        // An AI kart: its progress is tracked here from the drawn pose, and its driver waits for a takeover (Release).
        bool ai;
        IKartDriver aiDriver;
        readonly KartState[] buffer = new KartState[BufferSize];
        int start, count;
        double newestArrival = -1;
        double waitingSinceMs;
        double renderTick;
        bool clockStarted, applied, leaving;
        bool snapPending;
        float leaveTimer;

        /// <summary>Grid slot of the racer.</summary>
        public int Slot { get; private set; }

        // Measurements (logged at the end of the race).
        int arrivals;
        double gapSum, gapMax, lastArrivalReal = -1;
        int lateGaps;
        double delaySum;
        int delaySamples, extrapolatedSteps, snaps, resyncs, blends;
        // Correction blending. The drawn pose is the followed pose plus these offsets, which decay every step.
        Vector3 blendOffset, lastTargetPos, lastTargetVel;
        Quaternion blendRotation = Quaternion.identity, lastTargetRot = Quaternion.identity;
        bool hasTarget;
        // Drawn motion: change of the per-frame velocity of the rendered pose (jitter shows as spikes).
        Vector3 lastDrawn, lastDrawnVelocity;
        bool drawnValid;
        int frames, jerkyFrames;
        double frameAccelSum, frameAccelMax;
        const float JerkyFrameAccel = 60f;
        // Contacts with the local player's kart (bumping).
        int bumps;

        void OnCollisionEnter(Collision c)
        {
            var other = Kart.FromCollider(c.collider);
            if (other != null && !other.IsRemote && RaceManager.Current != null && other == RaceManager.Current.LocalPlayer) bumps++;
        }

        void LateUpdate()
        {
            var dt = Time.deltaTime;
            if (kart == null || dt <= 0f || leaving) return;
            var p = transform.position;
            var v = (p - lastDrawn) / dt;
            if (drawnValid && clockStarted && applied)
            {
                var a = (v - lastDrawnVelocity).magnitude / dt;
                if (a < 1000f)
                {
                    frames++;
                    frameAccelSum += a;
                    if (a > frameAccelMax) frameAccelMax = a;
                    if (a > JerkyFrameAccel) jerkyFrames++;
                }
            }
            drawnValid = true;
            lastDrawn = p;
            lastDrawnVelocity = v;
        }

        /// <summary>Makes <paramref name="k"/> the stand-in of grid slot <paramref name="slot"/>.</summary>
        public static RemoteKart Attach(Kart k, int slot, OnlineRace race)
        {
            var r = Create(k, slot, race);
            k.Progress.ApplyRemote(k.Progress.Lap, k.Progress.RaceDistance);
            return r;
        }

        /// <summary>
        /// Makes AI kart <paramref name="k"/> (grid slot <paramref name="slot"/>) follow the states of the client that hosts
        /// it. Its laps are still counted here from the drawn pose, and its driver is kept for a takeover
        /// (<see cref="Release"/>), so the race goes on without a seam should this client become the AI host.
        /// </summary>
        public static RemoteKart Follow(Kart k, int slot, OnlineRace race)
        {
            var driver = k.Driver;
            var r = Create(k, slot, race);
            r.ai = true;
            r.aiDriver = driver;
            r.ResetMotion();
            return r;
        }

        static RemoteKart Create(Kart k, int slot, OnlineRace race)
        {
            k.BecomeRemote();
            var r = k.gameObject.AddComponent<RemoteKart>();
            r.kart = k;
            r.Slot = slot;
            r.race = race;
            for (var i = 0; i < BufferSize; i++) r.buffer[i] = new KartState();
            return r;
        }

        /// <summary>
        /// The new host starts from the last received state rather than the delayed picture or a prediction.
        /// </summary>
        public void Release()
        {
            var latest = count > 0 ? At(count - 1) : null;
            if (latest != null)
            {
                SnapToLatest();
                kart.Physics.PrimeInput(latest.steer, kart.CurrentInput.throttle > 0f, kart.CurrentInput.brake > 0f);
                kart.Progress.RestoreMotion(latest.lap, latest.raceDistance);
            }
            else kart.Progress.StopMirror();
            enabled = false;
            kart.BecomeLocal(aiDriver, latest != null ? latest.vel : Vector3.zero);
            if (Application.isPlaying) Destroy(this);
            else DestroyImmediate(this);
        }

        internal void SnapToLatest()
        {
            var s = At(count - 1);
            Apply(s, s.pos, s.rot, s.vel, s.steer, s.raceDistance, true, Time.fixedDeltaTime);
        }

        internal bool Stalled(double nowMs, double serverTick)
        {
            if (leaving || kart.Progress.Finished) return false;
            if (count == 0) return nowMs - waitingSinceMs > 1000.0;
            return nowMs - lastArrivalReal > 1000.0 || serverTick - At(count - 1).tick > RaceProtocol.TickRate;
        }

        internal void ResetMotion()
        {
            ResetInterpolation();
            lastArrivalReal = -1;
            waitingSinceMs = race.LocalNowMs;
            kart.Physics.HoldRemote();
        }

        void ResetInterpolation()
        {
            start = count = 0;
            clockStarted = hasTarget = drawnValid = false;
            snapPending = true;
            blendOffset = Vector3.zero;
            blendRotation = Quaternion.identity;
        }

        KartState At(int i) => buffer[(start + i) % BufferSize];

        /// <summary>
        /// A received state (copied). <paramref name="arrival"/> is the game time (Time.timeAsDouble domain) it arrived
        /// at, <paramref name="realMs"/> the receive thread's clock (gap statistics).
        /// </summary>
        public void Push(KartState s, double arrival, double realMs)
        {
            if (leaving) return;
            if (count > 0)
            {
                var newest = At(count - 1);
                if (s.tick < newest.tick || (s.tick == newest.tick && s.tick != 0)) return;
            }
            if (lastArrivalReal >= 0)
            {
                var gap = realMs - lastArrivalReal;
                gapSum += gap;
                if (gap > gapMax) gapMax = gap;
                if (gap > 50) lateGaps++;
                arrivals++;
            }
            lastArrivalReal = realMs;
            if (count > 0)
            {
                var prev = At(count - 1);
                var dt = (s.tick - prev.tick) / (float)RaceProtocol.TickRate;
                var reach = CutSlack + 2f * dt * Mathf.Sqrt(Mathf.Max(s.vel.sqrMagnitude, prev.vel.sqrMagnitude));
                // The sender repeats a cut over several packets. Flush history once, even if several new
                // states are drained in the same step, and never smooth through a second jump.
                if ((s.Has(KartStateFlags.Cut) && !prev.Has(KartStateFlags.Cut)) ||
                    (s.pos - prev.pos).sqrMagnitude > reach * reach || s.tick - prev.tick > MaxExtrapolateTicks)
                    ResetInterpolation();
                else if (s.tick == 0)
                {
                    prev.CopyFrom(s);
                    newestArrival = arrival;
                    return;
                }
            }
            if (count == BufferSize)
            {
                start = (start + 1) % BufferSize;
                count--;
            }
            var slot = (start + count) % BufferSize;
            buffer[slot].CopyFrom(s);
            count++;
            newestArrival = arrival;
        }

        /// <summary>The racer left: fades out, stops colliding and is removed.</summary>
        public void Leave()
        {
            if (leaving) return;
            leaving = true;
            kart.LeaveFade = 0f;
            kart.Physics.Body.detectCollisions = false;
            leaveTimer = LeaveFadeSeconds;
        }

        void Update()
        {
            if (!leaving) return;
            leaveTimer -= Time.deltaTime;
            if (leaveTimer > 0f) return;
            if (RaceManager.Current != null) RaceManager.Current.RemoveKart(kart);
            Destroy(kart.gameObject);
        }

        void FixedUpdate() => Step(Time.fixedTimeAsDouble, race.ServerStepTick);

        void Step(double gameTime, double? serverTick)
        {
            if (count == 0 || kart == null) return;
            var h = Time.fixedDeltaTime;
            var newest = At(count - 1);
            if (newest.tick == 0)
            {
                // Before GO every state is tick 0: show the newest (the racer stands on the grid).
                Apply(newest, newest.pos, newest.rot, newest.vel, newest.steer, newest.raceDistance, !applied, h);
                return;
            }
            var newestNow = newest.tick + (gameTime - newestArrival) * RaceProtocol.TickRate;
            AdvanceClock(serverTick ?? newestNow, newestNow);
            Sample(h);
        }

        void AdvanceClock(double now, double newestNow)
        {
            // Network transit consumes the interpolation budget instead of adding another full delay on top.
            var target = Math.Min(now - DelayTicks, newestNow - 1.0);
            var expected = renderTick + 1.0;
            if (!clockStarted || Math.Abs(target - expected) > ResyncTicks)
            {
                if (clockStarted)
                {
                    resyncs++;
                    snapPending = true;
                }
                renderTick = target;
                clockStarted = true;
            }
            else renderTick = expected + Math.Max(-MaxClockSlew, Math.Min(MaxClockSlew, (target - expected) * ClockGain));
            delaySum += now - renderTick;
            delaySamples++;
        }

        void Sample(float h)
        {
            var oldest = At(0);
            var newest = At(count - 1);
            if (renderTick < oldest.tick)
            {
                // A cut can leave the entire new buffer ahead of the render clock. A held pose has no travel.
                Apply(oldest, oldest.pos, oldest.rot, Vector3.zero, oldest.steer, oldest.raceDistance, !applied, h);
                return;
            }
            if (renderTick >= newest.tick)
            {
                extrapolatedSteps++;
                Extrapolated(newest, Math.Min(renderTick - newest.tick, MaxExtrapolateTicks), h);
                return;
            }
            var i = count - 2;
            while (i > 0 && At(i).tick > renderTick) i--;
            var a = At(i);
            var b = At(i + 1);
            var span = (double)(b.tick - a.tick);
            var t = (float)((renderTick - a.tick) / span);
            var dt = (float)(span / RaceProtocol.TickRate);
            Vector3 pos;
            if (span <= HermiteMaxTicks)
            {
                var t2 = t * t;
                var t3 = t2 * t;
                pos = (2f * t3 - 3f * t2 + 1f) * a.pos + (t3 - 2f * t2 + t) * dt * a.vel + (-2f * t3 + 3f * t2) * b.pos + (t3 - t2) * dt * b.vel;
            }
            else pos = Vector3.Lerp(a.pos, b.pos, t);
            var near = t < 0.5f ? a : b;
            Apply(near, pos, Quaternion.Slerp(a.rot, b.rot, t), Vector3.Lerp(a.vel, b.vel, t), Mathf.Lerp(a.steer, b.steer, t),
                Mathf.Lerp(a.raceDistance, b.raceDistance, t), !applied, h);
        }

        void Extrapolated(KartState s, double ticks, float h)
        {
            var seconds = (float)(ticks / RaceProtocol.TickRate);
            var moving = !s.Has(KartStateFlags.Finished) || s.vel.sqrMagnitude > 0.01f;
            var travel = seconds;
            var speedShare = 1f;
            if (seconds > ExtrapolateFullSeconds)
            {
                var decay = Mathf.Exp(-(seconds - ExtrapolateFullSeconds) / ExtrapolateDamping);
                travel = ExtrapolateFullSeconds + ExtrapolateDamping * (1f - decay);
                speedShare = decay;
            }
            var pos = moving ? s.pos + s.vel * travel : s.pos;
            if (!moving || ticks >= MaxExtrapolateTicks) speedShare = 0f;
            Apply(s, pos, s.rot, s.vel * speedShare, s.steer, s.raceDistance, !applied, h);
        }

        void Apply(KartState s, Vector3 pos, Quaternion rot, Vector3 vel, float steer, float raceDistance, bool snap, float h)
        {
            snap |= snapPending;
            snapPending = false;
            Blend(ref pos, ref rot, vel, ref snap, h);
            if (snap && applied) snaps++;
            applied = true;
            var input = InputOf(s, steer);
            race.ApplyRemoteEffects(kart, s);
            // Limit contact catch-up to the interpolation buffer. Don't sweep a stall, a teleport or
            // a speculative extrapolation back towards an old packet.
            var latest = At(count - 1);
            var ahead = latest.tick - renderTick;
            var contactEnd = ahead > 0 && ahead <= DelayTicks ? latest.pos : pos;
            kart.Physics.StepRemote(pos, rot, vel, steer, input.throttle > 0f, input.brake > 0f, s.Has(KartStateFlags.Airborne),
                s.Has(KartStateFlags.Intangible), snap, h, contactEnd);
            kart.SetRemoteInput(input);
            kart.ControlsEnabled = s.Has(KartStateFlags.ControlsEnabled) && !leaving;
            if (ai) kart.Progress.ApplyMirror(s.lap, raceDistance);
            else kart.Progress.ApplyRemote(s.lap, raceDistance);
            if (snap) kart.Progress.ResetProjection();
            kart.SetRemoteHealth(s.health);
            kart.SetHeadlights(s.Has(KartStateFlags.Headlights));
        }

        // Turns the followed pose into the drawn one. A step whose followed pose jumps away from where the previous one
        // was heading (a clock resync, states arriving after a gap) keeps the drawn pose where it was and blends the
        // difference out. A jump too large to blend snaps.
        void Blend(ref Vector3 pos, ref Quaternion rot, Vector3 vel, ref bool snap, float h)
        {
            var target = pos;
            var targetRot = rot;
            if (!snap && hasTarget)
            {
                var jump = target - (lastTargetPos + lastTargetVel * h);
                var turn = Quaternion.Angle(lastTargetRot, targetRot);
                if (jump.sqrMagnitude > BlendMinError * BlendMinError)
                {
                    blendOffset -= jump;
                    blends++;
                }
                if (turn > BlendMinAngle) blendRotation = blendRotation * lastTargetRot * Quaternion.Inverse(targetRot);
                snap = jump.sqrMagnitude > BlendMaxError * BlendMaxError || blendOffset.sqrMagnitude > BlendMaxError * BlendMaxError
                    || turn > BlendMaxAngle;
            }
            if (snap)
            {
                blendOffset = Vector3.zero;
                blendRotation = Quaternion.identity;
            }
            hasTarget = true;
            lastTargetPos = target;
            lastTargetVel = vel;
            lastTargetRot = targetRot;
            var keep = Mathf.Exp(-h / BlendSeconds);
            blendOffset *= keep;
            blendRotation = Quaternion.Slerp(Quaternion.identity, blendRotation, keep);
            pos = target + blendOffset;
            rot = blendRotation * targetRot;
        }

        internal static KartInput InputOf(KartState s, float steer)
        {
            var keys = (GhostInputKeys)s.keys;
            return new KartInput
            {
                steer = (keys & GhostInputKeys.SteerLeft) != 0 ? -1f : (keys & GhostInputKeys.SteerRight) != 0 ? 1f : steer,
                throttle = (keys & GhostInputKeys.Throttle) != 0 ? 1f : 0f,
                brake = (keys & GhostInputKeys.Brake) != 0 ? 1f : 0f,
                parked = (keys & GhostInputKeys.Parked) != 0,
                fire = (keys & GhostInputKeys.Fire) != 0,
                lookBack = (keys & GhostInputKeys.LookBack) != 0 || s.Has(KartStateFlags.LookBack),
                respawn = (keys & GhostInputKeys.Respawn) != 0,
            };
        }

        /// <summary>Snapshot gaps and interpolation figures of this racer, for the race's log.</summary>
        public string StatsReport() =>
            $"slot {Slot}: {arrivals} states, gap mean {(arrivals > 0 ? gapSum / arrivals : 0):0.0} ms max {gapMax:0} ms, " +
            $"{lateGaps} gaps > 50 ms, render delay {(delaySamples > 0 ? delaySum / delaySamples / RaceProtocol.TickRate * 1000 : 0):0} ms, " +
            $"{extrapolatedSteps} extrapolated steps, {snaps} snaps, {blends} blended corrections, {resyncs} clock resyncs; drawn {frames} frames, accel mean " +
            $"{(frames > 0 ? frameAccelSum / frames : 0):0.0} max {frameAccelMax:0} m/s², {jerkyFrames} frames > {JerkyFrameAccel:0} m/s²; " +
            $"{bumps} bumps by the local kart";
    }
}
