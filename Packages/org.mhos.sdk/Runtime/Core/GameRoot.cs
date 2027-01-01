using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Core
{
    /// <summary>Holds the services and data that live as long as the game does.</summary>
    [DefaultExecutionOrder(-1000)]
    public partial class GameRoot : MonoBehaviour
    {
        public const string SettingsFile = "settings.json";
        public const string SaveFile = "save.json";
        const string ConfigResource = "GameConfig";
        const int MinPhysicsHz = 30;

        [AutoStaticsCleanup] static GameRoot instance;
        [AutoStaticsCleanup] static bool quitting;

        /// <summary>Created on first use in play mode. It can be null in edit mode and while the game quits.</summary>
        public static GameRoot Instance
        {
            get
            {
                if (instance == null && !quitting)
                {
                    instance = FindAnyObjectByType<GameRoot>();
                    if (instance == null && Application.isPlaying) new GameObject(nameof(GameRoot)).AddComponent<GameRoot>();
                }
                return instance;
            }
        }

        public ContentRegistry Content { get; private set; }
        public GameConfig Config { get; private set; }
        public UserSettings Settings { get; private set; }
        public SaveData Save { get; private set; }
        public GameSession Session { get; set; }
        /// <summary>Null when the game config has no loading screen.</summary>
        public UI.LoadingScreen LoadingScreen { get; private set; }

        readonly CommandLineGraphics commandLineGraphics = new();

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);
            Initialize();
        }

        void Initialize()
        {
            LoadConfig();
            LoadUserData();
            LoadContent();
            ModSources.Startup(destroyCancellationToken);
            if (Save.RememberContent(Content)) SaveProgress();
            Time.fixedDeltaTime = 1f / Mathf.Max(MinPhysicsHz, Config.physicsHz);
            CreateChildServices();
            SceneManager.sceneLoaded += OnSceneLoaded;
            ApplySettings();
        }

        void LoadConfig()
        {
            Config = Resources.Load<GameConfig>(ConfigResource);
            if (Config == null)
            {
                Debug.LogError("[GameRoot] Resources/GameConfig missing; using defaults.");
                Config = ScriptableObject.CreateInstance<GameConfig>();
            }
            Config.ClearCaches();
        }

        void LoadUserData()
        {
            Settings = JsonStore.Load<UserSettings>(SettingsFile);
            Settings.MoveFormerServer();
            Settings.graphics.Upgrade();
            PowerupOdds.Normalize(Settings.ownItemOdds);
            if (Settings.lastRoom != null) PowerupOdds.Normalize(Settings.lastRoom.itemOdds);
            foreach (var room in Settings.otherRoomModes) PowerupOdds.Normalize(room.itemOdds);
            if (Settings.uiLayout.NeedsUpgrade) Settings.uiLayout.Upgrade(JsonStore.Load<UiLayoutSettings.Legacy>(SettingsFile));
            commandLineGraphics.Apply(Settings);
            ScreenSetup.ApplyAtStartup(Settings.graphics);
            Save = JsonStore.Load<SaveData>(SaveFile);
        }

        void LoadContent()
        {
            Content = new ContentRegistry();
            ModSources.ApplyPending();
            Assets.GameAssets.BeginContent(Settings);
            ModLoader.LoadAll(Content, Settings.disabledPacks, Settings.modOrder);
            ModSources.ContentLoaded();
            Assets.GameAssets.ApplyContent(destroyCancellationToken);
        }

        void CreateChildServices()
        {
            if (!TryGetComponent<Audio.AudioManager>(out _)) gameObject.AddComponent<Audio.AudioManager>();
            if (!TryGetComponent<Online.OnlineService>(out _)) gameObject.AddComponent<Online.OnlineService>();
            if (!TryGetComponent<Achievements.PlaytimeTracker>(out _)) gameObject.AddComponent<Achievements.PlaytimeTracker>();
            if (Config.achievementToasts != null) Instantiate(Config.achievementToasts, transform);
            if (Config.loadingScreen == null) return;
            LoadingScreen = Instantiate(Config.loadingScreen, transform);
            LoadingScreen.gameObject.SetActive(false);
        }

        public void ApplySettings()
        {
            ApplyAudioSettings();
            ApplyGraphicsSettings();
        }

        /// <summary>Cheap enough to call every frame from a slider.</summary>
        public void ApplyAudioSettings() => Audio.AudioManager.RefreshVolumes();

        public void ApplyGraphicsSettings() => GraphicsQuality.Apply(Settings.graphics);

        void OnSceneLoaded(Scene scene, LoadSceneMode mode) => GraphicsQuality.ApplyToScene();

        void Update() => GraphicsQuality.Tick();

        /// <summary>Graphics set on the command line are not saved.</summary>
        public void SaveSettings() => commandLineGraphics.Save(Settings, s => JsonStore.Save(SettingsFile, s));

        public void SaveProgress() => JsonStore.Save(SaveFile, Save);

        /// <summary>Only call it while no scene uses content. <see cref="SceneFlow.ReloadContent"/> takes care of that.</summary>
        internal void ReloadContent()
        {
            Content.Clear();
            AI.AIItemProfile.ClearCache();
            Powerups.ItemBoxLook.ReleaseTints();
            Assets.GameAssets.UnloadContent();
            ModLoader.UnloadExternal();
            ModSources.ApplyPending();
            Assets.GameAssets.BeginContent(Settings);
            ModLoader.LoadAll(Content, Settings.disabledPacks, Settings.modOrder);
            ModSources.ContentLoaded();
            Assets.GameAssets.ApplyContent(destroyCancellationToken);
            if (Save.RememberContent(Content)) SaveProgress();
        }

        void OnApplicationQuit() => quitting = true;

        /// <summary>
        /// In the editor the quit event can come after the statics cleanup, so the flag has to be cleared before the
        /// next play session.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetQuitting() => quitting = false;

        void OnDestroy()
        {
            if (instance != this) return;
            instance = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }
    }
}
