using UnityEngine;

namespace MHK.Modding
{
    /// <summary>Where a cosmetic sits on the driver. A driver wears one cosmetic per slot.</summary>
    /// <remarks>Assets store the numbers, so keep them.</remarks>
    public enum CosmeticSlot
    {
        /// <summary>On the head.</summary>
        Hat = 0,
        /// <summary>On the back, such as a cape or a backpack.</summary>
        Body = 1,
    }

    /// <summary>
    /// A hat or back item that any driver can wear. It doesn't affect the race, and the game fits it to every driver.
    /// </summary>
    [CreateAssetMenu(menuName = "MHK/Content/Cosmetic", fileName = "Cosmetic")]
    public class CosmeticDefinition : ContentDefinition
    {
        [Header("Model")]
        [Tooltip("Whether the driver wears it on the head or on the back.")]
        public CosmeticSlot slot;
        [Tooltip("The model, facing +Z with +Y up. Put the origin of a hat at its bottom centre and the origin of a back item " +
                 "at its top front edge. Add a Cosmetic Cloth for a cape.")]
        public GameObject prefab;
        [Tooltip("Moves the model on the driver, in metres. Negative Y sinks a hat into the head, negative Z moves a " +
                 "backpack away from the back. It scales with the model.")]
        public Vector3 offset;
        [Tooltip("Width in metres of the head or back the model was made for. The game scales it to fit each driver. 0 keeps " +
                 "its size.")]
        public float fitWidth = 0.3f;

        [Header("Colour")]
        [Tooltip("The player can pick a colour. It is multiplied with the colours of the model, so paint those parts white.")]
        public bool tintable = true;
        [Tooltip("Colour of the model until the player picks one.")]
        public Color defaultColor = Color.white;

        [Header("Unlock")]
        [Tooltip("Id of the achievement that unlocks the cosmetic. Leave it empty to make it available from the start.")]
        public string unlockAchievement;

        public bool UnlockedByDefault => string.IsNullOrEmpty(unlockAchievement);
    }
}
