using MHK.Modding;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>Combined modifiers of a kart's active status effects, as <see cref="KartEffects"/> last aggregated them.</summary>
    public struct StatusModifiers
    {
        /// <summary>Speed and acceleration multipliers always apply during the first 2 % of an effect.</summary>
        const float ModifierGraceProgress = 0.02f;
        /// <summary>Screen overlays fade out over this last share of their effect.</summary>
        const float OverlayFadeShare = 0.4f;

        public float acceleration, maxSpeed, steering, grip, scale, gravity, opacity, verticalScale, damageDealt, damageTaken;
        /// <summary>Signed oil slick strength. Positive swings the nose right and the rear left.</summary>
        public float fishtail;
        /// <summary>Fastest active visual spin, in degrees per second.</summary>
        public float spinSpeed;
        public bool controlsLocked, steeringInverted, shielded, burned, frozen, forceThrottle, throttleBlocked, itemUseBlocked;
        public bool ghost, runOver, hidden, wheelsHidden, glitched, starred;
        /// <summary>An effect holds the kart in the air too (<see cref="StatusEffectDefinition.fallsWhileHeld"/> is off).</summary>
        public bool hangs;
        /// <summary>
        /// A powerup hit is running (spun out, shot down, frozen, shrunk...). The owner's buffs (shield, blue light) and
        /// slipping on oil or soap (<see cref="StatusEffectDefinition.IsSlip"/>) do not count.
        /// </summary>
        public bool affectedByPowerup;
        /// <summary>An effect ploughs through karts (<see cref="StatusEffectDefinition.ploughsThrough"/>).</summary>
        public bool plough;
        /// <summary>
        /// Highest <see cref="StatusEffectDefinition.propKnockSpeed"/> of the effects that knock props
        /// (<see cref="StatusEffectDefinition.knocksProps"/> or ploughsThrough) in m/s, 0 when none does.
        /// </summary>
        public float propKnockSpeed;
        /// <summary>Contact burst of the active effect that drives through track machinery, null when none does.</summary>
        public GameObject hazardBurst;
        public Color screenOverlay;
        /// <summary>Strongest <see cref="StatusEffectDefinition.modelTint"/> of the active effects, alpha 0 = none.</summary>
        public Color modelTint;
        /// <summary>
        /// An effect speeds the kart up (max speed or acceleration multiplier above 1, or a forward impulse), whatever its
        /// speed gate. Arms <see cref="KartPhysicsProfile.boostOverspeedDecay"/>.
        /// </summary>
        public bool speedBoost;

        /// <summary>No effect active: every multiplier 1, every flag off, no overlay.</summary>
        public static StatusModifiers Identity => new()
        {
            acceleration = 1f, maxSpeed = 1f, steering = 1f, grip = 1f, scale = 1f, gravity = 1f, opacity = 1f,
            verticalScale = 1f, damageDealt = 1f, damageTaken = 1f, screenOverlay = new Color(0, 0, 0, 0),
            modelTint = new Color(1, 1, 1, 0),
        };

        /// <summary>
        /// Adds one active effect. <paramref name="forwardSpeedOriginal"/> (original m/s) gates the speed multipliers by
        /// <see cref="StatusEffectDefinition.modifiersMinSpeed"/>.
        /// </summary>
        public void Accumulate(KartEffects.ActiveEffect e, float forwardSpeedOriginal)
        {
            var d = e.Definition;
            if (forwardSpeedOriginal >= d.modifiersMinSpeed || e.Progress < ModifierGraceProgress)
            {
                acceleration *= d.accelerationMultiplier;
                maxSpeed *= d.maxSpeedMultiplier;
            }
            speedBoost |= d.maxSpeedMultiplier > 1f || d.accelerationMultiplier > 1f || d.forwardImpulse > 0f;
            steering *= d.steeringMultiplier;
            grip *= d.gripMultiplier;
            if (d.fishtail > 0f)
            {
                // One cycle per second, starting with a kick even on a short patch of oil.
                var swing = d.fishtail * Mathf.Cos(2f * Mathf.PI * e.Elapsed);
                if (Mathf.Abs(swing) > Mathf.Abs(fishtail)) fishtail = swing;
            }
            if (d.Spins)
            {
                var rate = d.spinTurnsPerSecond > 0f ? d.spinTurnsPerSecond : Core.GameRoot.Instance.Config.spinTurnsPerSecond;
                spinSpeed = Mathf.Max(spinSpeed, 360f * rate);
            }
            scale *= d.scaleMultiplier;
            gravity *= d.gravityMultiplier;
            opacity = Mathf.Min(opacity, d.opacity);
            ghost |= d.ghost || d.hideKart;
            hidden |= d.hideKart && e.Elapsed >= d.hideDelay;
            runOver |= d.runOver;
            controlsLocked |= d.lockControls;
            steeringInverted |= d.invertSteering;
            shielded |= d.blocksHostileEffects;
            burned |= d.burnVisual;
            if (d.modelTint.a > modelTint.a) modelTint = d.modelTint;
            wheelsHidden |= d.hideWheels;
            glitched |= d.glitchVisual;
            starred |= d.starVisual;
            plough |= d.ploughsThrough;
            if (d.hazardBurst != null) hazardBurst = d.hazardBurst;
            if (d.ploughsThrough || d.knocksProps) propKnockSpeed = Mathf.Max(propKnockSpeed, d.propKnockSpeed);
            if (d.HoldsKart)
            {
                controlsLocked = frozen = true;
                hangs |= !d.fallsWhileHeld;
            }
            affectedByPowerup |= e.Usage != 0 && d.hostile && !d.IsSlip;
            forceThrottle |= d.forceThrottle;
            throttleBlocked |= d.blockThrottle;
            itemUseBlocked |= d.blocksItemUse;
            verticalScale *= d.verticalScale;
            damageDealt *= d.damageDealtMultiplier;
            damageTaken *= d.damageTakenMultiplier;
            AccumulateOverlay(d, e);
        }

        void AccumulateOverlay(StatusEffectDefinition d, KartEffects.ActiveEffect e)
        {
            var fade = Mathf.Clamp01(e.Duration > 0f ? e.TimeLeft / (e.Duration * OverlayFadeShare) : 1f);
            var o = new Color(d.screenOverlay.r, d.screenOverlay.g, d.screenOverlay.b, d.screenOverlay.a * fade);
            if (o.a > screenOverlay.a) screenOverlay = o;
        }
    }
}
