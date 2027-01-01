using System;
using System.Collections.Generic;
using UnityEngine;
using Application = UnityEngine.Device.Application;

namespace MHK.Core
{
    /// <summary>When the on-screen touch controls show.</summary>
    public enum TouchControlsMode { Auto, On, Off }

    /// <summary>When the player's kart accelerates by itself.</summary>
    public enum AutoAccelerateMode { Auto, On, Off }

    /// <summary>Race camera view.</summary>
    public enum CameraMode { Close, Far, Pov }

    [Serializable]
    public sealed class RacePreferences
    {
        [Serializable]
        public sealed class TrackChoice
        {
            public string trackId;
            public string variant;
            public bool singleLap;
        }

        public GameMode mode;
        public Difficulty difficulty;
        public int opponents;
        public bool slipstream;
        public RacerCollisionMode racerCollisions;
        public bool aiCosmetics;
        public int laps;
        public string cupId;
        public string trackId;
        public List<TrackChoice> tracks = new();

        public TrackChoice ChoiceFor(string id)
        {
            foreach (var choice in tracks)
                if (string.Equals(choice.trackId, id, StringComparison.OrdinalIgnoreCase)) return choice;
            return null;
        }

        public void RememberTrack(string id, string variant, bool singleLap)
        {
            trackId = id;
            var choice = ChoiceFor(id);
            if (string.IsNullOrEmpty(variant) && !singleLap)
            {
                if (choice != null) tracks.Remove(choice);
                return;
            }
            if (choice == null)
            {
                choice = new TrackChoice { trackId = id };
                tracks.Add(choice);
            }
            choice.variant = variant;
            choice.singleLap = singleLap;
        }
    }

    /// <summary>The player's settings, saved as JSON. Field names are JSON keys, so never rename them.</summary>
    [Serializable]
    public class UserSettings
    {
        const string DefaultSignature = "Player";

        public float masterVolume = 1f;
        public float musicVolume = 0.7f;
        public float sfxVolume = 1f;
        [Tooltip("Songs of the main menu in play order. When empty the menu plays the music of every pack, unless Menu Music Empty is on.")]
        public List<string> menuMusic = new();
        [Tooltip("Plays the menu songs in random order.")]
        public bool menuMusicShuffle = true;
        [Tooltip("Keeps the menu silent when Menu Music has no songs.")]
        public bool menuMusicEmpty;
        [Tooltip("Playlists for single tracks. Other tracks play their own music.")]
        public List<TrackMusic> trackMusic = new();
        public TouchControlsMode touchControls = TouchControlsMode.Auto;
        [Tooltip("Accelerates while the brake is released. Auto turns it on while the touch controls show.")]
        public AutoAccelerateMode autoAccelerate = AutoAccelerateMode.Auto;
        [Tooltip("Layout of the race screen and its touch controls.")]
        public UiLayoutSettings uiLayout = new();
        public GraphicsOptions graphics = new();
        [Tooltip("On once the player has confirmed the graphics screen at the first start.")]
        public bool graphicsChosen;
        [Tooltip("The player skipped the download of the built-in mods. The title screen then offers it again.")]
        public bool baseModsSkipped;
        public List<string> disabledPacks = new();
        [Tooltip("Mod ids by priority, with the highest first. Mods that aren't listed use their own load order.")]
        public List<string> modOrder = new();
        [Tooltip("Asset pack ids by priority, with the highest first. Packs that aren't listed come last.")]
        public List<string> assetPackOrder = new();
        [Tooltip("Ids of the asset packs the player switched off.")]
        public List<string> disabledAssetPacks = new();
        [Tooltip("GitHub repositories the player added as mod sources, written as owner/name.")]
        public List<string> modSources = new();
        [Tooltip("Built-in mod sources the player removed.")]
        public List<string> removedModSources = new();
        public string lastCharacterId;
        public string lastKartId;
        [Tooltip("Ids of the worn cosmetics, newest first. The first usable one of each slot is shown.")]
        public List<string> wornCosmetics = new();
        [Tooltip("Colours the player picked. Other cosmetics have their default colour.")]
        public List<Cosmetics.CosmeticChoice> cosmeticColors = new();
        [Tooltip("Gives computer drivers random cosmetics online and in offline modes without saved settings.")]
        public bool aiCosmetics;
        [Tooltip("Engine class for offline races in modes without saved settings.")]
        public Difficulty lastDifficulty = Difficulty.Medium;
        public List<RacePreferences> raceModes = new();
        [Tooltip("Race camera view.")]
        public CameraMode cameraMode = CameraMode.Close;
        [Tooltip("Changed keys as Input System JSON. Empty means the default keys.")]
        public string keyBindings = "";
        [Tooltip("Random id that marks the player's ghosts. Created when it is first needed.")]
        public string playerId = "";
        [Tooltip("Items allowed in item boxes. Empty allows all of them.")]
        public List<PowerupOdds> ownItemOdds = new();
        [Tooltip("Address of the game server, for example tls://host:port. Empty means the built-in server.")]
        public string onlineServer = "";
        public string telemetryConsent = "";
        [Tooltip("Uploads a new time trial best right after the race when the player is logged in.")]
        public bool autoUploadBests = true;
        [Tooltip("Character last chosen in an online lobby.")]
        public string lastOnlineCharacterId = "";
        public string lastOnlineKartId = "";
        [Tooltip("Room settings the player edited last.")]
        public Online.RoomSettings lastRoom = new();
        public List<Online.RoomSettings> otherRoomModes = new();
        [Tooltip("Track ids of the player's own championship in race order. A track can appear more than once.")]
        public List<string> customChampionship = new();
        [Tooltip("Track options and laps of each race in Custom Championship. A missing entry means random options and the usual laps.")]
        public List<CustomRaceSetup> customChampionshipSetups = new();

