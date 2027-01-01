using MHK.Modding;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>What all active status effects of a kart change together.</summary>
    public struct StatusModifiers
    {
        const float ModifierGraceProgress = 0.02f;
        const float OverlayFadeShare = 0.4f;

        public float acceleration, maxSpeed, steering, grip, scale, gravity, opacity, verticalScale, damageDealt, damageTaken;
        /// <summary>Strength of an oil slick. Positive swings the nose to the right.</summary>
        public float fishtail;
        /// <summary>Degrees per second.</summary>
        public float spinSpeed;
        public bool controlsLocked, steeringInverted, shielded, burned, frozen, forceThrottle, throttleBlocked, itemUseBlocked;
        public bool ghost, runOver, hidden, wheelsHidden, glitched, starred;
        /// <summary>An effect also holds the kart in the air.</summary>
        public bool hangs;
        /// <summary>A hit is running. Buffs and slipping on oil or soap do not count.</summary>
        public bool affectedByPowerup;
        public bool plough;
        /// <summary>Speed in metres per second at which props are knocked away, 0 when no effect does that.</summary>
        public float propKnockSpeed;
        /// <summary>Burst shown when the kart drives through a hazard. Null when no effect allows that.</summary>
        public GameObject hazardBurst;
        public Color screenOverlay;
        /// <summary>Alpha is the strength of the tint, 0 without one.</summary>
        public Color modelTint;
        /// <summary>An effect speeds the kart up, even if the kart is still too slow for it to act.</summary>
        public bool speedBoost;

        public static StatusModifiers Identity => new()
        {
            acceleration = 1f, maxSpeed = 1f, steering = 1f, grip = 1f, scale = 1f, gravity = 1f, opacity = 1f,
            verticalScale = 1f, damageDealt = 1f, damageTaken = 1f, screenOverlay = new Color(0, 0, 0, 0),
            modelTint = new Color(1, 1, 1, 0),
        };

        /// <summary>Takes the speed without the speed scale of the engine class.</summary>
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
