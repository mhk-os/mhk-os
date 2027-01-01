using System.Collections.Generic;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// Something that happens to a kart for a while, such as a boost, a shield or a hit. Powerups and track hazards apply it.
    /// </summary>
    [CreateAssetMenu(menuName = "MHK/Content/Status Effect", fileName = "StatusEffect")]
    public class StatusEffectDefinition : ContentDefinition
    {
        [Header("Reaction")]
        [Tooltip("Effect this one is based on, usually one of the shared core.reaction effects. Every value you don't " +
                 "change here is copied from it. Leave it empty for a standalone effect.")]
        public StatusEffectDefinition reaction;
        [Tooltip("Fields that keep their value here when the reaction changes. The Inspector fills this list as you edit. " +
                 "Right-click a field to go back to the reaction's value.")]
        public List<string> overrides = new();

        [Header("Timing")]
        [Tooltip("How long the effect lasts, in seconds.")]
        public float duration = 2f;
        [Tooltip("Lasts as long as the driver's Character Animation. Duration is used when the driver has no clip for it.")]
        public bool durationFromAnimation;
        [Tooltip("Applying the effect again restarts its timer. When off, a second copy runs alongside the first.")]
        public bool refreshOnReapply = true;
        [Tooltip("Only one exclusive buff can run on a kart. A new one ends the one before it.")]
        public bool exclusiveBuff;

        [Header("Driving modifiers")]
        [Tooltip("Multiplies the engine's pull. 1 changes nothing.")]
        public float accelerationMultiplier = 1f;
        [Tooltip("Multiplies the kart's top speed. 1 changes nothing.")]
        public float maxSpeedMultiplier = 1f;
        [Tooltip("Acceleration Multiplier and Max Speed Multiplier only work above this forward speed in m/s. " +
                 "It grows with the speed of the engine class.")]
        public float modifiersMinSpeed;
        [Tooltip("Multiplies how far the wheels turn. 1 changes nothing.")]
        public float steeringMultiplier = 1f;
        [Tooltip("Multiplies tyre grip. 1 changes nothing, lower values make the kart slide.")]
        public float gripMultiplier = 1f;
        [Tooltip("How strongly the kart's tail swings from side to side on the ground, even without steering. 0 turns it off.")]
        [Range(0f, 1f)] public float fishtail;
        [Tooltip("Forward speed in m/s added once when the effect starts. It grows with the speed of the engine class.")]
        public float forwardImpulse;
        [Tooltip("Pushes the kart sideways out of the attacker's path at this speed in m/s or faster. 0 turns it off.")]
        [Min(0f)] public float sideKnockSpeed;
        [Tooltip("Share of the kart's horizontal speed that is left when the effect starts. 0 stops it, 1 changes nothing.")]
        public float velocityRetain = 1f;
        [Tooltip("How quickly the kart loses horizontal speed while the effect runs, per second. 0 turns it off.")]
        public float velocityDamping;
        [Tooltip("Brings the kart to its top speed at once when the effect starts. A kart that is already faster keeps its speed.")]
        public bool snapToTopSpeed;

        [Header("Control")]
        [Tooltip("The driver can't control the kart while the effect runs.")]
        public bool lockControls;
        [Tooltip("Keeps the throttle fully open.")]
        public bool forceThrottle;
        [Tooltip("Ignores the throttle. Steering still works.")]
        public bool blockThrottle;
        [Tooltip("The driver can't use items while the effect runs.")]
        public bool blocksItemUse;
        [Tooltip("Swaps left and right steering.")]
        public bool invertSteering;
        [Tooltip("Holds the kart in place while the effect runs. The Shot Down, Burning, Crushed and Drop animations " +
                 "always do this.")]
        public bool freezeKart;
        [Tooltip("A held kart that was hit in the air falls to the ground. When off, it hangs where it was hit.")]
        public bool fallsWhileHeld;
        /// <summary>
        /// The kart is held in place, either by <see cref="freezeKart"/> or because the animation is a knock-out. Read this
        /// one in physics and visuals, since <see cref="freezeKart"/> misses the knock-outs.
        /// </summary>
        public bool HoldsKart => freezeKart || (useCharacterAnimation && characterAnimation.IsKnockout());
        [Tooltip("Any value above 0 spins the kart model until the effect ends. This is only visual, so add Lock Controls " +
                 "if the driver should lose control too.")]
        public float spinTurns;
        public bool Spins => spinTurns > 0f;
        [Tooltip("Full turns per second while the kart model spins. 0 uses the game's default speed.")]
        [Min(0f)] public float spinTurnsPerSecond;
        [Tooltip("Upward speed in m/s added once when the effect starts.")]
        public float upwardImpulse;
        [Tooltip("Puts the kart back on the track when the effect runs out.")]
        public bool respawnOnEnd;
        [Tooltip("How far behind its last safe point the kart comes back, in metres. Used with Respawn On End.")]
        public float respawnBackDistance = 15f;
        /// <summary>The shared fall reaction or the game's drop effect. It plays <see cref="ContentPack.fallSound"/> when a pack has one.</summary>
        public bool IsFall => Id == Karts.KartReactions.Fall || (Core.GameRoot.Instance != null && Core.GameRoot.Instance.Config.dropEffect == this);
        /// <summary>The shared slip reaction or an effect based on it.</summary>
        public bool IsSlip
        {
            get
            {
                for (var d = this; d != null; d = d.reaction)
                    if (d.Id == Karts.KartReactions.Slip) return true;
                return false;
            }
        }
        [Tooltip("Ends the effect whenever the kart respawns. Without this, a hostile effect keeps running after a respawn.")]
        public bool endOnRespawn;
        [Tooltip("Multiplies gravity on the kart. 1 changes nothing, lower values make jumps longer.")]
        public float gravityMultiplier = 1f;
        [Tooltip("Effect the kart gets when it lands from a jump while this one runs. Small hops don't count.")]
        public StatusEffectDefinition landingEffect;
        [Tooltip("Ends the effect when the kart lands from a jump. Small hops don't count.")]
        public bool endOnLanding;

        [Header("Protection")]
        [Tooltip("Works as a shield. Hostile effects can't start on the kart while this one runs.")]
        public bool blocksHostileEffects;
        [Tooltip("Marks the effect as a hit. Shields block it and it costs health in battles.")]
        public bool hostile = true;
        [Tooltip("Takes away the item the kart is holding.")]
        public bool dropsHeldItem;
        [Tooltip("Ends the kart's buffs, such as a boost or a shield. Only works on hostile effects.")]
        public bool cancelsBuffs;
        [Tooltip("Hits with Cancels Buffs don't end this buff.")]
        public bool survivesHits;
        [Tooltip("The kart passes through other karts, loose props, hazards and dropped items, and nothing can hit or target " +
                 "it. It still drives on the track.")]
        public bool ghost;
        [Tooltip("Other karts drive through this kart, for example while it is flattened. Items and hazards can still hit it.")]
        public bool runOver;
        [Tooltip("Makes the kart invisible after Hide Delay. It can't be hit from the start of the effect, as with Ghost.")]
        public bool hideKart;
        [Tooltip("Seconds until Hide Kart makes the kart invisible.")]
        public float hideDelay;

        [Header("Health (used in battles)")]
        [Tooltip("Health the kart loses when another kart or a track hazard hits it with this effect. -1 uses the game's default.")]
        public int damage = -1;
        [Tooltip("Health the kart gets back when the effect starts.")]
        public int heal;
        [Tooltip("Multiplies the damage this kart deals to others. 1 changes nothing.")]
        public float damageDealtMultiplier = 1f;
        [Tooltip("Multiplies the damage this kart takes. 1 changes nothing.")]
        public float damageTakenMultiplier = 1f;

        [Header("Size")]
        [Tooltip("Multiplies the size of the kart. 1 changes nothing.")]
        public float scaleMultiplier = 1f;
        [Tooltip("Multiplies the height of the kart model. Anything below 1 counts as squashed and plays the squash sound.")]
        public float verticalScale = 1f;
        /// <summary>
        /// The effect flattens the kart. It plays <see cref="ContentPack.squashSound"/> unless <see cref="ownSquashSound"/> is set.
        /// </summary>
        public bool Squashes => verticalScale < 1f;

        [Header("Aura")]
        [Tooltip("Effect given to every other kart that comes within Aura Radius. Leave it empty for no aura.")]
        public StatusEffectDefinition auraEffect;
        [Tooltip("Reach of the Aura Effect in metres.")]
        public float auraRadius = 2f;
        [Tooltip("The kart drives through other karts and knocks loose props away. Items and hazards still hit it unless " +
                 "Blocks Hostile Effects or Hazard Burst is set too.")]
        public bool ploughsThrough;
        [Tooltip("The kart knocks loose props out of its way. It still bumps into other karts.")]
        public bool knocksProps;
        [Tooltip("Speed in m/s at which knocked props fly off, on top of the kart's speed.")]
        public float propKnockSpeed = 8f;
        [Tooltip("Lets the kart drive through moving hazards such as stompers, and spawns this prefab where it hits one. " +
                 "Leave it empty to keep hazards solid.")]
        public GameObject hazardBurst;

        [Header("Presentation")]
        [Tooltip("Prefab attached to the kart while the effect runs.")]
        public GameObject attachedVfxPrefab;
        [Tooltip("Attaches the prefab to the kart model, so it tilts, spins and squashes with it. When off, it only follows the kart.")]
        public bool attachToVisual;
        [Tooltip("Side of the kart the Attached Vfx Prefab sits on. The prefab's position is added to it.")]
        public HeldMount attachMount = HeldMount.Origin;
        [Tooltip("Opacity of the kart and driver while the effect runs. 1 is solid.")]
        [Range(0f, 1f)] public float opacity = 1f;
        [Tooltip("Plays the Character Animation when the effect starts.")]
        public bool useCharacterAnimation = true;
        [Tooltip("Animation of the driver and kart. It is held until the effect ends if the kart is held or its controls are locked.")]
        public CharacterAnimRole characterAnimation = CharacterAnimRole.ShotDown;
        [Tooltip("Sound played once when the effect starts. Falls and squashes play the sound from the content pack if there is one.")]
        public AudioClip applySound;
        [Tooltip("Plays Apply Sound when the effect squashes the kart, even if the content pack has a squash sound.")]
        public bool ownSquashSound;
        [Tooltip("Warning sound played shortly before the effect runs out. Expiring Sound Lead sets how early.")]
        public AudioClip expiringSound;
        [Tooltip("How many seconds before the end the Expiring Sound plays.")]
        public float expiringSoundLead = 3f;
        [Tooltip("Sound played when the effect runs out. It stays silent when the effect is cancelled early.")]
        public AudioClip endSound;
        [Tooltip("Colour laid over the screen of the affected player. It fades out towards the end. Alpha 0 turns it off.")]
        public Color screenOverlay = new(1, 1, 1, 0);
        [Tooltip("Makes the kart model look burnt.")]
        public bool burnVisual;
        [Tooltip("Colour the kart and driver are tinted with. Alpha sets the strength and 0 turns it off. Burn Visual hides the tint.")]
        public Color modelTint = new(1, 1, 1, 0);
        [Tooltip("Hides the wheels of the kart model. The kart drives as before.")]
        public bool hideWheels;
        [Tooltip("The kart model flickers and tears like a broken TV picture. The driver looks normal.")]
        public bool glitchVisual;
        [Tooltip("Kart and driver flash in rainbow colours.")]
        public bool starVisual;
        [Tooltip("Makes the kart body bob up and down. This is only visual.")]
        public BodyBob bodyBob = new();
        [Tooltip("Prefab spawned at the kart when the effect runs out. Nothing spawns when the effect is cancelled early.")]
        public GameObject endVfxPrefab;
        [Tooltip("Widens the camera's view by up to this many degrees. The full amount is reached at the kart's normal top speed.")]
        public float cameraFovBoost;
    }
}
