using System.Collections.Generic;
using MHK.Modding;
using MHK.Powerups;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>How computer drivers treat an item.</summary>
    internal enum AIItemKind
    {
        /// <summary>No known behaviour, so the powerup's AI usage setting decides.</summary>
        Unknown,
        /// <summary>Always hunts the race leader.</summary>
        HomingMissile,
        /// <summary>Follows the track to the leader, even when that is its owner.</summary>
        LeaderChaser,
        /// <summary>Flies straight through the air.</summary>
        StraightShot,
        /// <summary>Follows the ground in the direction the kart faces.</summary>
        GroundShot,
        /// <summary>Follows the ground and steers onto a chosen kart.</summary>
        HomingShot,
        Ball,
        /// <summary>Lands on the road ahead, further away at higher speed.</summary>
        Lob,
        /// <summary>Hits the nearest kart close by.</summary>
        Melee,
        /// <summary>Strikes chosen karts without a flight.</summary>
        Targeted,
        /// <summary>Affects karts around the user.</summary>
        Area,
        /// <summary>Stays on the track.</summary>
        Trap,
        /// <summary>Affects its user.</summary>
        Self,
        /// <summary>Digs the user ahead under the track. <see cref="AIItemProfile.Reach"/> is the distance.</summary>
        Dig,
    }

    /// <summary>Describes an item to computer drivers, read from the components on its use prefab.</summary>
    internal sealed partial class AIItemProfile
    {
        const float KartHalfWidth = 0.6f;
        const float MaxAimRange = 90f, MaxBallAimRange = 60f;
        const float BallMargin = 0.2f;
        const float BoostThreshold = 1.01f;
        const int MaxBurstDepth = 2;
        const float LobBaseFlightTime = 0.6f, LobFlightTimePerMetre = 0.01f;

        [AutoStaticsCleanup] static readonly Dictionary<PowerupDefinition, AIItemProfile> cache = new();

        public AIItemKind Kind { get; private set; } = AIItemKind.Unknown;
        /// <summary>Metres a shot or forward throw reaches.</summary>
        public float Range { get; private set; }
        /// <summary>Metres a target may be beside the line of a shot.</summary>
        public float LateralTolerance { get; private set; }
        /// <summary>Launch speed in m/s. 0 means the item acts at once.</summary>
        public float Speed { get; private set; }
        /// <summary>Shots fly at least this much faster than the user, in m/s. Negative for a fixed speed.</summary>
        public float MinSpeedOverOwner { get; private set; } = -1f;
        /// <summary>Speed in m/s that a shot loses every second.</summary>
        public float Deceleration { get; private set; }
        /// <summary>Level geometry stops the shot.</summary>
        public bool NeedsLineOfSight { get; private set; }
        /// <summary>Shots follow the racing line.</summary>
        public bool AlongTrack { get; private set; }
        public bool CanGoBehind { get; private set; }
        /// <summary>Metres ahead a thrown trap lands. 0 when it can't be thrown forward.</summary>
        public float ForwardThrowRange { get; private set; }
        /// <summary>Metres behind a thrown item lands. 0 when it is dropped.</summary>
        public float BackwardThrowRange { get; private set; }
        /// <summary>Seconds a throw takes on flat ground.</summary>
        public float ThrowFlightTime { get; private set; }
        public bool ThrownBehind => BackwardThrowRange > 0f;
        /// <summary>Metres the blast or its fire reaches. 0 when the item doesn't explode.</summary>
        public float BlastRadius { get; private set; }
        public TargetSelection Selection { get; private set; } = TargetSelection.NextAhead;
        /// <summary>Metres around the user, 0 for no limit.</summary>
        public float Reach { get; private set; }
        /// <summary>Full angle in degrees, 360 for all around.</summary>
        public float ConeAngle { get; private set; } = 360f;
        /// <summary>Metres ahead a lob lands when the kart stands still.</summary>
        public float LobDistance { get; private set; }
        /// <summary>Extra metres per m/s of the user's speed.</summary>
        public float LobPerSpeed { get; private set; }
        /// <summary>Blocks hostile effects on the user.</summary>
        public bool Protects { get; private set; }
        public bool Boosts { get; private set; }
        /// <summary>Hurts karts the user touches.</summary>
        public bool Rams { get; private set; }
        public int Heals { get; private set; }
        /// <summary>Degrees per second at full steering.</summary>
        public float DigTurnRate => dig != null ? dig.TurnRate : 0f;

        MolehillPowerup dig;

        public static AIItemProfile Of(PowerupDefinition def)
        {
            if (cache.TryGetValue(def, out var p)) return p;
            p = new AIItemProfile();
            if (def.usePrefab != null) p.Describe(def.usePrefab, 0);
            cache[def] = p;
            return p;
        }

        /// <summary>Call it when content reloads.</summary>
        public static void ClearCache() => cache.Clear();

        /// <summary>Metres ahead a lob lands at a speed in m/s.</summary>
        public float LobLanding(float speed) => LobDistance + LobPerSpeed * speed;

        /// <summary>Rough flight time in seconds.</summary>
        public static float LobFlightTime(float distance) => LobBaseFlightTime + LobFlightTimePerMetre * distance;

        /// <summary>Underground speed in m/s of a kart that digs in at <paramref name="entrySpeed"/>.</summary>
        public float DigSpeed(float entrySpeed, float speedScale) => dig != null ? dig.UndergroundSpeed(entrySpeed, speedScale) : entrySpeed;

        /// <summary>The first match wins, so the order of the checks matters.</summary>
        void Describe(GameObject prefab, int depth)
        {
            _ = TryDig(prefab) || TryHomingMissile(prefab) || TryLeaderChaser(prefab) || TryLob(prefab) || TryStraightShot(prefab) || TryProjectile(prefab)
                || TryBall(prefab) || TryMelee(prefab) || TryTargeted(prefab) || TryBurst(prefab, depth) || TryPlacement(prefab)
                || TryDroppedTrap(prefab) || TryScatter(prefab) || TryArea(prefab) || TrySelf(prefab);
        }

        bool TryDig(GameObject prefab)
        {
            if (!prefab.TryGetComponent(out dig)) return false;
            Kind = AIItemKind.Dig;
            Reach = dig.digDistance;
            return true;
        }

        bool TryHomingMissile(GameObject prefab)
        {
            if (!prefab.TryGetComponent<TrackHomingMissile>(out _)) return false;
            Kind = AIItemKind.HomingMissile;
            return true;
        }

        bool TryLeaderChaser(GameObject prefab)
        {
            if (!prefab.TryGetComponent<TrackFireball>(out var shot)) return false;
            Kind = AIItemKind.LeaderChaser;
            Speed = shot.speed;
            Range = shot.speed * shot.lifetime;
            return true;
        }

        bool TryLob(GameObject prefab)
        {
            if (!prefab.TryGetComponent<TrackLobPowerup>(out var lob)) return false;
            Kind = AIItemKind.Lob;
            LobDistance = lob.throwDistance;
            LobPerSpeed = lob.distancePerSpeed;
            return true;
        }

        bool TryStraightShot(GameObject prefab)
        {
            if (!prefab.TryGetComponent<StraightProjectile>(out var straight)) return false;
            Kind = AIItemKind.StraightShot;
            Speed = straight.speed;
            Deceleration = straight.deceleration;
            MinSpeedOverOwner = straight.minSpeedOverOwner;
            var reachable = straight.deceleration > 0f ? straight.speed * straight.speed / (2f * straight.deceleration) : straight.speed * straight.lifetime;
            Range = Mathf.Min(MaxAimRange, reachable, straight.speed * straight.lifetime);
            LateralTolerance = straight.hitRadius + KartHalfWidth;
            NeedsLineOfSight = !straight.passThroughWorld;
            AlongTrack = straight.aim == ProjectileAim.TrackDirection;
            CanGoBehind = true;
            return true;
        }

        bool TryProjectile(GameObject prefab)
        {
            if (!prefab.TryGetComponent<ProjectilePowerup>(out var shot)) return false;
            Speed = shot.speed;
            Deceleration = shot.deceleration;
            MinSpeedOverOwner = shot.ignoreOwnerSpeed ? -1f : ProjectilePowerup.OwnerSpeedMargin;
            var reachable = shot.deceleration > 0f ? shot.speed * shot.speed / (2f * shot.deceleration) : shot.speed * shot.lifetime;
            Range = Mathf.Min(MaxAimRange, reachable, shot.speed * shot.lifetime);
            LateralTolerance = shot.hitRadius + KartHalfWidth;
            if (shot.homing)
            {
                Kind = AIItemKind.HomingShot;
                Selection = shot.targetSelection;
                Reach = shot.activationDistance;
                return true;
            }
            Kind = AIItemKind.GroundShot;
            NeedsLineOfSight = !shot.followTrackPath;
            CanGoBehind = shot.allowBackwards;
            return true;
        }

        bool TryBall(GameObject prefab)
        {
            if (!prefab.TryGetComponent<PhysicsBallPowerup>(out var ball)) return false;
            if (ball.ThrowsAround)
            {
                Kind = AIItemKind.Area;
                Reach = Mathf.Max(ball.hitRadius, ball.throwSpeed);
                return true;
            }
            Kind = AIItemKind.Ball;
            Speed = ball.throwSpeed;
            Range = Mathf.Min(MaxBallAimRange, ball.throwSpeed * ball.moveTime);
            LateralTolerance = ball.hitRadius + BallMargin;
            NeedsLineOfSight = true;
            CanGoBehind = true;
            return true;
        }

        bool TryMelee(GameObject prefab)
        {
            if (!prefab.TryGetComponent<HammerSwingPowerup>(out var hammer)) return false;
            Kind = AIItemKind.Melee;
            Reach = hammer.radius;
            return true;
        }

        bool TryTargeted(GameObject prefab)
        {
            if (!prefab.TryGetComponent<TargetEffectPowerup>(out var targeted)) return false;
            Kind = AIItemKind.Targeted;
            Selection = targeted.targets;
            Reach = targeted.maxDistance;
            return true;
        }

        bool TryBurst(GameObject prefab, int depth)
        {
            if (depth >= MaxBurstDepth || !prefab.TryGetComponent<BurstPowerup>(out var burst) || burst.shotPrefab == null) return false;
            Describe(burst.shotPrefab, depth + 1);
            return true;
        }

        bool TryPlacement(GameObject prefab)
        {
            if (!prefab.TryGetComponent<PlacementPowerup>(out var place)) return false;
            Kind = AIItemKind.Trap;
            CanGoBehind = true;
            ThrowFlightTime = FlightTime(place);
            var range = PlacementPowerup.ThrowOriginForward + place.throwSpeed * ThrowFlightTime;
            if (place.throwForward) ForwardThrowRange = range;
            if (place.throwBackwards) BackwardThrowRange = range;
            if (prefab.TryGetComponent<ExplosiveCharge>(out var charge)) BlastRadius = charge.HitReach;
            return true;
        }

        bool TryDroppedTrap(GameObject prefab)
        {
            if (!prefab.TryGetComponent<HeldItemDropPowerup>(out _) && !prefab.TryGetComponent<HazardTrap>(out _)) return false;
            Kind = AIItemKind.Trap;
            CanGoBehind = true;
            return true;
        }

        bool TryScatter(GameObject prefab)
        {
            if (!prefab.TryGetComponent<ScatterPowerup>(out var scatter)) return false;
            Kind = AIItemKind.Trap;
            CanGoBehind = true;
            Reach = scatter.radius;
            return true;
        }

        bool TryArea(GameObject prefab)
        {
            if (!prefab.TryGetComponent<AreaEffectPowerup>(out var area)) return false;
            Kind = AIItemKind.Area;
            Reach = area.radius;
            ConeAngle = area.ConeAngle;
            return true;
        }

        bool TrySelf(GameObject prefab)
        {
            if (!prefab.TryGetComponent<SelfEffectPowerup>(out var self) || self.effects == null) return false;
            Kind = AIItemKind.Self;
            foreach (var e in self.effects)
            {
                if (e == null) continue;
                Protects |= e.blocksHostileEffects;
                Boosts |= e.maxSpeedMultiplier > BoostThreshold || e.accelerationMultiplier > BoostThreshold || e.forwardImpulse > 0f;
                Rams |= e.auraEffect != null;
                Heals += Mathf.Max(0, e.heal);
            }
            return true;
        }

        static float FlightTime(PlacementPowerup p)
        {
            var g = Mathf.Max(0.1f, p.gravity);
            var vy = p.throwUpSpeed;
            return Mathf.Min(p.maxFlightTime, (vy + Mathf.Sqrt(vy * vy + 2f * g * PlacementPowerup.ThrowOriginUp)) / g);
        }
    }
}
