using System;
using System.Collections.Generic;
using MHK.Modding;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Modding.Import
{
    /// <summary>Extra scale for one track, for exports whose tracks use other units than the karts.</summary>
    [Serializable]
    public class TrackScaleOverride
    {
        [Tooltip("Track id from its track.json.")]
        public string trackId;
        [Tooltip("Multiplies the general Scale for this track.")]
        public float scale = 1f;
    }

    /// <summary>Position and rotation of the sun for one track, used in place of the values from the export.</summary>
    [Serializable]
    public class TrackSunOverride
    {
        [Tooltip("Track id from its track.json.")]
        public string trackId;
        [Tooltip("Position of the sun relative to the Lighting object.")]
        public Vector3 position;
        [Tooltip("Rotation of the sun relative to the Lighting object. The light shines along its forward axis.")]
        public Quaternion rotation = Quaternion.identity;
    }

    /// <summary>What an item box with a fixed item gives.</summary>
    [Serializable]
    public class FixedItemMapping
    {
        [Tooltip("Item type from the track's item spawns, without the \"fixed:\" in front.")]
        public string type;
        [Tooltip("Id of the powerup or status effect that the box gives. A status effect is applied on contact, and @special gives the character's special item.")]
        public string contentId;
        [Tooltip("Item box prefab for this type. Empty uses the default item box.")]
        public GameObject prefab;
    }

    /// <summary>The default kart of one character.</summary>
    [Serializable]
    public class CharacterKartMapping
    {
        [Tooltip("Character id from its character.json.")]
        public string characterId;
        [Tooltip("Kart the character drives when the player does not pick one. It can be a kart of the base game.")]
        public KartDefinition kart;
    }

    /// <summary>
    /// Settings for importing an export folder into a mod pack. Select the asset and run MHK > Modding > Import Export
    /// Folder to import again.
    /// </summary>
    [CreateAssetMenu(menuName = "MHK/Modding/Export Import Settings", fileName = "ImportSettings")]
    public class ExportImportSettings : ScriptableObject
    {
        [Tooltip("Absolute path of the folder with the converted files.")]
        public string exportFolder;
        [Tooltip("Content pack that gets the imported content. The files are saved in the folder of the pack.")]
        public ContentPack pack;

        [Header("What")]
        [Tooltip("Import the tracks of the export folder.")]
        public bool tracks = true;
        [Tooltip("Import the characters of the export folder.")]
        public bool characters = true;
        [Tooltip("Import the karts of the export folder.")]
        public bool karts = true;
        [Tooltip("Import only the track, character or kart with this id. Empty imports everything.")]
        public string onlyId;
        [Tooltip("Merge new files with identical ones in the pack and shrink the imported animations and meshes after the import. Other files of the pack stay as they are.")]
        public bool optimizeAfterImport = true;

        [Header("Scale")]
        [Tooltip("Scale of all models and positions. 1 keeps the size from the export.")]
        public float scale = 1f;
        [Tooltip("Extra scale for single tracks.")]
        public List<TrackScaleOverride> trackScales = new();

        [Header("Tracks")]
        [Tooltip("Item box for spawns with a random item. Empty uses the SDK's item box.")]
        public GameObject itemBoxPrefab;
        [Tooltip("Item boxes for spawns that always give the same item.")]
        public List<FixedItemMapping> fixedItems = new();
        [Tooltip("Number of laps when the export does not say.")]
        [Min(1)] public int defaultLaps = 3;
        [Tooltip("Width in metres of racing line nodes without a width.")]
        public float defaultPathWidth = 10f;
        [Tooltip("Racing line nodes wider than this many times their neighbours are narrowed to match them. This fixes wrong widths where routes split. 0 turns it off.")]
        [Min(0f)] public float widthSpikeFactor = Tracks.TrackPathTools.DefaultWidthSpikeFactor;
        [Tooltip("Lighting settings of the track scenes. Empty uses the SDK's settings.")]
        public LightingSettings lightingSettings;
        [Tooltip("Physics material of ground that karts drive on. Empty uses the SDK's material.")]
        public PhysicsMaterial groundMaterial;
        [Tooltip("Physics material of walls. Empty uses the SDK's material.")]
        public PhysicsMaterial wallMaterial;
        [Tooltip("Multiplies the ambient light from the export. Old games usually need more than 1 to look right.")]
        public float ambientScale = 3f;
        [Tooltip("Multiplies the brightness of the sun and the fill lights.")]
        public float lightScale = 1.3f;
        [Tooltip("Multiplies the brightness of the fill lights once more. They cast no shadows.")]
        public float fillScale = 1f;
        [Tooltip("Darkness of the sun's shadows. 0 means no shadow and 1 is black.")]
        [Range(0f, 1f)] public float sunShadowStrength = 0.5f;
        [Tooltip("Karts respawn when they fall this many metres below the lowest visible part of the track. Only used when the export has no respawn height.")]
        public float killDepth = 15f;
        [Tooltip("Id of the status effect that speed pads give.")]
        public string boostPadEffectId;
        [Tooltip("Id of the status effect that karts have while they are on a slippery area. Empty leaves these areas out.")]
        public string slickEffectId;
        [Tooltip("Id of the status effect that crushers and other moving hazards give to a kart they hit.")]
        public string crushEffectId;
        [Tooltip("Id of the status effect for karts caught in areas that squash, such as closing doors. Empty uses Crush Effect Id.")]
        public string squashEffectId;
        [Tooltip("Crushers and hazards affect a kart on any touch, even when the export says they only hit from above.")]
        public bool crushersAsTriggers;
        [Tooltip("Moving walls without a hazard crush karts they come down on. They use Crush Effect Id.")]
        public bool movingWallsCrush;
        [Tooltip("A kart in the air falls and respawns when there is no ground within this many metres below it. The value is multiplied by the scale of the track. 0 turns it off.")]
        [Min(0f)] public float fallDepth;
        [Tooltip("Sun positions and rotations for single tracks. They are kept when the track is imported again.")]
        public List<TrackSunOverride> sunOverrides = new();
        [Tooltip("Volume of ambient sounds that have none in the export.")]
        [Range(0f, 1f)] public float ambienceVolume = 0.6f;
        [Tooltip("Distance in metres up to which an ambient sound has full volume. Only used when the export has none.")]
        public float ambienceMinDistance = 2f;
        [Tooltip("Distance in metres beyond which an ambient sound is silent. Only used when the export has none.")]
        public float ambienceMaxDistance = 25f;
        [Tooltip("Kart physics changes that every imported track gets.")]
        public TrackPhysicsSettings trackPhysics = new();
        [Tooltip("Collision triangles with an edge longer than this many metres are split, because very large ones cause physics problems. 0 turns it off.")]
        public float maxCollisionEdge = 100f;
        [Tooltip("Split large visible meshes into smaller parts after the import, so parts outside the view are not drawn.")]
        public bool chunkLargeMeshes = true;
        [Tooltip("Log a message when the racing line crosses the finish line more than this many metres from its centre.")]
        [Min(0f)] public float finishLineReportDistance = 3f;
        [Tooltip("Alternative routes that bypass less than this share of the lap are left out.")]
        [Range(0f, 1f)] public float minRouteBypass = 0.01f;
        [Tooltip("Alternative routes that bypass more than this share of the lap are left out.")]
        [Range(0f, 1f)] public float maxRouteBypass = 0.5f;
        [Tooltip("Movement energy below which loose props stop being simulated until something hits them.")]
        [Min(0f)] public float dynamicPropSleepThreshold = 0.1f;

        [Header("Track fallbacks (no export value)")]
        [Tooltip("Ambient colour when the export has none.")]
        public Color defaultAmbient = new(0.4f, 0.4f, 0.4f);
        [Tooltip("Direction in which the sun shines when the export has none.")]
        public Vector3 defaultSunDirection = new(0.3f, -0.8f, 0.5f);
        [Tooltip("Fog density when the export has none. It is adjusted to the scale of the track.")]
        public float defaultFogDensity = 0.002f;
        [Tooltip("Distance in metres at which fog starts when the export has none. It is multiplied by the scale of the track.")]
        public float defaultFogStart = 50f;
        [Tooltip("Distance in metres at which fog is full when the export has none. It is multiplied by the scale of the track.")]
        public float defaultFogEnd = 600f;
        [Tooltip("Distance in metres up to which the race camera draws when the export has none. It is multiplied by the scale of the track.")]
        public float defaultFarClip = 1000f;

        [Header("Characters")]
        [Tooltip("Default kart of characters that are not listed in Character Karts. It can be a kart of the base game.")]
        public KartDefinition defaultKart;
        [Tooltip("Default karts for single characters.")]
        public List<CharacterKartMapping> characterKarts = new();
        [Tooltip("Path in the character model to its own wheels, for characters that have wheels themselves. These parts stay even when the export hides them. Empty for ordinary drivers.")]
        public string characterWheelRoot;
        [Tooltip("Size of imported characters. A size in the character's own file wins.")]
        public float characterScale = 1f;
        [Tooltip("Path of the portrait file inside the export folder, for characters whose own file names none. {0} stands for the character's id without the pack name. Empty means no portrait.")]
        public string portraitPattern;
        [Tooltip("Path of the preview file inside the export folder, for tracks whose own file names none. {0} stands for the track's id without the pack name. Empty means no preview.")]
        public string previewPattern;

        /// <summary>The general scale multiplied by the track's extra scale.</summary>
        public float TrackScale(string trackId)
        {
            foreach (var t in trackScales)
                if (t != null && t.trackId == trackId) return scale * t.scale;
            return scale;
        }

        public KartDefinition KartFor(string characterId)
        {
            foreach (var m in characterKarts)
                if (m != null && m.characterId == characterId && m.kart != null) return m.kart;
            return defaultKart;
        }

        /// <summary>
        /// Fills empty asset fields with the SDK's defaults and saves the settings when that changed something.
        /// </summary>
        public void ApplyDefaultAssets()
        {
            if (!(Fill(ref itemBoxPrefab, SdkPaths.ItemBoxPrefab) | Fill(ref lightingSettings, SdkPaths.TrackLighting) |
                  Fill(ref groundMaterial, SdkPaths.TrackGroundMaterial) | Fill(ref wallMaterial, SdkPaths.TrackWallMaterial)))
                return;
            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssetIfDirty(this);
        }

        static bool Fill<T>(ref T field, string path) where T : UnityEngine.Object
        {
            if (field != null) return false;
            field = AssetDatabase.LoadAssetAtPath<T>(path);
            return field != null;
        }

        [ContextMenu("Import")]
        void ImportNow() => ExportFolderImporter.Import(this);
    }
}
