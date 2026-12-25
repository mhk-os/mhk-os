using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Catches the first kart that comes near, holds it for a while and then disappears. Add a
    /// <see cref="PlacementPowerup"/> to drop or throw it.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("MHK/Powerups/Magnet Powerup")]
    public partial class MagnetPowerup : PowerupBehaviour, IPlantedHazard
    {
        const float SightHeight = 0.5f;
        const float RemoteConfirmSeconds = 1f;

        [Tooltip("Distance in metres at which a kart is caught. The kart that used the magnet is never caught.")]
        public float radius = 5f;
        [Tooltip("Status effect given to the caught kart. The magnet holds the kart until this effect ends, and catches nothing " +
                 "without one.")]
        [SerializeField] StatusEffectDefinition catchEffect;
        [Tooltip("Speed in m/s at which the caught kart is drawn towards the magnet.")]
        [SerializeField] float pullSpeed = 2f;
        [Tooltip("Distance in metres at which the pull stops. The kart can move freely within it.")]
        [SerializeField] float holdDistance = 1.5f;
        [Tooltip("Seconds the magnet waits for a kart before it disappears.")]
        [SerializeField] float lifetime = 120f;
        [Tooltip("Seconds the model takes to grow to full size.")]
        [SerializeField] float growTime = 0.5f;
        [Tooltip("Played at the kart when it is caught.")]
        [SerializeField] AudioClip catchSound;

        [AutoStaticsCleanup] static readonly HashSet<Kart> held = new();

        Kart victim;
        float leash;
        float active, caughtAt;
        Vector3 baseScale;

        /// <summary>True while a magnet holds the kart. Its driver should not count as stuck then.</summary>
        public static bool Holds(Kart kart) => kart != null && held.Contains(kart);

        public Vector3 Position => transform.position;
        public float DangerRadius => InFlight || victim != null ? 0f : radius;
        public bool LooksLikeItemBox => false;

        protected override void OnLaunch() => baseScale = transform.localScale;

        void OnEnable() => PlantedHazards.Register(this);

        void OnDisable()
        {
            PlantedHazards.Unregister(this);
            if (ReferenceEquals(victim, null)) return;
            held.Remove(victim);
            if (victim != null && victim.Effects.Has(catchEffect)) victim.Effects.Remove(catchEffect);
            victim = null;
        }

        void Update()
        {
            if (InFlight) return;
            transform.localScale = baseScale * Mathf.Clamp01(growTime > 0f ? active / growTime : 1f);
        }

        protected internal override bool FastForwards => false;

        protected override void Step(float dt)
        {
            if (InFlight) return;
            active += dt;
            if (!ReferenceEquals(victim, null)) Hold(dt);
            else if (active > lifetime) Remove();
            else TryCatch();
        }

        void TryCatch()
        {
            if (catchEffect == null) return;
            var centre = transform.position;
            var k = Nearest(centre);
            if (k == null || !KartReactions.Apply(k, catchEffect, Owner, -1f, Usage)) return;
            victim = k;
            caughtAt = active;
            held.Add(k);
            var p = k.Physics.Body.position;
            leash = new Vector2(p.x - centre.x, p.z - centre.z).magnitude;
            PlaySfx(catchSound, k.transform);
        }

        Kart Nearest(Vector3 centre)
        {
            Kart best = null;
            var bestSqr = radius * radius;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (k == Owner || !IsTangible(k) || k.Effects.IsProtected || held.Contains(k)) continue;
                var sqr = (k.Physics.Body.position - centre).sqrMagnitude;
                if (sqr > bestSqr || !InSight(k, centre)) continue;
                best = k;
                bestSqr = sqr;
            }
            return best;
        }

        static bool InSight(Kart k, Vector3 centre) =>
            !Physics.Linecast(centre + Vector3.up * SightHeight, k.Physics.Body.position + Vector3.up * SightHeight,
                k.Physics.GroundMask, QueryTriggerInteraction.Ignore);

        void Hold(float h)
        {
            var confirming = victim != null && victim.IsRemote && active - caughtAt < RemoteConfirmSeconds;
            if (!IsTangible(victim) || (!victim.Effects.Has(catchEffect) && !confirming))
            {
                held.Remove(victim);
                victim = null;
                Remove();
                return;
            }
            leash = Mathf.Max(holdDistance, leash - pullSpeed * h);
            if (!MovesHere(victim)) return;
            var body = victim.Physics.Body;
            var centre = transform.position;
            var position = body.position;
            if (ItemSweep.Unfold(centre, ref position) != null)
            {
                Remove();
                return;
            }
            var next = body.position + body.linearVelocity * h;
            var off = new Vector3(next.x - centre.x, 0f, next.z - centre.z);
            var dist = off.magnitude;
            if (dist <= leash) return;
            body.MovePosition(body.position + off * (leash / dist - 1f));
        }
    }
}
