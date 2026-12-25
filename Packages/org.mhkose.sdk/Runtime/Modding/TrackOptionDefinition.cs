using System;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// One choice of a Track Modifier, such as night or rain, and the rules it brings. Tracks offer it through a Track Overlay.
    /// </summary>
    [CreateAssetMenu(menuName = "MHK/Content/Track Option", fileName = "TrackOption")]
    public class TrackOptionDefinition : ContentDefinition
    {
        [Tooltip("Id of the Track Modifier this option belongs to, for example core.time.")]
        public string modifierId;
        [Tooltip("Position among the options of the modifier, lowest first.")]
        public int order;
        [Tooltip("What the option changes on every track that offers it.")]
        public TrackOptionRules rules = new();
    }

    /// <summary>What a track option changes about the race. The rules of all selected options are combined.</summary>
    [Serializable]
    public class TrackOptionRules
    {
        [Tooltip("The track is driven the other way round.")]
        public bool reverse;
        [Tooltip("Karts start with their headlights on.")]
        public bool headlights;
        [Tooltip("Lights up the windows, lamps and signs of the track. They are found by the names of their materials.")]
        public bool lightsUp;
        [Tooltip("Multiplies tyre grip wherever there is no roof over the track. 1 changes nothing.")]
        [Range(0.2f, 1f)] public float outdoorGrip = 1f;
        [Tooltip("How wet the ground looks wherever there is no roof over it. 0 is dry. Grip is set by Outdoor Grip.")]
        [Range(0f, 1f)] public float wetness;
        [Tooltip("Turns an arena into a race circuit. Races on the arena always use this option. The overlay should block " +
                 "the side paths.")]
        public bool circuit;
        [Tooltip("Mirrors the race left to right, steering included. The HUD stays the same.")]
        public bool mirror;

        public void Combine(TrackOptionRules other)
        {
            if (other == null) return;
            reverse |= other.reverse;
            headlights |= other.headlights;
            lightsUp |= other.lightsUp;
            circuit |= other.circuit;
            mirror |= other.mirror;
            outdoorGrip *= other.outdoorGrip;
            wetness = Mathf.Max(wetness, other.wetness);
        }
    }
}
