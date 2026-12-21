using UnityEngine;

namespace MHK.Modding
{
    /// <summary>Required online behavior, even when a platform build lost the corresponding prefab component.</summary>
    public enum ContactCapability : byte
    {
        Auto, Ram, Shrink, Guard,
    }

    /// <summary>An item: what it spawns when used, how it is held and how often item boxes give it.</summary>
    [CreateAssetMenu(menuName = "MHK/Content/Powerup", fileName = "Powerup")]
    public class PowerupDefinition : ContentDefinition
    {
        [Tooltip("Spawned when the powerup is used. Must carry a PowerupBehaviour component.")]
        public GameObject usePrefab;
        [Tooltip("Online contact behavior required by this item. Auto derives it from the use prefab and its effects. " +
                 "Set this explicitly to block a race if a build is missing the required behavior.")]
        public ContactCapability requiredContact;
        [Tooltip("Shown on the kart while the item is held, including between charges (optional).")]
        public GameObject heldPrefab;
        [Tooltip("Where heldPrefab is attached, its own local position is added. Use-prefabs that animate the held " +
                 "item (hammer swing, spike-strip drop) start from the same point.")]
        public HeldMount heldMount = HeldMount.Top;
        [Min(1)] public int charges = 1;
        [Tooltip("Charges in battles instead of charges, 0 = the same as charges (MHK Extra hammer: 1 instead of 3, so " +
                 "its swings cannot be chained to drain health).")]
        [Min(0)] public int battleCharges;
        [Tooltip("Seconds after a use before the next charge of this item can be used (0 = none). Pressing fire " +
                 "earlier does nothing, the HUD shows the item dimmed meanwhile.")]
        [Min(0)] public float useCooldown;
        [Tooltip("Excluded from random item boxes (still usable by scripts/mods).")]
        public bool excludeFromItemBoxes;
        [Tooltip("Random item boxes give it in battles only, never in races (health items: health only matters in battles).")]
        public bool battleOnly;
        [Tooltip("Relative weight among enabled powerups at each position: 0 = leader, 1 = last. Battles and solo races use 0.5. Zero weight prevents a draw at that position.")]
        public AnimationCurve weightByPosition = AnimationCurve.Constant(0, 1, 1);
        public PowerupAiUsage aiUsage = PowerupAiUsage.OffensiveForward;
        public AudioClip useSound;
        [Tooltip("Gameplay family (e.g. 'hole', 'homing', 'boost'). 'decoy' marks fake item boxes, which computer drivers may see through.")]
        public string family;

        /// <summary>Item box pick weight at race position <paramref name="positionFraction"/> (0 = leader, 1 = last).</summary>
        public float WeightFor(float positionFraction) =>
            excludeFromItemBoxes ? 0f : Mathf.Max(0f, weightByPosition.Evaluate(Mathf.Clamp01(positionFraction)));
    }
}
