using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>Something on the track that harms karts. Computer drivers steer around the ones they notice.</summary>
    public interface IPlantedHazard
    {
        Vector3 Position { get; }
        /// <summary>Distance in metres a kart's centre must keep to stay unharmed. 0 while the hazard is harmless.</summary>
        float DangerRadius { get; }
        /// <summary>Computer drivers that don't see through the disguise drive into it on purpose.</summary>
        bool LooksLikeItemBox { get; }
    }

    /// <summary>List of the hazards that are enabled in the scene.</summary>
    public static partial class PlantedHazards
    {
        /// <summary>Value of <see cref="Modding.PowerupDefinition.family"/> that marks a fake item box.</summary>
        public const string DecoyFamily = "decoy";

        [AutoStaticsCleanup] static readonly List<IPlantedHazard> all = new();
        public static IReadOnlyList<IPlantedHazard> All => all;

        public static void Register(IPlantedHazard hazard) => all.Add(hazard);
        public static void Unregister(IPlantedHazard hazard) => all.Remove(hazard);
    }
}
