using MHK.Karts;
using MHK.Modding;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Explodes when it lands or touches a kart, and hits every kart around it. Add a <see cref="PlacementPowerup"/> to
    /// throw it.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Explosive Charge")]
    public class ExplosiveCharge : PowerupBehaviour
    {
        const float SmokeLinger = 3f;
        const float MinSmokeDuration = 0.05f;
        const float MinPushDistance = 0.01f;

        [Header("Trigger")]
        [Tooltip("Distance in metres at which a kart sets off the flying charge.")]
        [SerializeField] float contactRadius = 1.4f;
        [Tooltip("How fast the Model tumbles in flight, in degrees per second around each axis.")]
        [SerializeField] Vector3 flightSpin = new(360f, 90f, 0f);
        [Tooltip("Child with the model that tumbles in flight. If empty, nothing tumbles.")]
        [SerializeField] Transform model;

        [Header("Blast")]
        [Tooltip("Distance in metres from the blast within which karts get the Hit Effect.")]
        public float hitRadius = 3f;
        [Tooltip("Status effect given to karts close to the blast.")]
        [SerializeField] StatusEffectDefinition hitEffect;
        [Tooltip("Distance in metres from the blast within which karts outside the Hit Radius get the Splash Effect.")]
        [SerializeField] float splashRadius = 6f;
        [Tooltip("Status effect given to karts further from the blast.")]
        [SerializeField] StatusEffectDefinition splashEffect;
        [Tooltip("Speed in m/s at which splashed karts are pushed away. It fades to 0 at the Splash Radius.")]
        [SerializeField] float splashPush = 8f;
        [Tooltip("Speed in m/s at which splashed karts are thrown up. It fades to 0 at the Splash Radius.")]
        [SerializeField] float splashLift = 3f;
        [Tooltip("Largest height difference in metres between the blast and a kart it affects.")]
        [SerializeField] float blastHeight = 3f;
        [Tooltip("Optional prefab left on the ground below the blast, usually one with a Fire Ring.")]
        [SerializeField] GameObject groundFire;

        [Header("Presentation")]
        [Tooltip("Effect prefab spawned at the blast.")]
        [SerializeField] GameObject explosionVfx;
        [Tooltip("Second effect prefab spawned at the blast, for flying pieces.")]
        [SerializeField] GameObject debrisVfx;
        [Tooltip("Particle prefab for the smoke left behind.")]
        [SerializeField] GameObject smokeVfx;
        [Tooltip("Seconds during which new smoke appears.")]
        [SerializeField] float smokeSeconds = 1.2f;
        [Tooltip("Height in metres above the blast at which the effects are spawned.")]
        [SerializeField] float vfxHeight = 0.6f;
        [Tooltip("Played at the blast.")]
        [SerializeField] AudioClip explosionSound;
        [Tooltip("Height in metres by which karts within the Splash Radius shake. This is only visual. 0 means no shaking.")]
        [SerializeField] float quakeAmplitude = 0.25f;
        [Tooltip("Seconds the shaking lasts.")]
        [SerializeField] float quakeDuration = 0.5f;
        [Tooltip("Number of hops per second while a kart shakes.")]
        [SerializeField] float quakeFrequency = 6f;
        [Tooltip("Speed in m/s at which the shaking spreads outwards. With 0 all karts shake at once.")]
        [SerializeField] float quakeWaveSpeed = 25f;
        [Tooltip("Share of the hop height lost by the end of the shaking.")]
        [SerializeField, Range(0f, 1f)] float quakeDecay = 0.8f;

        bool exploded, swept;

        /// <summary>The hit radius in metres, or the radius of the fire it leaves when that is larger.</summary>
        public float HitReach => groundFire != null && groundFire.TryGetComponent<FireRing>(out var fire) ? Mathf.Max(hitRadius, fire.radius) : hitRadius;

        protected override void OnLaunch()
        {
            if (model == null) model = transform;
            swept = TryGetComponent<PlacementPowerup>(out _);
        }

        void Update()
        {
            if (!exploded && !HasLanded && model != null && model != transform) model.Rotate(flightSpin * Time.deltaTime, Space.Self);
        }

        protected override void Step(float dt)
        {
            if (exploded || Owner == null) return;
            if (HasLanded) Explode(transform.position);
            else if (!swept) TryContact(transform.position, transform.position);
        }

        protected internal override float NetHitReach => splashRadius;

        protected internal override void OnNetHit(Kart victim)
        {
            if (!exploded && Owner != null) Explode(SimulatedPosition);
        }

        internal bool TryContact(Vector3 from, Vector3 to)
        {
            if (exploded || Owner == null) return false;
            var delta = to - from;
            var lengthSq = delta.sqrMagnitude;
            var best = float.PositiveInfinity;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (OwnerImmune(k) || !IsTangible(k)) continue;
                var point = k.transform.position;
                var t = Core.GeometryUtil.SegmentT(point, from, delta, lengthSq, 1e-8f, 0f);
                if (t >= best || (point - (from + delta * t)).sqrMagnitude > contactRadius * contactRadius) continue;
                best = t;
            }
            if (float.IsPositiveInfinity(best)) return false;
            Explode(from + delta * best);
            return true;
        }

        void Explode(Vector3 at)
        {
            exploded = true;
            SpawnBlastFx(at);
            PlaySfx(explosionSound, at);
            if (quakeAmplitude > 0f) KartQuake.Shake(at, splashRadius, quakeDuration, quakeAmplitude, quakeFrequency, quakeWaveSpeed, quakeDecay);
            var karts = Kart.All;
            for (var i = karts.Count - 1; i >= 0; i--)
            {
                var k = karts[i];
                if (!IsTangible(k) || OwnerImmune(k)) continue;
                AffectKart(k, at);
            }
            if (groundFire != null) PowerupFx.SpawnAndLaunch(groundFire, at, Quaternion.identity, Context);
            Vanish();
        }

        void SpawnBlastFx(Vector3 at)
        {
            var vfxPos = at + Vector3.up * vfxHeight;
            PowerupFx.Spawn(explosionVfx, vfxPos);
            PowerupFx.Spawn(debrisVfx, vfxPos);
            if (smokeVfx != null) SpawnSmoke(vfxPos);
        }

        void SpawnSmoke(Vector3 at)
        {
            var smoke = PowerupFx.Instantiate(smokeVfx, at, Quaternion.identity);
            foreach (var ps in smoke.GetComponentsInChildren<ParticleSystem>())
            {
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = false;
                main.duration = Mathf.Max(MinSmokeDuration, smokeSeconds);
                ps.Play(false);
            }
            Destroy(smoke, smokeSeconds + SmokeLinger);
        }

        void AffectKart(Kart k, Vector3 at)
        {
            var d = k.transform.position - at;
            if (Mathf.Abs(d.y) > blastHeight) return;
            var flat = new Vector3(d.x, 0f, d.z);
            var dist = flat.magnitude;
            if (dist <= hitRadius)
            {
                KartReactions.Apply(k, hitEffect, Owner, -1f, Usage);
            }
            else if (dist <= splashRadius && KartReactions.Apply(k, splashEffect, Owner, -1f, Usage) && MovesHere(k))
            {
                var fade = 1f - Mathf.InverseLerp(hitRadius, splashRadius, dist);
                var away = dist > MinPushDistance ? flat / dist : Vector3.zero;
                k.Physics.Body.linearVelocity += away * (splashPush * fade) + Vector3.up * (splashLift * fade);
            }
        }
    }
}
