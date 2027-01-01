using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Gives a status effect to karts that drive over it. Put it in a track scene, or on a use prefab with a
    /// <see cref="PlacementPowerup"/> that drops or throws it.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Hazard Trap")]
    public class HazardTrap : PowerupBehaviour, IPlantedHazard
    {
        const float TriggerHeight = 2f;
        const float MinCloseTime = 0.01f;

        [Tooltip("Status effect given to a kart that drives into the hazard.")]
        [SerializeField] StatusEffectDefinition effect;
        [Tooltip("Horizontal distance in metres at which a kart's centre is hit. Not used with Hit Model Footprint.")]
        [SerializeField] float radius = 1.2f;
        [Tooltip("Hits every kart whose chassis touches the hazard's model seen from above. Use it for long or flat models.")]
        [SerializeField] bool hitModelFootprint;
        [Tooltip("Number of hits before the hazard disappears. 0 means no limit.")]
        [SerializeField] int maxHits = 1;
        [Tooltip("Seconds until the hazard disappears on its own. 0 means never.")]
        [SerializeField] float lifetime = 60f;
        [Tooltip("Seconds after landing before the hazard can hit a kart. With 0 it hits at once.")]
        [SerializeField] float armDelay;
        [Tooltip("Seconds the model takes to grow to full size after landing.")]
        [SerializeField] float growTime;
        [Tooltip("Seconds the model takes to shrink away after the last hit. With 0 it vanishes at once.")]
        [SerializeField] float closeTime;
        [Tooltip("Effect prefab spawned at the hazard each time it hits a kart.")]
        [SerializeField] GameObject triggerVfx;
        [Tooltip("Seconds before the hazard can hit the same kart again.")]
        [SerializeField] float rehitCooldown = 2f;
        [Tooltip("Makes computer drivers take the hazard for an item box and drive into it, unless they see through the trick. " +
                 "Powerups of the family 'decoy' always do this.")]
        [SerializeField] bool looksLikeItemBox;

        [Header("Sounds")]
        [Tooltip("Loop played while the hazard lies on the track.")]
        [SerializeField] Audio.LoopSound idleLoop = new();
        [Tooltip("Played when the hazard becomes active after its Arm Delay.")]
        [SerializeField] AudioClip armSound;
        [Tooltip("Played when a kart drives into the hazard.")]
        [SerializeField] AudioClip triggerSound;
        [Tooltip("Played when the kart is protected and refuses the effect. If empty, Trigger Sound plays.")]
        [SerializeField] AudioClip refusedSound;
        [Tooltip("Played when the hazard disappears because its lifetime ran out.")]
        [SerializeField] AudioClip expireSound;

        float age, activeAge, closing = -1f;
        int hits;
        Kart lastVictim;
        float lastHitAge = float.NegativeInfinity;
        Vector3 baseScale;
        Vector2 footprintCentre, footprintHalfSize;
        bool hasFootprint, footprintMeasured;
        bool armed;
        Effects.EffectLoopSound loop;

        public Vector3 Position => transform.position;
        public float DangerRadius => closing >= 0f || InFlight ? 0f : HitRadius;
        public bool LooksLikeItemBox => looksLikeItemBox || (Context.definition != null && Context.definition.family == PlantedHazards.DecoyFamily);

        float HitRadius
        {
            get
            {
                if (!hasFootprint) return radius;
                var s = transform.lossyScale;
                return new Vector2(footprintCentre.x * s.x, footprintCentre.y * s.z).magnitude
                       + new Vector2(footprintHalfSize.x * s.x, footprintHalfSize.y * s.z).magnitude;
            }
        }

        protected override void OnLaunch()
        {
            baseScale = transform.localScale;
            if (growTime > 0f) transform.localScale = Vector3.zero;
        }

        void OnEnable() => PlantedHazards.Register(this);

        void OnDisable()
        {
            PlantedHazards.Unregister(this);
            Effects.EffectLoopSound.Stop(ref loop);
        }

        void Start()
        {
            if (baseScale == Vector3.zero) baseScale = transform.localScale;
        }

        protected override void Step(float dt)
        {
            age += dt;
            if (TickClosing(dt) || TickLifetime() || InFlight) return;
            if (loop == null) loop = Effects.EffectLoopSound.Play(gameObject, idleLoop);
            if (!footprintMeasured) MeasureFootprint();
            if (TickArming(dt)) HitKartsInRange();
        }

        bool TickClosing(float dt)
        {
            if (closing < 0f) return false;
            closing += dt;
            transform.localScale = baseScale * Mathf.Clamp01(1f - closing / Mathf.Max(MinCloseTime, closeTime));
            if (closing >= closeTime) Remove();
            return true;
        }

        bool TickLifetime()
        {
            if (lifetime <= 0 || age <= lifetime) return false;
            Despawn(null, transform.position, expireSound);
            return true;
        }

        bool TickArming(float dt)
        {
            activeAge += dt;
            if (growTime > 0f) transform.localScale = baseScale * Mathf.Clamp01(activeAge / growTime);
            if (activeAge < armDelay) return false;
            if (!armed)
            {
                armed = true;
                PlaySfx(armSound, transform.position);
            }
            return true;
        }

        void HitKartsInRange()
        {
            var p = transform.position;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (OwnerImmune(k) || k.Effects.Ghost) continue;
                if (k == lastVictim && age - lastHitAge < rehitCooldown) continue;
                if (!InHitArea(k, p)) continue;
                Trigger(k);
                if (maxHits > 0 && hits >= maxHits)
                {
                    UsedUp();
                    return;
                }
            }
        }

        bool InHitArea(Kart k, Vector3 p)
        {
            var d = k.transform.position - p;
            if (Mathf.Abs(d.y) > TriggerHeight) return false;
            d.y = 0;
            return hasFootprint ? TouchesFootprint(k) : d.sqrMagnitude <= radius * radius;
        }

        void Trigger(Kart k)
        {
            hits++;
            lastVictim = k;
            lastHitAge = age;
            var landed = HitKart(k, effect);
            PowerupFx.Spawn(triggerVfx, transform.position, !landed && refusedSound != null ? refusedSound : triggerSound, soundVolume);
        }

        protected internal override float NetHitReach => HitRadius;

        protected internal override void OnNetHit(Kart victim)
        {
            if (closing >= 0f || InFlight || (victim == lastVictim && age - lastHitAge < rehitCooldown)) return;
            hits++;
            lastVictim = victim;
            lastHitAge = age;
            PowerupFx.Spawn(triggerVfx, transform.position, triggerSound, soundVolume);
            if (maxHits > 0 && hits >= maxHits) UsedUp();
        }

        void UsedUp()
        {
            Effects.EffectLoopSound.Stop(ref loop);
            if (closeTime > 0f) closing = 0f;
            else Vanish();
        }

        void MeasureFootprint()
        {
            var s = transform.lossyScale;
            if (hitModelFootprint && (s.x == 0f || s.z == 0f)) return;
            footprintMeasured = true;
            if (!hitModelFootprint) return;
            var toLocal = transform.worldToLocalMatrix;
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = -min;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!BoundsUtil.ModelSpace(r, out var space)) continue;
                var b = r.localBounds;
                var m = toLocal * space;
                for (var i = 0; i < 8; i++)
                {
                    var c = m.MultiplyPoint3x4(BoundsUtil.Corner(b, i));
                    min = Vector2.Min(min, new Vector2(c.x, c.z));
                    max = Vector2.Max(max, new Vector2(c.x, c.z));
                }
            }
            if (min.x > max.x) return;
            footprintCentre = (min + max) * 0.5f;
            footprintHalfSize = (max - min) * 0.5f;
            hasFootprint = true;
        }

        bool TouchesFootprint(Kart k)
        {
            var chassis = k.Physics.Chassis;
            if (chassis == null) return false;
            var t = transform;
            var s = t.lossyScale;
            var a1 = FlatAxis(t.right);
            var a2 = FlatAxis(t.forward);
            var ca = t.TransformPoint(new Vector3(footprintCentre.x, 0f, footprintCentre.y));
            var ha = new Vector2(footprintHalfSize.x * Mathf.Abs(s.x), footprintHalfSize.y * Mathf.Abs(s.z));
            var kt = chassis.transform;
            var ks = kt.lossyScale;
            var b1 = FlatAxis(kt.right);
            var b2 = FlatAxis(kt.forward);
            var cb = kt.TransformPoint(chassis.center);
            var hb = new Vector2(chassis.size.x * 0.5f * Mathf.Abs(ks.x), chassis.size.z * 0.5f * Mathf.Abs(ks.z));
            var d = new Vector2(cb.x - ca.x, cb.z - ca.z);
            return Within(a1) && Within(a2) && Within(b1) && Within(b2);

            bool Within(Vector2 axis) =>
                Mathf.Abs(Vector2.Dot(d, axis)) <= ha.x * Mathf.Abs(Vector2.Dot(a1, axis)) + ha.y * Mathf.Abs(Vector2.Dot(a2, axis))
                                                  + hb.x * Mathf.Abs(Vector2.Dot(b1, axis)) + hb.y * Mathf.Abs(Vector2.Dot(b2, axis));
        }

        static Vector2 FlatAxis(Vector3 v)
        {
            var f = GeometryUtil.FlatNormalized(v, Vector3.right);
            return new Vector2(f.x, f.z);
        }
    }
}
