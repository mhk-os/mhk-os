using System.Collections.Generic;
using MHK.AI;
using MHK.Modding;
using MHK.Powerups;
using MHK.Race;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>A kart earns one burst by following the same moving kart for a full second.</summary>
    public sealed class KartSlipstream
    {
        public const string EffectId = "game.slipstream";
        const float ChargeSeconds = 1f, CooldownSeconds = 2f;
        const float MinSpeed = 8f, MinGap = 2f, MaxGap = 18f, MaxHeight = 1.4f, MinAlignment = 0.87f;
        const float NearWidth = 1.2f, FarWidth = 1.9f, MinAheadShare = 0.8f;
        const float SeekRange = 24f, SeekWidth = 4f;
        const float SightHeight = 0.25f, GroundDepth = 1.6f, ProbeSpacing = 2f;
        const float CutDistance = 3f;

        public float Charge { get; private set; }
        public bool Boosting { get; private set; }
        public Kart Leader { get; private set; }
        internal Kart Aim { get; private set; }
        internal float WindStrength { get; private set; }
        internal bool Tunnel { get; private set; }

        int ticks, cooldown;
        bool moving, cut, remote;
        Vector3 position, forward, right, up;

        internal void Cut()
        {
            cut = true;
            Boosting = false;
            WindStrength = 0f;
            ClearCharge();
        }

        void ClearCharge()
        {
            Aim = Leader = null;
            ticks = 0;
            Charge = 0f;
        }

        // Read every pose before any driver steps. A remote body is kinematic, so use the speed StepRemote received.
        internal void Sample(Kart kart, bool racing, StatusEffectDefinition boost)
        {
            var physics = kart.Physics;
            var fx = kart.Effects;
            var active = racing && kart.enabled && kart.gameObject.activeInHierarchy && kart.ControlsEnabled && !kart.Progress.Finished
                         && !kart.Eliminated && !kart.IsGhost && !physics.Suspended && !fx.Ghost && !fx.ControlsLocked
                         && !fx.HasRespawnPending;
            var proxy = kart.IsRemote || OnlineItems.IsMirror(kart);
            if (proxy != remote) ClearCharge();
            remote = proxy;
            Boosting = fx.Has(boost);
            if (Boosting && (!active || cut && !remote))
            {
                if (!remote) fx.Remove(boost);
                Boosting = false;
            }
            if (!active || !physics.IsGrounded)
            {
                moving = cut = false;
                return;
            }
            var body = physics.Body;
            var p = body.position;
            // Portals keep velocity. They still break both ends of a wake, even if the pair travels together.
            var jumped = cut || moving && (p - position).sqrMagnitude > CutDistance * CutDistance;
            cut = false;
            position = p;
            var rotation = body.rotation;
            forward = rotation * Vector3.forward;
            var speed = kart.IsRemote ? physics.ForwardSpeed : Vector3.Dot(body.linearVelocity, forward);
            moving = !jumped && speed >= MinSpeed;
            if (!moving) return;
            right = rotation * Vector3.right;
            up = rotation * Vector3.up;
        }

        internal void Advance(Kart kart, IReadOnlyList<Kart> field, int mask, StatusEffectDefinition boost, int chargeTicks, int cooldownTicks)
        {
            if (Boosting || cooldown > 0 || !moving)
            {
                if (Boosting) cooldown = cooldownTicks;
                else if (cooldown > 0) cooldown--;
                ClearCharge();
                return;
            }

            var next = FindLeader(kart, field, mask);
            if (!ReferenceEquals(next, Leader))
            {
                Leader = next;
                ticks = 0;
                Charge = 0f;
            }
            if (next == null) return;
            ticks = Mathf.Min(ticks + 1, chargeTicks);
            Charge = (float)ticks / chargeTicks;
            // A stand-in can show the wind building. Only its owner launches, and sends the actual effect to everyone.
            if (ticks < chargeTicks || remote) return;
            Boosting = kart.Effects.Apply(boost, kart);
            if (Boosting) cooldown = cooldownTicks;
            ClearCharge();
        }

        Kart FindLeader(Kart self, IReadOnlyList<Kart> field, int mask)
        {
            var seek = self.Driver is AIKartDriver;
            var range = seek ? SeekRange : MaxGap;
            var best = float.PositiveInfinity;
            var inWake = false;
            Aim = null;
            for (var i = 0; i < field.Count; i++)
            {
                var other = field[i];
                if (other == null || other == self) continue;
                var lead = other.Slipstream;
                if (!lead.moving) continue;
                var delta = lead.position - position;
                var distanceSq = delta.sqrMagnitude;
                if (distanceSq > range * range || Vector3.Dot(forward, lead.forward) < MinAlignment) continue;
                var gap = Vector3.Dot(delta, lead.forward);
                var ahead = Vector3.Dot(delta, forward);
                if (gap < MinGap || ahead <= 0f || ahead * ahead < MinAheadShare * MinAheadShare * distanceSq
                    || Mathf.Abs(Vector3.Dot(delta, lead.up)) > MaxHeight || Mathf.Abs(Vector3.Dot(delta, up)) > MaxHeight) continue;
                var side = Mathf.Abs(Vector3.Dot(delta, lead.right));
                var inside = distanceSq <= MaxGap * MaxGap && side <= Mathf.Lerp(NearWidth, FarWidth, Mathf.InverseLerp(MinGap, MaxGap, gap));
                if (!inside && (!seek || inWake || side > SeekWidth || gap < 6f)) continue;
                // Stay with a valid leader in a pack. Otherwise take the closest reachable wake, ties in grid order.
                var cost = inside && other == Leader ? 0f : distanceSq;
                if ((inside == inWake && cost >= best) || !ClearRoad(position, lead.position, gap, mask)) continue;
                Aim = other;
                inWake = inside;
                best = cost;
                if (best == 0f) break;
            }
            return inWake ? Aim : null;
        }

        static bool ClearRoad(Vector3 from, Vector3 to, float gap, int mask)
        {
            var lift = Vector3.up * SightHeight;
            if (Physics.Linecast(from + lift, to + lift, mask, QueryTriggerInteraction.Ignore)) return false;
            // An even number of segments always checks the middle, including short jumps.
            var count = 2 * Mathf.CeilToInt(gap / (2f * ProbeSpacing));
            for (var i = 1; i < count; i++)
            {
                var point = Vector3.Lerp(from, to, (float)i / count);
                if (!GroundProbe.Down(point, SightHeight, GroundDepth, mask, out var hit)) return false;
                var surface = TrackSurface.Of(hit.collider);
                if (surface != null && surface.kind.IsUnsafeGround()) return false;
            }
            return true;
        }

        // Keep the last shape for the brief fade-out. A broken draft never blossoms into a tunnel.
        internal void UpdateWind(float dt)
        {
            if (Boosting || Charge > 0f)
            {
                Tunnel = Boosting;
                WindStrength = Boosting ? 1f : Mathf.Lerp(0.35f, 0.9f, Charge);
            }
            else WindStrength = Mathf.MoveTowards(WindStrength, 0f, dt / 0.12f);
        }

        internal static int ChargeTicks(float dt) => Mathf.CeilToInt(ChargeSeconds / dt);
        internal static int CooldownTicks(float dt) => Mathf.CeilToInt(CooldownSeconds / dt);
    }
}