        public RacePreferences RaceFor(GameMode mode)
        {
            foreach (var race in raceModes)
                if (race.mode == mode) return race;
            var trial = mode == GameMode.TimeTrial;
            var preferences = new RacePreferences
            {
                mode = mode,
                difficulty = trial ? UI.MenuSelection.TimeTrialClass : lastDifficulty,
                opponents = mode == GameMode.Championship ? -1 : GameSession.DefaultOpponents,
                aiCosmetics = aiCosmetics,
            };
            raceModes.Add(preferences);
            return preferences;
        }

        public Online.RoomSettings RoomFor(Online.RoomMode mode)
        {
            if (lastRoom?.mode == mode) return lastRoom.Clone();
            foreach (var room in otherRoomModes)
                if (room.mode == mode) return room.Clone();
            return null;
        }

        public void RememberRoom(Online.RoomSettings room)
        {
            if (lastRoom?.mode != room.mode)
            {
                otherRoomModes.RemoveAll(previous => previous.mode == room.mode);
                if (lastRoom != null) otherRoomModes.Add(lastRoom);
            }
            lastRoom = room.Clone();
        }

        /// <summary>Replaces the former address of the release server, which now has <see cref="Online.OnlineEndpoint.ReleaseServer"/>.</summary>
        public void MoveFormerServer()
        {
            if (Online.OnlineEndpoint.IsFormerServer(onlineServer)) onlineServer = "";
            Online.RaceTelemetry.MoveFormerServer(this);
        }

        /// <summary>
        /// Name the player's ghosts are signed with. It is the account name, or the system user name when there is no
        /// account.
        /// </summary>
        public string SignatureName
        {
            get
            {
                var account = Online.OnlineService.Username;
                if (!string.IsNullOrWhiteSpace(account)) return account.Trim();
                var system = Application.isMobilePlatform ? "" : Environment.UserName;
                return string.IsNullOrWhiteSpace(system) ? DefaultSignature : system;
            }
        }

        /// <summary>Creates <see cref="playerId"/> when it is empty. The caller has to save the settings.</summary>
        public string EnsurePlayerId()
        {
            if (string.IsNullOrEmpty(playerId)) playerId = Guid.NewGuid().ToString("N");
            return playerId;
        }

        /// <summary>Auto turns them on for mobile devices.</summary>
        public bool TouchControlsActive =>
            touchControls == TouchControlsMode.On || (touchControls == TouchControlsMode.Auto && Application.isMobilePlatform);

        /// <summary>Auto turns it on while the touch controls show.</summary>
        public bool AutoAccelerateActive =>
            autoAccelerate == AutoAccelerateMode.On || (autoAccelerate == AutoAccelerateMode.Auto && TouchControlsActive);
    }
}
