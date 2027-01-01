using System;
using System.Collections.Generic;
using MHK.Core;
using UnityEngine;

namespace MHK.Attract
{
    /// <summary>How the main menu shows its background race.</summary>
    public enum AttractMode
    {
        [Tooltip("Shows only the neutral background. No race is loaded.")]
        Off,
        [Tooltip("Shows one picture of the race and then unloads it.")]
        Still,
        [Tooltip("The race runs behind the menu and the camera cuts between shots.")]
        Live,
    }

    /// <summary>Background race setup of one graphics preset.</summary>
    [Serializable]
    public struct AttractProfile
    {
        public AttractMode mode;
        [Tooltip("Karts in the race. The game's racer limit still applies.")]
        [Range(1, 51)] public int karts;
    }

    /// <summary>Background race setups per graphics preset. The Custom preset uses the tier of its shadow quality.</summary>
    [Serializable]
    public struct AttractTiers
    {
        public AttractProfile low, medium, high;

        public readonly AttractProfile For(GraphicsPreset tier) => tier switch
        {
            GraphicsPreset.Low => low,
            GraphicsPreset.Medium => medium,
            _ => high,
        };
    }

    /// <summary>
    /// Settings of the race in the main menu's background, with its camera shots and a setup per platform and graphics
    /// preset.
    /// </summary>
    [CreateAssetMenu(menuName = "MHK/Attract Settings", fileName = "AttractSettings")]
    public class AttractSettings : ScriptableObject
    {
        [Header("Director")]
        [Tooltip("Shot used while the karts wait on the grid, until the countdown ends.")]
        public AttractShot openingShot = new() { kind = AttractShotKind.Orbit, distance = 7f, height = 2.2f, speed = 18f };
        [Tooltip("Shots of the running race, picked at random by weight. The same kind does not repeat while another one fits.")]
        public List<AttractShot> shots = new();
        [Tooltip("Horizontal field of view in degrees for shots that do not set their own.")]
        [Range(30f, 120f)] public float defaultFov = 70f;
        [Tooltip("How fast the camera follows its kart. Higher values follow more tightly.")]
        [Min(0.1f)] public float followRate = 4f;
        [Tooltip("Gap in metres kept between the camera and a wall or the ground.")]
        [Min(0f)] public float wallSkin = 0.3f;
        [Tooltip("Cuts to the next shot when the kart stays hidden behind the track for this many seconds. Chase shots ignore it.")]
        [Min(0f)] public float lostSightSeconds = 0.8f;

        [Header("Race")]
        [Tooltip("Engine class and computer skill of the background race.")]
        public Difficulty difficulty = Difficulty.Hard;
        [Tooltip("Item boxes and powerups in the background race.")]
        public bool items = true;
        [Tooltip("Minutes on one track before the menu fades to another. 0 keeps one track per menu visit.")]
        [Min(0f)] public float minutesPerTrack = 5f;
        [Tooltip("Length in seconds of the fade between the neutral background and the race.")]
        [Min(0f)] public float fadeSeconds = 0.8f;
        [Tooltip("Seconds between the loading screen closing and the background race starting to load. Leaves time for the title's entry animations.")]
        [Min(0f)] public float loadDelaySeconds = 1f;
        [Tooltip("How many new materials are drawn per frame while the loaded race is still covered. Lower values avoid a long frame but take longer.")]
        [Min(1)] public int warmUpMaterialsPerFrame = 6;
        [Tooltip("Seconds of racing before the picture is taken in Still mode.")]
        [Min(0f)] public float stillAfterSeconds = 4f;
        [Tooltip("Shot used for the picture in Still mode.")]
        public AttractShot stillShot = new() { kind = AttractShotKind.Chase, view = CameraMode.Far };

        [Header("Platforms")]
        [Tooltip("Desktop setups per graphics preset.")]
        public AttractTiers desktop = new()
        {
            low = new AttractProfile { mode = AttractMode.Live, karts = 4 },
            medium = new AttractProfile { mode = AttractMode.Live, karts = 6 },
            high = new AttractProfile { mode = AttractMode.Live, karts = 8 },
        };
        [Tooltip("Phone and tablet setups per graphics preset.")]
        public AttractTiers mobile = new()
        {
            low = new AttractProfile { mode = AttractMode.Still, karts = 4 },
            medium = new AttractProfile { mode = AttractMode.Still, karts = 4 },
            high = new AttractProfile { mode = AttractMode.Live, karts = 4 },
        };
    }
}
