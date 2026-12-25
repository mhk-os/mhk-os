using System.Collections.Generic;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>A driver that players can pick, with its model, animations and voice.</summary>
    [CreateAssetMenu(menuName = "MHK/Content/Character", fileName = "Character")]
    public class CharacterDefinition : ContentDefinition
    {
        [Header("Visuals")]
        [Tooltip("Model of the driver without a kart. Its origin is the point that sits on the seat.")]
        public GameObject driverPrefab;
        [Tooltip("Multiplies the size of the driver model.")]
        public float modelScale = 1f;
        [Tooltip("Square picture of the driver for menus. Leave it empty to use the icon.")]
        public Texture2D portrait;

        /// <summary>The portrait, or the icon if there is none.</summary>
        public Texture2D Portrait => portrait != null ? portrait : Icon;
        [Tooltip("Cosmetics the driver wears until the player picks others, such as its usual hat. Other drivers can wear " +
                 "them too.")]
        public List<CosmeticDefinition> ownCosmetics = new();

        /// <summary>The driver's usual cosmetic for a slot, null if there is none.</summary>
        public CosmeticDefinition OwnCosmetic(CosmeticSlot slot)
        {
            foreach (var cosmetic in ownCosmetics)
                if (cosmetic != null && cosmetic.slot == slot) return cosmetic;
            return null;
        }

        [Tooltip("Moves every hat on this driver, in metres. X is right, Y is up and Z is forward. Use it when hats don't sit " +
                 "right on the head.")]
        public Vector3 hatOffset;
        [Tooltip("Tilts every hat on this driver, in degrees. Positive values lean it back.")]
        public float hatTilt;
        [Tooltip("Multiplies the size of every hat on this driver. Hats already fit the width of the head at 1.")]
        [Min(0.1f)] public float hatScale = 1f;

        [Header("Seat")]
        [Tooltip("Distance in metres from the driver's origin forward to its hands in the driving pose. The game slides the " +
                 "driver on the seat a little so its hands reach the wheel. 0 turns this off.")]
        public float handReach;
        [Tooltip("Moves the driver on the seat, in metres. X is right, Y is up and Z is forward.")]
        public Vector3 seatOffset;

        [Header("Without a kart")]
        [Tooltip("The driver can race without a kart, for example because it is a vehicle. If Default Kart is empty, it " +
                 "races without one by default.")]
        public bool racesWithoutKart;
        [Tooltip("Moves the driver when it races without a kart, in metres. Use it to put the model on the ground.")]
        public Vector3 noKartOffset;
        [Tooltip("Multiplies the size of the driver model when it races without a kart. Model Scale isn't used then.")]
        public float noKartScale = 1f;
        [Tooltip("Box around the driver when it races without a kart, in metres. Held items and effects are attached to its " +
                 "front, top or back. A size of 0 uses the kart's collision box.")]
        public Bounds noKartMounts;

        /// <summary>True if the driver races without a kart model when <paramref name="kart"/> is picked.</summary>
        public bool RacesBareOn(KartDefinition kart) => racesWithoutKart && (kart == null || kart.kartPrefab == null);

        [Header("Gameplay")]
        [Tooltip("Kart the driver uses until the player picks one.")]
        public KartDefinition defaultKart;
        [Tooltip("Item this driver gets from special item boxes. Leave it empty for a random item.")]
        public PowerupDefinition specialPowerup;

        [Header("Animation")]
        [Tooltip("Animation clips of the driver. If one is missing, the game plays a similar one.")]
        public List<CharacterAnimBinding> animations = new();

        [Header("Audio")]
        [Tooltip("Voice lines of the driver.")]
        public List<CharacterVoiceBinding> voices = new();

        const int MaxFallbackDepth = 16;

        /// <summary>The role to play when there is no clip for <paramref name="role"/>. False if there is no such role.</summary>
        public static bool TryGetFallback(CharacterAnimRole role, out CharacterAnimRole fallback)
        {
            fallback = role switch
            {
                CharacterAnimRole.Accelerate or CharacterAnimRole.Brake or CharacterAnimRole.Backward
                    or CharacterAnimRole.TurnLeft or CharacterAnimRole.TurnRight
                    or CharacterAnimRole.LookLeft or CharacterAnimRole.LookRight or CharacterAnimRole.Shake => CharacterAnimRole.Drive,
                CharacterAnimRole.Drive or CharacterAnimRole.Respawn or CharacterAnimRole.Start
                    or CharacterAnimRole.Win or CharacterAnimRole.Lose or CharacterAnimRole.EngineOnly => CharacterAnimRole.Idle,
                CharacterAnimRole.BackwardTurnLeft => CharacterAnimRole.TurnLeft,
                CharacterAnimRole.BackwardTurnRight => CharacterAnimRole.TurnRight,
                CharacterAnimRole.ShoutLeft => CharacterAnimRole.LookLeft,
                CharacterAnimRole.ShoutRight => CharacterAnimRole.LookRight,
                CharacterAnimRole.CollideFront or CharacterAnimRole.ShotDown or CharacterAnimRole.JumpLanding
                    or CharacterAnimRole.PowerFail or CharacterAnimRole.Dizzy or CharacterAnimRole.Shocked => CharacterAnimRole.Shake,
                CharacterAnimRole.CollideBack or CharacterAnimRole.CollideLeft or CharacterAnimRole.CollideRight => CharacterAnimRole.CollideFront,
                CharacterAnimRole.Drop or CharacterAnimRole.Burning or CharacterAnimRole.Crushed => CharacterAnimRole.ShotDown,
                CharacterAnimRole.PowerStart => CharacterAnimRole.Accelerate,
                _ => role,
            };
            return fallback != role;
        }

        /// <summary>Finds the clip for a role, or for one of its fallbacks. False if there is none.</summary>
        public bool TryResolve(CharacterAnimRole role, out CharacterAnimBinding binding) => TryResolve(animations, role, out binding);

        public static bool TryResolve(IReadOnlyList<CharacterAnimBinding> animations, CharacterAnimRole role, out CharacterAnimBinding binding)
        {
            binding = default;
            if (animations == null) return false;
            var current = role;
            for (var depth = 0; depth < MaxFallbackDepth; depth++)
            {
                for (var i = 0; i < animations.Count; i++)
                {
                    if (animations[i].role != current || animations[i].clip == null) continue;
                    binding = animations[i];
                    return true;
                }
                if (!TryGetFallback(current, out current)) break;
            }
            return false;
        }

        /// <summary>Picks a random clip for a voice line, null if the character has none.</summary>
        public AudioClip GetVoice(CharacterVoice voice)
        {
            foreach (var v in voices)
            {
                if (v.voice == voice && v.clips != null && v.clips.Length > 0)
                    return v.clips[Random.Range(0, v.clips.Length)];
            }
            return null;
        }
    }
}
