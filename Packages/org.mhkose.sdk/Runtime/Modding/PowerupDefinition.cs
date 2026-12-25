using UnityEngine;

namespace MHK.Modding
{
    /// <summary>What an item must do on contact with other karts in online races.</summary>
    public enum ContactCapability : byte
    {
        [Tooltip("Worked out from the item's prefab and effects.")] Auto,
        [Tooltip("Hits karts that come close to the user.")] Ram,
        [Tooltip("Shrinks a kart so that others can crush it.")] Shrink,
        [Tooltip("Changes how hits affect the user, for example with a shield.")] Guard,
    }

    /// <summary>An item that karts pick up from item boxes and use.</summary>
    [CreateAssetMenu(menuName = "MHK/Content/Powerup", fileName = "Powerup")]
    public class PowerupDefinition : ContentDefinition
    {
        [Tooltip("Prefab spawned when the item is used. It needs a powerup component, such as Placement Powerup.")]
        public GameObject usePrefab;
        [Tooltip("What the item must do on contact in online races. Auto is right for most items. With any other value, " +
                 "online races won't start if the prefab doesn't do it.")]
        public ContactCapability requiredContact;
        [Tooltip("Prefab shown on the kart while it holds the item. Leave it empty to show nothing.")]
        public GameObject heldPrefab;
        [Tooltip("Side of the kart the Held Prefab sits on. The prefab's position is added to it.")]
        public HeldMount heldMount = HeldMount.Top;
        [Tooltip("How many times the item can be used before it is gone.")]
        [Min(1)] public int charges = 1;
        [Tooltip("Number of charges in battles. 0 uses Charges.")]
        [Min(0)] public int battleCharges;
        [Tooltip("Seconds the driver has to wait between two charges.")]
        [Min(0)] public float useCooldown;
        [Tooltip("Random item boxes never give this item.")]
        public bool excludeFromItemBoxes;
        [Tooltip("Random item boxes only give this item in battles.")]
        public bool battleOnly;
        [Tooltip("How likely item boxes give this item, compared to other items. Time 0 is the leader and 1 is last place. " +
                 "Battles use 0.5. A weight of 0 means never.")]
        public AnimationCurve weightByPosition = AnimationCurve.Constant(0, 1, 1);
        [Tooltip("When computer drivers use the item, if the game can't tell from its prefab.")]
        public PowerupAiUsage aiUsage = PowerupAiUsage.OffensiveForward;
        [Tooltip("Sound played at the kart when the item is used.")]
        public AudioClip useSound;
        [Tooltip("Set this to decoy for fake item boxes, so computer drivers can sometimes see through them. Other values " +
                 "have no effect.")]
        public string family;

        /// <summary>Item box weight at a race position from 0 (leader) to 1 (last).</summary>
        public float WeightFor(float positionFraction) =>
            excludeFromItemBoxes ? 0f : Mathf.Max(0f, weightByPosition.Evaluate(Mathf.Clamp01(positionFraction)));
    }
}
