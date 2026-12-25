using System.Collections.Generic;
using MHK.Karts;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>A kart that players can pick, with its model, physics and engine sound.</summary>
    [CreateAssetMenu(menuName = "MHK/Content/Kart", fileName = "Kart")]
    public class KartDefinition : ContentDefinition
    {
        /// <summary>Id of the kart without a model, used by drivers with <see cref="CharacterDefinition.racesWithoutKart"/>.</summary>
        public const string NoKartId = "game.kart.none";

        public bool IsNoKart => Id == NoKartId;

        [Tooltip("Model of the kart. Add a Kart Model component to it to mark the wheels and the seat.")]
        public GameObject kartPrefab;
        [Tooltip("How the kart drives. Leave it empty for the game's default.")]
        public KartPhysicsProfile physics;
        [Tooltip("Multiplies the size of the kart model.")]
        public float modelScale = 1f;
        [Tooltip("Raise this when you change something that affects lap times, such as the physics or the size. Older " +
                 "records with the kart then stop counting.")]
        [Min(1)] public int contentVersion = 1;
        [Tooltip("Animations of the kart model. They play together with the driver's.")]
        public List<CharacterAnimBinding> animations = new();

        [Header("Menu stats")]
        [Tooltip("Speed bar in the kart menu.")]
        [Range(0, 1)] public float speedRating = 0.5f;
        [Tooltip("Acceleration bar in the kart menu.")]
        [Range(0, 1)] public float accelerationRating = 0.5f;
        [Tooltip("Handling bar in the kart menu.")]
        [Range(0, 1)] public float handlingRating = 0.5f;

        [Header("Audio")]
        [Tooltip("Looping engine sound. Leave it empty to use the one from the content pack.")]
        public AudioClip engineLoop;
        [Tooltip("Pitch of the Engine Loop at the lowest (X) and highest (Y) engine speed.")]
        public Vector2 enginePitchRange = new(0.6f, 1.6f);
    }
}
