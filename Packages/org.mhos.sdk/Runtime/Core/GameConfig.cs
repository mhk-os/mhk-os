using System;
using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>Game-wide settings, loaded from Resources/GameConfig.</summary>
    [CreateAssetMenu(menuName = "MHK/Game Config", fileName = "GameConfig")]
    public class GameConfig : ScriptableObject
    {
        [Header("Prefabs")]
        [Tooltip("Kart without a visible model. The model comes from the kart's content.")]
        public GameObject kartRootPrefab;
        [Tooltip("Physics of karts without their own profile. It is also the reference for the top speeds of the engine classes.")]
        public KartPhysicsProfile defaultPhysics;
        [Tooltip("Sign above an online racer whose character or kart is not installed.")]
        public GameObject unknownContentMarker;
        [Tooltip("Stars around the head of a dizzy driver. Empty shows none.")]
        public GameObject dizzyStars;

        [Header("Loading")]
        [Tooltip("Loading screen shown while scenes load.")]
        public UI.LoadingScreen loadingScreen;

        [Header("Branding")]
        [Tooltip("Logo on the title and loading screens. When empty the title screen shows the game's name as text.")]
        public Texture2D gameLogo;

        [Header("User interface")]
        [Tooltip("Blurs the picture behind the glass plates of the menus. When empty the plates are gray.")]
        public Shader uiGlassShader;
        [Tooltip("Messages for unlocked achievements. Give the panel the highest sorting order so they show above " +
                 "other screens. Empty shows none.")]
        public UI.AchievementToasts achievementToasts;

        [Header("Rendering")]
        [Tooltip("Current lit shader for sky domes and wet drivers from older mods. When empty they keep their own shader.")]
        public Shader litShader;
        [Tooltip("Shows the view of a linked camera in a portal. When empty the portal keeps its own material.")]
        public Shader portalShader;
        [Tooltip("Draws the panorama of regional skies at endless distance.")]
        public Shader horizonShader;
        [Tooltip("HD water, used when the player turns it on. When empty tracks keep their own water.")]
        public Shader waterShader;
        [Tooltip("Tiling normal map for the waves of the HD water.")]
        public Texture2D waterWaves;
        [Tooltip("Stripes of static around a jammed kart. When empty only the kart model glitches.")]
        public Shader glitchStaticShader;

        [Header("Audio mix")]
        [Tooltip("Volume of all sound effects, multiplied by the player's volume settings.")]
        [Range(0f, 1f)] public float sfxMixGain = 0.55f;
        [Tooltip("Volume of all music, multiplied by the track's own volume and the player's settings.")]
        [Range(0f, 1f)] public float musicMixGain = 0.75f;

        [Header("Simulation")]
        [Tooltip("Physics steps per second. Karts are tuned for the default, so changing it alters how they drive.")]
        public int physicsHz = 60;
        [Tooltip("Gravity during races in metres per second squared.")]
        public float gravity = 19.62f;
        [Tooltip("How strongly offroad ground slows karts down. Raise it together with Drive Torque Scale to keep the same slowdown.")]
        public float offroadResistance = 0.3f;
        [Tooltip("How quickly a kart in the air turns its nose towards its flight direction while the player isn't " +
                 "steering. 0 turns this off.")]
        [Min(0f)] public float airHeadingAlign = 2.5f;
        [Tooltip("How far steering bends the flight of a kart in the air, in degrees per second. 0 turns this off.")]
        [Min(0f)] public float airSteerRate = 25f;
        [Tooltip("Multiplies the engine torque of every kart, so higher values reach top speed sooner. Top speed stays the same.")]
        [Min(0.1f)] public float driveTorqueScale = 2f;
        [Tooltip("Masses of loose props on tracks. Heavier props slow down a kart that hits them.")]
        public Race.PropMassSettings propMass = new();

        [Header("Kart visuals")]
        [Tooltip("How far the driver and kart lean into bends.")]
        public KartDriverAnimation.TurnPoseSettings kartTurnPose = new();
        [Tooltip("Turns per second of a kart that spins out. A status effect can set its own speed.")]
        [Min(0.5f)] public float spinTurnsPerSecond = 6f;

        [Header("Race")]
        [Tooltip("Length of the countdown in seconds.")]
        public float countdownSeconds = 3.999f;
        [Tooltip("Seconds left on the countdown between which pressing the throttle gives a power start.")]
        public Vector2 powerStartWindow = new(0.8f, 1.2f);
        [Tooltip("The throttle is ignored while more than this many seconds are left on the countdown.")]
        public float powerStartIgnoreAbove = 2.7f;
        public StatusEffectDefinition powerStartEffect;
        public StatusEffectDefinition powerFailEffect;
        [Tooltip("Most karts in a local race, including the player.")]
        public int maxRacers = 51;
        [Tooltip("Championship points for each place, starting with the winner. Places without an entry get 0.")]
        public int[] championshipPoints = { 10, 8, 6, 4, 2, 1, 0 };
        [Tooltip("Seconds the race goes on after the player finishes.")]
        public float finishGraceSeconds = 4f;
        [Tooltip("Seconds of driving backwards before the wrong way sign shows.")]
        public float wrongWaySeconds = 2f;

        [Header("Items")]
        public float itemBoxRespawnSeconds = 3f;
        [Tooltip("Shortest time in seconds before an item box comes back in a battle.")]
        [Min(0f)] public float battleItemBoxRespawnSeconds = 30f;
        [Tooltip("A new item replaces the one a kart holds. When off, karts with an item drive through item boxes.")]
        public bool itemBoxReplacesHeld = true;
        [Tooltip("Using an item ends the active exclusive effect.")]
        public bool usingItemCancelsBuffs = true;
        [Tooltip("Seconds the item roulette spins after a pickup. 0 gives the item at once.")]
        public float itemRouletteSeconds;
        [Tooltip("Seconds a new item needs in a battle before it can be used.")]
        [Min(0f)] public float battleItemLoadSeconds = 2f;
        [Tooltip("Seconds a hazard spares the kart that placed it.")]
        [Min(0f)] public float ownerHazardImmunity = 1f;

        [Header("Respawn")]
        [Tooltip("Effect on a kart that falls off the track, before it respawns.")]
        public StatusEffectDefinition dropEffect;
        [Tooltip("Metres behind the last safe point at which a kart respawns.")]
        public float respawnBackDistance = 15f;
        [Tooltip("Metres of road a kart needs to reach jump speed before a gap. Karts respawn at least this far " +
                 "back, and computer drivers go full throttle from here.")]
        public float gapRunUp = 60f;
        [Tooltip("Metres above the ground at which a kart respawns.")]
        public float respawnDropHeight = 1.4f;
        [Tooltip("Metres to move further back when another kart is on the respawn point.")]
        public float respawnOccupiedStep = 4f;
        [Tooltip("A respawn point is taken when another kart is closer than this many metres.")]
        public float respawnClearRadius = 2.5f;
        public float respawnProtectionSeconds = 0.7f;

        [Header("Battle")]
        public int maxHealth = 100;
        [Tooltip("Health a hit by an item or hazard costs. A status effect can set its own damage.")]
        public int defaultHitDamage = 10;
        [Tooltip("Seconds between the last knockout and the results.")]
        public float eliminationGraceSeconds = 3f;
        [Tooltip("Opacity of eliminated karts that drive on as ghosts online. 1 is solid.")]
        [Range(0.05f, 1f)] public float ghostKartOpacity = 0.4f;
        [Tooltip("Ids of the powerups that eliminated ghost karts can get. The server has the same list, so change both.")]
        public string[] ghostPowerupIds = { "mhk3.soap_cannon", "mhk2.turbo_can", "tincan.turbooil", "mhkt.oil", "mhke.water_bomb" };

        [Header("Time trial ghosts")]
        [Tooltip("Opacity of time trial ghosts. 1 is solid.")]
        [Range(0.05f, 1f)] public float ghostOpacity = 0.45f;
        [Tooltip("Most ghosts in one time trial, including the player's own best.")]
        [Min(1)] public int maxGhosts = 50;
        [Tooltip("Number of ghosts near the camera that show animations and effects. Others only drive.")]
        [Min(1)] public int ghostDetailCount = 8;
        [Tooltip("Seconds a ghost is recorded after the finish line.")]
        [Min(0f)] public float ghostTailSeconds = 3f;
        [Tooltip("Distance in metres up to which ghosts show their name. 0 hides the names.")]
        [Min(0f)] public float ghostTagDistance = 80f;
        [Tooltip("Minimap colour of a ghost.")]
        public Color ghostMinimapColor = new(0.75f, 0.92f, 1f, 0.95f);
        [Tooltip("Minimap size of a ghost. 1 is the size of a kart's dot.")]
        [Min(0f)] public float ghostMinimapSize = 0.85f;
        [Tooltip("Minimap colour of the ghost watched in a replay.")]
        public Color ghostSpectatedMinimapColor = new(0.2f, 0.92f, 0.25f, 1f);
        [Tooltip("Seconds a ghost stays after its recording ends before it fades out.")]
        [Min(0f)] public float ghostFadeDelaySeconds = 0.5f;
        [Tooltip("Seconds a replay goes on after the recording ends.")]
        [Min(0f)] public float replayEndSeconds = 1f;

        [Header("Difficulty")]
        [Tooltip("Engine classes from 50cc to 250cc.")]
        public DifficultySettings[] difficulties =
        {
            new() { label = "50cc", engineClassFactor = 1.1f, topSpeedKmh = 85f, aiPrecision = 0.55f, engineModelScale = 0.56f },
            new() { label = "100cc", engineClassFactor = 1.3f, topSpeedKmh = 95f, aiPrecision = 0.75f, engineModelScale = 0.75f },
            new() { label = "150cc", engineClassFactor = 1.5f, topSpeedKmh = 105f, aiPrecision = 0.95f },
            new() { label = "200cc", engineClassFactor = 1.7f, topSpeedKmh = 118f, aiPrecision = 0.97f, aiItemReactionTime = 1.3f, engineModelScale = 1.3f },
            new() { label = "250cc", engineClassFactor = 1.9f, topSpeedKmh = 130f, aiPrecision = 1f, aiItemReactionTime = 1.1f, engineModelScale = 1.3f, engineSparks = true },
        };
        [Tooltip("Additive particle material of the engine sparks. Empty shows none.")]
        public Material engineSparkMaterial;
        [Tooltip("Line material of the arcs around the engine. Empty uses the spark material.")]
        public Material engineArcMaterial;

        [Header("AI recovery")]
        [Tooltip("Seconds a computer driver can be stuck or off the track before it respawns.")]
        public float stuckRespawnSeconds = 4f;
        [Tooltip("A computer driver counts as stuck when it gets less than this many metres further.")]
        public float aiStuckMinProgress = 6f;
        [Tooltip("A computer driver counts as off the track when it is more than this many metres beside the road.")]
        public float aiOffRouteDistance = 10f;

        [Header("AI driving")]
        [Tooltip("How far computer drivers look ahead, in metres.")]
        public float aiLookAheadRange = 35f;
        [Tooltip("How many seconds of driving computer drivers check for walls ahead, up to the Ai Look Ahead Range.")]
        public float aiObstacleLookSeconds = 1.3f;
        [Tooltip("Braking in m/s² that computer drivers plan with for walls and slower karts. Lower values brake earlier.")]
        public float aiPlanBraking = 7f;
        [Tooltip("How careful computer drivers are in bends. Higher values make them brake for wider bends.")]
        public float aiTurnRadiusMargin = 1f;
        [Tooltip("Multiplies Ai Turn Radius Margin for the least precise drivers, so they brake earlier.")]
        public float aiImpreciseTurnMargin = 1.5f;
        [Tooltip("Share of the kart's grip that computer drivers use in bends.")]
        public float aiCornerGrip = 1.05f;
        [Tooltip("Share of the kart's full braking that computer drivers use before bends. Lower values brake earlier.")]
        [Range(0.1f, 1f)] public float aiBrakeGrip = 0.8f;
        [Tooltip("Metres the racing line of computer drivers keeps from the edges of the road.")]
        public float aiRacingLineMargin = 1.2f;
        [Tooltip("Chance that a computer driver takes an alternative route. Rolled for each route and lap.")]
        [Range(0, 1)] public float aiRouteChance = 0.5f;
        [Tooltip("Computer drivers push through loose props up to this mass in kilograms. They treat heavier ones as walls.")]
        public float aiPushableMass = 15f;
        [Tooltip("Shortest time in seconds between key changes of a computer driver.")]
        public float aiKeyMinHold = 0.05f;
        [Tooltip("Smooths the point computer drivers steer towards. It is a share of their look-ahead distance.")]
        public float aiSteerSmoothing = 0.3f;
        [Tooltip("Heading error in degrees that computer drivers ignore when they leave the racing line in a battle.")]
        public float aiSteerTolerance = 3f;
        [Tooltip("Heading error in degrees at which computer drivers stop correcting.")]
        public float aiSteerRelease = 0.75f;
        [Tooltip("Heading error in degrees at which computer drivers steer as hard as they can.")]
        public float aiSteerFullLockError = 6f;
        [Tooltip("Seconds computer drivers think ahead when they steer. Higher values let go of the key sooner.")]
        public float aiSteerDamping = 0.25f;
        [Tooltip("Slide angle in degrees at which computer drivers stop steering further into the turn.")]
        public float aiSlideAngle = 11f;
        [Tooltip("Computer drivers ignore lane changes smaller than this many metres, unless something is in the way.")]
        public float aiLaneTolerance = 0.8f;
        [Tooltip("Sideways speed in m/s at which computer drivers change lanes.")]
        public float aiLaneChangeSpeed = 3f;
        [Tooltip("Multiplies Ai Lane Change Speed when a computer driver has to dodge something.")]
        public float aiLaneUrgentFactor = 2.5f;
        [Tooltip("How many seconds before they catch a slower kart computer drivers pick a side to pass it on.")]
        public float aiPassLookSeconds = 2.5f;
        [Tooltip("Metres computer drivers keep between their kart and one beside them.")]
        public float aiPassSideGap = 0.5f;

        [Header("AI items")]
        [Tooltip("Shortest time in seconds a computer driver keeps an item. It can use it sooner when an item box is " +
                 "close or a missile is coming.")]
        public float aiItemMinHoldSeconds = 3f;
        [Tooltip("Computer drivers use their item at least this many metres before the next group of item boxes.")]
        public float aiItemUseBeforeBoxes = 15f;
        [Tooltip("Item boxes closer together than this many metres count as one group.")]
        public float aiItemBoxClusterGap = 25f;

        [Header("AI battle")]
        [Tooltip("Battle skill of computer drivers for each engine class, in the same order as Difficulties.")]
        public BattleAiSettings[] battleAi =
        {
            new() { decisionInterval = 0.8f, huntRange = 35f, aggression = 0.35f, aimLead = 0.3f },
            new() { decisionInterval = 0.5f, huntRange = 45f, aggression = 0.6f, aimLead = 0.65f },
            new() { decisionInterval = 0.3f, huntRange = 55f, aggression = 0.85f, aimLead = 1f },
            new() { decisionInterval = 0.25f, huntRange = 60f, aggression = 0.9f, aimLead = 1f },
            new() { decisionInterval = 0.2f, huntRange = 65f, aggression = 0.95f, aimLead = 1f },
        };
        [Tooltip("Metres computer drivers may leave the road in a battle on a circuit.")]
        public float aiBattleOffroadLeash = 8f;
        [Tooltip("Metres computer drivers may leave the line of an arena. The floor of an arena is wider than its line.")]
        public float aiBattleArenaLeash = 40f;
        [Tooltip("How far computer drivers check for obstacles in a battle, in metres.")]
        public float aiBattleLookRange = 22f;
        [Tooltip("Computer drivers drive straight at opponents closer than this many metres and follow the road to " +
                 "others. In arenas they always drive straight.")]
        public float aiBattleDirectRange = 45f;
        [Tooltip("Shortest distance in metres to the next spot a computer driver roams to in an arena. The longest is twice as far.")]
        public float aiBattleWanderRadius = 30f;
        [Tooltip("Share of top speed at which computer drivers take sharp turns in a battle.")]
        [Range(0.1f, 1f)] public float aiBattleTurnSpeedShare = 0.5f;
        [Tooltip("Steepest offroad ground in degrees that computer drivers drive onto in a battle.")]
        [Range(5f, 50f)] public float aiBattleMaxSlope = 20f;
        [Tooltip("Longest time in seconds a computer driver keeps an item in a battle.")]
        [Min(1f)] public float aiBattleItemMaxHoldSeconds = 15f;

        [NonSerialized] float[] speedScaleCache;

        /// <summary>Power start, power fail and drop effects, in that order.</summary>
        public IEnumerable<StatusEffectDefinition> RaceEffects
        {
            get
            {
                yield return powerStartEffect;
                yield return powerFailEffect;
                yield return dropEffect;
            }
        }

        public DifficultySettings GetDifficulty(Difficulty d) => difficulties[DifficultyIndex(d)];

        public BattleAiSettings GetBattleAi(Difficulty d) =>
            battleAi != null && battleAi.Length > 0 ? battleAi[Mathf.Clamp((int)d, 0, battleAi.Length - 1)] : new BattleAiSettings();

        /// <summary>Speed factor at which the default kart reaches the class's top speed.</summary>
        public float SpeedScale(Difficulty d)
        {
            var index = DifficultyIndex(d);
            if (speedScaleCache == null || speedScaleCache.Length != difficulties.Length) speedScaleCache = new float[difficulties.Length];
            if (speedScaleCache[index] > 0f) return speedScaleCache[index];
            if (defaultPhysics == null)
            {
                Debug.LogError("[GameConfig] defaultPhysics (reference kart) is missing: engine class speeds use the original MHK2 scale 1.");
                return 1f;
            }
            var diff = difficulties[index];
            return speedScaleCache[index] = KartPhysics.SpeedScaleFor(defaultPhysics, diff.engineClassFactor, diff.topSpeedKmh / Units.KmhPerMs, driveTorqueScale);
        }

        /// <summary>Call it when the asset changed, because it stays loaded between play sessions in the editor.</summary>
        public void ClearCaches() => speedScaleCache = null;

        int DifficultyIndex(Difficulty d) => Mathf.Clamp((int)d, 0, difficulties.Length - 1);

        void OnValidate() => ClearCaches();
    }
}
