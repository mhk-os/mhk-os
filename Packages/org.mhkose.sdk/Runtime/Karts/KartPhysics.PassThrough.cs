using System.Collections.Generic;
using MHK.Core;
using MHK.Race;
using Unity.Collections;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Karts
{
    public partial class KartPhysics
    {
        const float GhostRescanInterval = 0.5f;
        // A kart that knocks props reaches this far (m) past its chassis box for them.
        const float KnockReach = 0.5f;

        /// <summary>
        /// The chassis passes through other karts, dropped items, movable (non-kinematic) props, track hazards and the
        /// bodies animated props move (stomper walls), and no wheel rests on them. Static track geometry still collides.
        /// Set while a ghost effect is active or the kart is a ghost kart (<see cref="Kart.IsGhost"/>), and until the kart
        /// is clear of what it passed through.
        /// </summary>
        public bool Intangible { get; private set; }

        // An eliminated kart driving on as a ghost stays intangible for as long as it is one.
        bool GhostKart => kart != null && kart.IsGhost;

        /// <summary>
        /// Other karts drive through this one and their wheels do not rest on it (run over), set while a run-over effect
        /// (flattened) or a plough effect (TINcan ram) is active and until no other kart overlaps it.
        /// </summary>
        public bool RunOver { get; private set; }

        [AutoStaticsCleanup] static readonly HashSet<Rigidbody> passThroughBodies = new();
        /// <summary>Chassis colliders that slide along steep static faces, with their <see cref="wallMaxNormalY"/>.</summary>
        [AutoStaticsCleanup] static readonly Dictionary<EntityId, float> wallSlideChassis = new();
        static readonly Collider[] overlapBuffer = new Collider[32];
        static readonly Collider[] knockBuffer = new Collider[32];
        static readonly List<Collider> colliderScratch = new();

        readonly HashSet<Collider> ghostIgnored = new();
        readonly HashSet<Collider> machineIgnored = new();
        List<Rigidbody> passing = new(), lastPassage = new();
        int machineRevision = -1;
        GameObject passageBurst;
        Rigidbody crushingMachine;
        float escapeTime;
        // Props the chassis passes through while it knocks them away (StatusEffectDefinition.knocksProps).
        readonly HashSet<Collider> propIgnored = new();
        LayerMask chassisExcludeLayers;
        bool passThroughLayersSet;
        float ghostRescan, ghostExitTime, runOverExitTime, propRescan;
        EntityId wallSlideId = EntityId.None;
        RacerCollisionMode racerCollisions;
        IReadOnlyList<Kart> collisionGrid;

        internal static void ConfigureRacerCollisions(IReadOnlyList<Kart> grid, RacerCollisionMode mode)
        {
            if (mode == RacerCollisionMode.On) return;
            for (var i = 0; i < grid.Count; i++)
            {
                var kart = grid[i].Physics;
                kart.racerCollisions = mode;
                if (mode == RacerCollisionMode.PowerupStops) kart.collisionGrid = grid;
                for (var j = 0; j < i; j++) kart.SetRacerPair(grid[j].Physics);
            }
        }

        internal bool IgnoresRacer(KartPhysics other) => racerCollisions == RacerCollisionMode.Off ||
            (racerCollisions == RacerCollisionMode.PowerupStops && (effects.Modifiers.affectedByPowerup || other.effects.Modifiers.affectedByPowerup));

        void SetRacerPair(KartPhysics other) => Physics.IgnoreCollision(chassis, other.chassis, IgnoresRacer(other));

        internal void RefreshRacerCollisions()
        {
            if (collisionGrid == null) return;
            for (var i = 0; i < collisionGrid.Count; i++)
            {
                var other = collisionGrid[i];
                if (other != null && other != kart && other.isActiveAndEnabled) SetRacerPair(other.Physics);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void SubscribeContactModification()
        {
            Physics.ContactModifyEvent -= SlideAlongWalls;
            Physics.ContactModifyEventCCD -= SlideAlongWalls;
            Physics.ContactModifyEvent += SlideAlongWalls;
            Physics.ContactModifyEventCCD += SlideAlongWalls;
        }

        void RegisterWallSlide()
        {
            if (wallSlideId != EntityId.None) wallSlideChassis.Remove(wallSlideId);
            wallSlideId = EntityId.None;
            chassis.hasModifiableContacts = wallMaxNormalY > 0f;
            if (!chassis.hasModifiableContacts) return;
            wallSlideId = chassis.GetEntityId();
            wallSlideChassis[wallSlideId] = wallMaxNormalY;
        }

        void OnDestroy()
        {
            if (wallSlideId != EntityId.None) wallSlideChassis.Remove(wallSlideId);
        }

        // PhysX contact modification on the simulation thread. It only reads wallSlideChassis, which changes on the main
        // thread between steps: chassis contacts with static faces steeper than the kart's wallMaxNormalY lose friction.
        static void SlideAlongWalls(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs)
        {
            for (var i = 0; i < pairs.Length; i++)
            {
                var pair = pairs[i];
                bool otherStatic;
                if (wallSlideChassis.TryGetValue(pair.colliderEntityId, out var maxY)) otherStatic = !pair.otherBodyEntityId.IsValid();
                else if (wallSlideChassis.TryGetValue(pair.otherColliderEntityId, out maxY)) otherStatic = !pair.bodyEntityId.IsValid();
                else continue;
                if (!otherStatic) continue;
                for (var c = 0; c < pair.contactCount; c++)
                {
                    if (Mathf.Abs(pair.GetNormal(c).y) >= maxY) continue;
                    pair.SetStaticFriction(c, 0f);
                    pair.SetDynamicFriction(c, 0f);
                }
            }
        }

        void OnDisable()
        {
            if (Intangible) EndIntangible();
            ReleaseProps();
            crushingMachine = null;
            passing.Clear();
            ReleaseMachines();
            if (RunOver)
            {
                RunOver = false;
                ApplyPassThrough();
            }
        }

        internal bool PassingHazard(Rigidbody machine) => machine == crushingMachine || passing.Contains(machine);

        // A roller can cross the respawn point again before the kart has even landed. Give it time to
        // drive clear of this machine only, not the next one in the lane.
        internal void BeginHazardRecovery(Rigidbody machine)
        {
            crushingMachine = machine;
            escapeTime = 2.5f;
        }

        internal void BeginHazardPassage(GameObject burst)
        {
            if (chassis == null || !isActiveAndEnabled) return;
            passageBurst = burst;
            var scene = gameObject.scene.GetPhysicsScene();
            foreach (var pair in TrackHazard.Machines)
            {
                var c = pair.Key;
                if (c == null || c.gameObject.scene.GetPhysicsScene() != scene) continue;
                machineIgnored.Add(c);
                if (!c.isTrigger) Physics.IgnoreCollision(chassis, c);
            }
            machineRevision = TrackHazard.Revision;
        }

        // Ignored pairs have no collision callbacks. Test the actual chassis footprint at the end of each travelled
        // step, keeping a machine passable until the kart has cleared it even if the effect just ended.
        void UpdateHazardPassage(GameObject burst, float step)
        {
            if (crushingMachine != null && !effects.HasRespawnPending)
            {
                escapeTime -= step;
                if (escapeTime <= 0f) crushingMachine = null;
            }
            if (chassis == null || (burst == null && machineIgnored.Count == 0)) return;
            if (burst != null && machineRevision != TrackHazard.Revision)
            {
                ReleaseMachines();
                BeginHazardPassage(burst);
            }

            if (machineIgnored.Count == 0)
            {
                passing.Clear();
                return;
            }
            var scale = chassis.transform.lossyScale;
            var centre = Body.position + Body.rotation * Vector3.Scale(chassis.center, scale);
            var half = Vector3.Scale(chassis.size * 0.5f, scale);
            var n = physicsScene.OverlapBox(centre, half, overlapBuffer, Body.rotation, ~0, QueryTriggerInteraction.Collide);
            (passing, lastPassage) = (lastPassage, passing);
            passing.Clear();
            for (var i = 0; i < n; i++)
            {
                var c = overlapBuffer[i];
                if (!machineIgnored.Contains(c) || !TrackHazard.Machines.TryGetValue(c, out var machine)) continue;
                if (passing.Contains(machine)) continue;
                if (lastPassage.Contains(machine))
                {
                    passing.Add(machine);
                    continue;
                }

                var fx = burst != null ? burst : passageBurst;
                if (fx == null || Intangible || kart.Eliminated || kart.Progress.Finished) continue;
                passing.Add(machine);
                var contact = c.bounds.ClosestPoint(centre);
                Powerups.PowerupFx.Spawn(fx, contact);
                PropAnimator.Overcome(machine, contact);
            }
            lastPassage.Clear();
            passageBurst = burst;
            if (burst == null) ReleaseMachines();
        }

        void ReleaseMachines()
        {
            colliderScratch.Clear();
            foreach (var c in machineIgnored)
            {
                if (c != null && TrackHazard.Machines.TryGetValue(c, out var machine) && passing.Contains(machine)) continue;
                if (chassis != null && c != null && !c.isTrigger && !ghostIgnored.Contains(c))
                    Physics.IgnoreCollision(chassis, c, false);
                colliderScratch.Add(c);
            }
            foreach (var c in colliderScratch) machineIgnored.Remove(c);
            colliderScratch.Clear();
            // A new effect must rescan even if there is still an overlap from the last one.
            machineRevision = -1;
            passageBurst = null;
        }

        void UpdateIntangible(bool ghost, float h)
        {
            if (chassis == null) return;
            if (ghost)
            {
                StayIntangible(h);
                return;
            }
            if (!Intangible) return;
            ghostExitTime += h;
            if (ghostExitTime < ghostExitTimeout && Overlaps(ghostExcludeLayers, true)) return;
            EndIntangible();
        }

        void StayIntangible(float h)
        {
            if (!Intangible)
            {
                Intangible = true;
                ApplyPassThrough();
                ghostRescan = 0f;
            }
            ghostExitTime = 0f;
            ghostRescan -= h;
            if (ghostRescan > 0f) return;
            ghostRescan = GhostRescanInterval;
            IgnoreMovables();
        }

        void UpdateRunOver(bool runOver, float h)
        {
            if (chassis == null) return;
            if (runOver)
            {
                runOverExitTime = 0f;
                if (RunOver) return;
                RunOver = true;
                ApplyPassThrough();
                return;
            }
            if (!RunOver) return;
            runOverExitTime += h;
            if (runOverExitTime < ghostExitTimeout && Overlaps(runOverExcludeLayers, false)) return;
            RunOver = false;
            ApplyPassThrough();
        }

        // Chassis layer exclusions and wheel pass-through for the current Intangible / RunOver state.
        void ApplyPassThrough()
        {
            var any = Intangible || RunOver;
            if (any) passThroughBodies.Add(Body);
            else passThroughBodies.Remove(Body);
            if (chassis == null) return;
            if (any && !passThroughLayersSet)
            {
                chassisExcludeLayers = chassis.excludeLayers;
                passThroughLayersSet = true;
            }
            if (!passThroughLayersSet) return;
            chassis.excludeLayers = chassisExcludeLayers | (Intangible ? ghostExcludeLayers.value : 0) | (RunOver ? runOverExcludeLayers.value : 0);
            if (!any) passThroughLayersSet = false;
        }

        // Movable things the chassis passes through: non-kinematic bodies, track hazards and the bodies animated props move
        // (other karts by layer).
        void IgnoreMovables()
        {
            foreach (var rb in FindObjectsByType<Rigidbody>())
            {
                if (rb == Body || (ghostExcludeLayers.value & (1 << rb.gameObject.layer)) != 0) continue;
                if (rb.isKinematic && !rb.TryGetComponent<TrackHazard>(out _) && rb.GetComponentInParent<PropAnimator>() == null) continue;
                if (rb.gameObject.scene.GetPhysicsScene() != physicsScene) continue;
                rb.GetComponentsInChildren(colliderScratch);
                foreach (var c in colliderScratch)
                {
                    if (c.isTrigger || c.attachedRigidbody != rb || !ghostIgnored.Add(c)) continue;
                    Physics.IgnoreCollision(chassis, c, true);
                }
            }
            colliderScratch.Clear();
        }

        // A kart that knocks props (StatusEffectDefinition.knocksProps or ploughsThrough) passes through the loose props
        // near it and sends those close to its chassis flying, so it keeps its speed. knockSpeed 0 stops it.
        void UpdatePropKnock(float knockSpeed, float h)
        {
            if (chassis == null) return;
            if (knockSpeed <= 0f)
            {
                ReleaseProps();
                return;
            }
            propRescan -= h;
            if (propRescan <= 0f)
            {
                propRescan = GhostRescanInterval;
                IgnoreProps();
            }
            KnockProps(knockSpeed);
        }

        void IgnoreProps()
        {
            foreach (var rb in FindObjectsByType<Rigidbody>())
            {
                if (rb == Body || !PropKnock.IsKnockable(rb) || rb.gameObject.scene.GetPhysicsScene() != physicsScene) continue;
                rb.GetComponentsInChildren(colliderScratch);
                foreach (var c in colliderScratch)
                {
                    if (c.isTrigger || c.attachedRigidbody != rb || !propIgnored.Add(c)) continue;
                    Physics.IgnoreCollision(chassis, c, true);
                }
            }
            colliderScratch.Clear();
        }

        // The props passed through collide again, except those a ghost state still passes through.
        void ReleaseProps()
        {
            propRescan = 0f;
            if (propIgnored.Count == 0) return;
            if (chassis != null)
                foreach (var c in propIgnored)
                    if (c != null && !ghostIgnored.Contains(c)) Physics.IgnoreCollision(chassis, c, false);
            propIgnored.Clear();
        }

        // Loose props near the chassis fly off at knockSpeed, away from the kart and a little upwards, on top of the kart's
        // velocity. Karts, items, track hazards and animated props are left alone (PropKnock.IsKnockable).
        void KnockProps(float knockSpeed)
        {
            var t = chassis.transform;
            var centre = t.TransformPoint(chassis.center);
            var half = Vector3.Scale(chassis.size * 0.5f, t.lossyScale) + Vector3.one * KnockReach;
            var n = physicsScene.OverlapBox(centre, half, knockBuffer, t.rotation, ~0, QueryTriggerInteraction.Ignore);
            var v = Body.linearVelocity;
            for (var i = 0; i < n; i++)
            {
                var rb = knockBuffer[i].attachedRigidbody;
                if (rb == Body || !PropKnock.IsKnockable(rb)) continue;
                var away = rb.worldCenterOfMass - centre;
                away.y = 0f;
                away = away.sqrMagnitude > 1e-4f ? away.normalized : t.forward;
                // Already on its way out (an earlier step, or several colliders of one body).
                if (Vector3.Dot(rb.linearVelocity - v, away) >= knockSpeed * 0.5f) continue;
                PropKnock.Fling(rb, v, away, knockSpeed);
            }
        }

        bool Overlaps(LayerMask layers, bool ghostIgnoredToo)
        {
            var t = chassis.transform;
            var centre = t.TransformPoint(chassis.center);
            var half = Vector3.Scale(chassis.size * 0.5f, t.lossyScale);
            var n = physicsScene.OverlapBox(centre, half, overlapBuffer, t.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < n; i++)
            {
                var c = overlapBuffer[i];
                if (c.attachedRigidbody == Body) continue;
                if ((ghostIgnoredToo && ghostIgnored.Contains(c)) || (layers.value & (1 << c.gameObject.layer)) != 0) return true;
            }
            return false;
        }

        void EndIntangible()
        {
            Intangible = false;
            ApplyPassThrough();
            if (chassis != null)
                foreach (var c in ghostIgnored)
                    if (c != null && !propIgnored.Contains(c) && !machineIgnored.Contains(c)) Physics.IgnoreCollision(chassis, c, false);
            ghostIgnored.Clear();
        }

        // Wheel rays pass through intangible and run-over karts, and such a kart's wheels pass through what its chassis does.
        bool PassesThrough(in RaycastHit hit)
        {
            var rb = hit.rigidbody;
            if (rb != null && passThroughBodies.Contains(rb)) return true;
            if (propIgnored.Contains(hit.collider) || machineIgnored.Contains(hit.collider)) return true;
            var layer = 1 << hit.collider.gameObject.layer;
            if (racerCollisions != RacerCollisionMode.On && layer == GameLayers.KartMask && Physics.GetIgnoreCollision(chassis, hit.collider)) return true;
            if (RunOver && (runOverExcludeLayers.value & layer) != 0) return true;
            return Intangible && (ghostIgnored.Contains(hit.collider) || (ghostExcludeLayers.value & layer) != 0);
        }
    }
}
