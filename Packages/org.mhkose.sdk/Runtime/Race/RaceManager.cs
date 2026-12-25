using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MHK.AI;
using MHK.Audio;
using MHK.Cameras;
using MHK.Core;
using MHK.Ghosts;
using MHK.Input;
using MHK.Karts;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MHK.Race
{
    /// <summary>
    /// Loads and runs one race of the current session. It must run before all other race scripts, so that they see the
    /// current physics step already counted.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public partial class RaceManager : MonoBehaviour
    {
        [Header("Scene references")]
        [Tooltip("Input actions for the players' karts.")]
        [SerializeField] InputActionAsset controls;
        [Tooltip("Camera that follows the local player.")]
        [SerializeField] ChaseCamera chaseCamera;
        [Tooltip("Parent object of the karts.")]
        [SerializeField] Transform kartsRoot;

        [Header("Debug")]
        [Tooltip("ID of the track to load when the Race scene is played directly.")]
        [SerializeField] string debugTrackId;
        [Tooltip("Option IDs of the variant to load when the Race scene is played directly, joined with a plus sign. If empty, the track's default is used.")]
        [SerializeField] string debugVariant;
        [Tooltip("Number of computer drivers when the Race scene is played directly.")]
        [SerializeField] int debugOpponents = 5;

        [AutoStaticsCleanup] public static RaceManager Current { get; private set; }

        public RacePhase Phase { get; private set; } = RacePhase.Loading;
        public TrackDefinition Track { get; private set; }
        public TrackRuntime TrackRuntime { get; private set; }
        public GameSession Session { get; private set; }
        public IReadOnlyList<Kart> Karts => karts;
        public Kart LocalPlayer { get; private set; }
        public int Laps { get; private set; }
        public List<RaceResult> Results { get; } = new();
        public bool Paused { get; private set; }
        /// <summary>Null outside battles.</summary>
        public BattleRules Battle { get; private set; }
        public bool IsBattle => Session != null && Session.mode == GameMode.Battle;
        /// <summary>Null in other modes.</summary>
        public LastManStandingRules LastManStanding { get; private set; }
        /// <summary>Loading progress from 0 to 1.</summary>
        public float LoadProgress { get; private set; }
        /// <summary>The race could not be loaded. The phase then stays at <see cref="RacePhase.Loading"/>.</summary>
        public bool LoadFailed { get; private set; }
        /// <summary>Null outside time trials and replays.</summary>
        public TimeTrialRun TimeTrial { get; private set; }
        /// <summary>True from GO on.</summary>
        public bool ClockRunning { get; private set; }
        /// <summary>Physics steps since GO.</summary>
        public int RaceTicks { get; private set; }
        /// <summary>Seconds until GO. It counts in frame time, so use it only for visuals.</summary>
        public float SecondsToGo { get; private set; }
        public ChaseCamera ChaseCamera => chaseCamera;
        public Transform KartsRoot => kartsRoot;
        /// <summary>True for the race in the background of the menu.</summary>
        public bool IsAttract { get; private set; }
        /// <summary>Invalid until the scene has loaded.</summary>
        public UnityEngine.SceneManagement.Scene TrackScene { get; private set; }
        public IReadOnlyList<UnityEngine.SceneManagement.Scene> OverlayScenes => overlayScenes;
        /// <summary>Null until the race starts to load.</summary>
        public TrackVariant Variant { get; private set; }

        /// <summary>The chase camera, or the main camera when there is none.</summary>
        public Camera RaceCamera
        {
            get
            {
                if (raceCamera == null) raceCamera = chaseCamera != null ? chaseCamera.GetComponent<Camera>() : Camera.main;
                return raceCamera;
            }
        }

        /// <summary>Seconds since GO at the last physics step.</summary>
        public float RaceTime => (float)(RaceTicks * (double)Time.fixedDeltaTime);

        /// <summary>Seconds since GO for the current frame. It lies between two physics steps, so use it for visuals.</summary>
        public double RenderSeconds
        {
            get
            {
                var dt = (double)Time.fixedDeltaTime;
                if (!ClockRunning || dt <= 0.0) return RaceTime;
                var share = Math.Min(Math.Max((Time.timeAsDouble - Time.fixedTimeAsDouble) / dt, 0.0), 1.0);
                return (RaceTicks + share) * dt;
            }
        }
        public float RenderTime => (float)RenderSeconds;

        public event Action<int> CountdownTick;
        public event Action<Kart> KartFinished;
        public event Action ResultsReady;
        public event Action<bool> PauseChanged;

        /// <summary>Share of <see cref="LoadProgress"/> taken by the track scene. Karts and ghosts take the rest.</summary>
        const float TrackLoadShare = 0.9f;
        /// <summary>Share of that rest taken by the karts in a time trial. Ghosts take what is left.</summary>
        const float TimeTrialKartShare = 0.2f;
        const float IntroOrbitSeconds = 1.5f;
        const float MinFarClip = 10f;
        const float NearClip = 0.1f;
        const int MaxCountdownTick = 3;

        readonly List<Kart> karts = new();
        readonly List<PlayerKartDriver> humanDrivers = new();
        readonly RaceRanking ranking = new();
        readonly PowerStart powerStart = new();
        float finishTimer = -1f;
        int finishCounter;
        Vector3 defaultGravity;
        Camera raceCamera;
        MirrorView mirrorView;
        float playbackSpeed = 1f;
        TrackEnvironment.State environment;
        readonly List<UnityEngine.SceneManagement.Scene> overlayScenes = new();

        DifficultySettings Difficulty => GameRoot.Instance.Config.GetDifficulty(Session.difficulty);

        void Awake()
        {
            Current = this;
            defaultGravity = Physics.gravity;
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            Physics.gravity = defaultGravity;
            foreach (var d in humanDrivers) d.Dispose();
            Time.timeScale = 1f;
            environment?.Release();
            mirrorView?.Release();
            TrackTextures.End();
            TrackWeather.End();
            TrackWater.End();
            TrackLights.End();
            RenderDistance.End();
        }

        IEnumerator Start()
        {
            if (!IsAttract) EnsureSession();
            if (!BindOnline())
            {
                Debug.LogWarning("[Race] The online race ended before it loaded; back to the online menu.");
                LoadFailed = true;
                PrepareOnlineMenu();
                yield break;
            }
            if (!IsAttract && !Session.IsReplay && MHK.Online.RaceTelemetry.Enabled)
                gameObject.AddComponent<MHK.Online.RaceTelemetry>().Begin(this);
            Track = GameRoot.Instance.Content.Get<TrackDefinition>(Session.CurrentTrackId);
            if (Track == null || !Track.scene.IsSet)
            {
                FailLoad($"[Race] Track '{Session.CurrentTrackId}' not found or has no scene.");
                yield break;
            }
            Variant = TrackVariants.ForMode(Track, Session.CurrentVariantKey, IsBattle);
            if (Variant == null)
            {
                FailLoad($"[Race] Track '{Track.Id}' has no variant '{Session.CurrentVariantKey}' (a mod with its options is missing).");
                yield break;
            }
            if (Online != null && Online.GridProblem() is string problem)
            {
                FailLoad(problem);
                yield break;
            }
            Laps = LapsFor(Session, Track);
            SecondsToGo = IntroSeconds + GameRoot.Instance.Config.countdownSeconds;

            var loadStart = Time.realtimeSinceStartup;
            yield return LoadTrack();
            if (LoadFailed) yield break;
            if (TrackRuntime == null)
            {
                FailLoad($"[Race] Track scene '{Track.scene.Path}' has no TrackRuntime.");
                yield break;
            }
            var trackLoaded = Time.realtimeSinceStartup;
            yield return null;
            yield return SpawnKarts();
            AttachModeRules();
            AttachOnline();
            yield return WaitForGhosts();
            Debug.Log($"[Race] {Track.Id}: track scene {trackLoaded - loadStart:0.00} s, karts and ghosts {Time.realtimeSinceStartup - trackLoaded:0.00} s.");
            if (!IsAttract) MusicPlayer.PlayTrack(Track);

            if (IsOnline)
            {
                if (Online == null) Phase = RacePhase.Intro;
                else yield return RunOnlineStart();
                yield break;
            }
            yield return RunIntro();
            yield return RunCountdown();
            StartRacing();
        }

        IEnumerator WaitForGhosts()
        {
            if (TimeTrial == null) yield break;
            var from = KartsLoadedProgress;
            while (!TimeTrial.GhostsLoaded)
            {
                LoadProgress = from + (1f - from) * TimeTrial.LoadProgress;
                yield return null;
            }
            LoadProgress = 1f;
        }

        float KartsLoadedProgress => TrackLoadShare + (1f - TrackLoadShare) * (Session.mode == GameMode.TimeTrial ? TimeTrialKartShare : 1f);

        void EnsureSession()
        {
            var root = GameRoot.Instance;
            Session = root.Session;
            if (Session != null && (Session.racers.Count > 0 || Session.IsReplay) && Session.CurrentTrackId != null) return;
            Session = GameSession.CreateQuickRace(root.Content, string.IsNullOrEmpty(debugTrackId) ? null : debugTrackId, debugOpponents);
            Session.variants.Add(debugVariant ?? "");
            root.Session = Session;
        }

        /// <summary>Makes this the background race of the menu. Call it right after instantiating, before Start.</summary>
        public void RunAsAttract(GameSession session)
        {
            Session = session;
            IsAttract = true;
        }

        void FailLoad(string message)
        {
            Debug.LogError(message);
            LoadFailed = true;
            if (!IsOnline) return;
            if (Online != null)
            {
                Online.ReportLoadProblem(message);
                Online.End();
            }
            PrepareOnlineMenu();
        }

        static void PrepareOnlineMenu()
        {
            UI.MenuFlow.OpenOnStart = MHK.Online.OnlineLobby.InLobby ? typeof(UI.LobbyScreen) : typeof(UI.OnlineScreen);
        }

        /// <summary>
        /// Loads the track and applies its variant. The order matters. The track is reversed before anything measures it, and
        /// overlays change the environment before the sky domes copy their materials.
        /// </summary>
        IEnumerator LoadTrack()
        {
            Physics.gravity = Vector3.down * (Track.gravity > 0f ? Track.gravity : GameRoot.Instance.Config.gravity);
            var overlayDefs = new List<(TrackOverlayDefinition def, TrackOptionDefinition option)>();
            for (var i = 0; i < Variant.Selected.Count; i++)
                if (Variant.Selected[i].scene.IsSet) overlayDefs.Add((Variant.Selected[i], Variant.OptionOf(i)));
            var steps = 1 + overlayDefs.Count;
            UnityEngine.SceneManagement.Scene scene = default;
            yield return TrackSceneLoader.Load(Track.scene.Path, s => scene = s, p => LoadProgress = p / steps * TrackLoadShare);
            TrackScene = scene;
            if (!scene.IsValid()) yield break;
            PropMass.Apply(scene, GameRoot.Instance.Config);
            TrackRuntime = TrackSceneLoader.Find(scene);
            if (TrackRuntime == null) yield break;
            var overlays = new List<(TrackOverlay overlay, TrackOptionDefinition option)>(overlayDefs.Count);
            for (var i = 0; i < overlayDefs.Count; i++)
            {
                var step = i + 1;
                UnityEngine.SceneManagement.Scene overlayScene = default;
                yield return TrackSceneLoader.Load(overlayDefs[i].def.scene.Path, s => overlayScene = s,
                    p => LoadProgress = (step + p) / steps * TrackLoadShare, false);
                if (!overlayScene.IsValid())
                {
                    if (IsOnline)
                    {
                        FailLoad($"Missing overlay {overlayDefs[i].def.Id} on track {Track.Id}");
                        yield break;
                    }
                    Debug.LogError($"[Race] Overlay '{overlayDefs[i].def.Id}' of '{Track.Id}' did not load: the variant runs without it.");
                    continue;
                }
                overlayScenes.Add(overlayScene);
                PropMass.Apply(overlayScene, GameRoot.Instance.Config);
                overlays.Add((FindOverlay(overlayScene), overlayDefs[i].option));
            }
            if (Variant.Reverse) TrackReverse.Apply(TrackRuntime);
            environment = TrackEnvironment.Apply(scene, TrackRuntime, overlays, Variant);
            TrackWater.Begin(GameRoot.Instance.Config);
            TrackLights.Begin(scene, overlayScenes);
            TrackWeather.Begin(Variant, environment.Cover);
            WorldSkyDome.Apply(scene, Track, TrackRuntime, GameRoot.Instance.Config);
            TrackTextures.Begin();
            SetUpCamera(RaceCamera);
            PortalViews.Bind(TrackRuntime, RaceCamera, GameRoot.Instance.Config.portalShader);
        }

        static TrackOverlay FindOverlay(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var overlay = root.GetComponentInChildren<TrackOverlay>(true);
                if (overlay != null) return overlay;
            }
            return null;
        }

        void SetUpCamera(Camera cam)
        {
            if (cam == null) return;
            cam.farClipPlane = Mathf.Max(MinFarClip, TrackRuntime.farClip);
            cam.nearClipPlane = NearClip;
            RenderDistance.Begin(cam, TrackRuntime);
            cam.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            cam.backgroundColor = TrackRuntime.backgroundColor;
            if (Variant.Mirror) mirrorView = new MirrorView(cam);
        }

        void AttachModeRules()
        {
            if (!IsAttract && !Session.IsReplay) gameObject.AddComponent<Achievements.RaceAchievements>().Begin(this);
            if (Session.mode == GameMode.TimeTrial)
            {
                TimeTrial = gameObject.AddComponent<TimeTrialRun>();
                TimeTrial.Load(this);
                gameObject.AddComponent<Validation.GhostValidation>();
            }
            if (Session.mode == GameMode.LastManStanding)
            {
                LastManStanding = gameObject.AddComponent<LastManStandingRules>();
                LastManStanding.Begin(this);
            }
            if (!IsBattle) return;
            Battle = gameObject.AddComponent<BattleRules>();
            Battle.Begin(this);
        }

        /// <summary>
        /// Laps of the session's current race. A cup's own lap count wins over that of the race, the track and the session.
        /// Battles have no lap limit, and Last Man Standing has its own count.
        /// </summary>
        public static int LapsFor(GameSession session, TrackDefinition track)
        {
            if (session == null) return track.defaultLaps;
            if (session.mode == GameMode.Battle) return int.MaxValue;
            if (session.mode == GameMode.LastManStanding)
                return session.online && !session.lapsFromTrack && session.laps > 0 ? session.laps : LastManStandingRules.LapsFor(session.racers.Count);
            var cup = GameRoot.Instance.Content.Get<CupDefinition>(session.cupId);
            if (cup != null && cup.lapsOverride > 0) return cup.lapsOverride;
            var own = session.CurrentRaceLaps;
            if (own > 0) return own;
            return session.lapsFromTrack ? track.defaultLaps : session.laps;
        }

        public AIKartDriver CreateAiDriver(int seed) => new(Difficulty, seed);

        public void HandToAi(Kart kart, int seed) => kart.Driver = CreateAiDriver(seed);

        IEnumerator RunIntro()
        {
            Phase = RacePhase.Intro;
            if (IntroSeconds <= 0f) yield break;
            chaseCamera.CurrentMode = ChaseCamera.Mode.Orbit;
            var countdown = GameRoot.Instance.Config.countdownSeconds;
            for (var left = IntroSeconds; left > 0f; left -= Time.deltaTime)
            {
                SecondsToGo = left + countdown;
                yield return null;
            }
            chaseCamera.CurrentMode = ChaseCamera.Mode.Chase;
            chaseCamera.SnapToTarget();
        }

        float IntroSeconds => chaseCamera == null || IsAttract ? 0f : IntroOrbitSeconds;

        IEnumerator RunCountdown()
        {
            Phase = RacePhase.Countdown;
            var cfg = GameRoot.Instance.Config;
            var difficulty = Difficulty;
            var countdown = cfg.countdownSeconds;
            var lastTick = int.MaxValue;
            powerStart.Clear();
            SecondsToGo = countdown;
            while (countdown > 0f)
            {
                countdown -= Time.deltaTime;
                SecondsToGo = Mathf.Max(0f, countdown);
                var tick = Mathf.FloorToInt(countdown + 1f);
                if (tick != lastTick && tick > 0 && tick <= MaxCountdownTick)
                {
                    lastTick = tick;
                    CountdownTick?.Invoke(tick);
                }
                powerStart.Sample(karts, countdown, cfg, difficulty);
                yield return null;
            }
            CountdownTick?.Invoke(0);
        }

        void StartRacing()
        {
            Phase = RacePhase.Racing;
            RaceTicks = 0;
            ClockRunning = true;
            SecondsToGo = 0f;
            var cfg = GameRoot.Instance.Config;
            foreach (var k in karts)
            {
                k.ControlsEnabled = true;
                k.Progress.StartClock();
                if (!k.IsRemote) powerStart.Apply(k, cfg);
            }
            if (TimeTrial != null) TimeTrial.OnGo();
        }

        void FixedUpdate()
        {
            StepOnlineStart();
            if (ClockRunning) RaceTicks++;
            CorrectOnlineClock();
        }

        void OnRacerFinished(RacerProgress p)
        {
            var kart = p.GetComponent<Kart>();
            if (!kart.Eliminated) finishCounter++;
            if (Online != null && Battle == null) Online.OnKartFinished(kart, p);
            KartFinished?.Invoke(kart);
            if (Battle != null || !kart.IsHuman) return;
            if (kart == LocalPlayer && chaseCamera != null && !kart.IsGhost) chaseCamera.CurrentMode = ChaseCamera.Mode.Finished;
            if (kart.Eliminated)
            {
                PlayFinishCrowd(kart, false);
                return;
            }
            HandToAi(kart, kart.RacerIndex + 100);
            var podium = finishCounter <= 3;
            kart.Celebrate(podium);
            PlayFinishCrowd(kart, podium);
            if (IsOnline)
            {
                if (kart == LocalPlayer) finishTimer = GameRoot.Instance.Config.finishGraceSeconds;
            }
            else if (karts.Where(k => k.IsHuman).All(k => k.Progress.Finished))
                finishTimer = GameRoot.Instance.Config.finishGraceSeconds;
        }

        void PlayFinishCrowd(Kart kart, bool podium)
        {
            if (kart != LocalPlayer || Phase != RacePhase.Racing || IsAttract) return;
            var packs = GameRoot.Instance.Content.Packs;
            var owner = Track != null ? Track.OwnerPack : null;
            AudioManager.PlayUi(podium ? ContentPack.Find(packs, p => p.finishCheerSound, owner) : ContentPack.Find(packs, p => p.finishBooSound, owner));
        }

        void Update()
        {
            if (Phase is RacePhase.Countdown or RacePhase.Racing or RacePhase.Finished) UpdateRanking();
            HandlePause();
            if (IsOnline)
            {
                UpdateOnline();
                return;
            }
            if (Phase == RacePhase.Racing && RaceOver()) EndRace();
        }

        void UpdateOnline()
        {
            if (Online == null)
            {
                if (Phase != RacePhase.Results && Phase != RacePhase.Loading && !SceneFlow.Busy && !abandoned)
                {
                    abandoned = true;
                    SetPaused(false);
                    MHK.Online.OnlineLobby.ReturnToLobby();
                }
                return;
            }
            if (finishTimer > 0f) finishTimer -= Time.unscaledDeltaTime;
            if (Online.Results != null && finishTimer <= 0f && Phase is RacePhase.Intro or RacePhase.Countdown or RacePhase.Racing)
                EndRace();
        }

        bool RaceOver()
        {
            if (TimeTrial != null && TimeTrial.IsReplay) return TimeTrial.ReplayOver;
            if (Battle != null) return Battle.TickRoundEnd(Time.deltaTime);
            if (LastManStanding != null) return LastManStanding.TickRaceEnd(Time.deltaTime);
            if (AllFinished() && TimeTrial == null) return true;
            if (finishTimer < 0f) return false;
            finishTimer -= Time.deltaTime;
            return finishTimer <= 0f;
        }

        bool AllFinished()
        {
            for (var i = 0; i < karts.Count; i++)
                if (!karts[i].Progress.Finished) return false;
            return true;
        }

        void HandlePause()
        {
            if (Phase is RacePhase.Results or RacePhase.Loading) return;
            foreach (var d in humanDrivers)
            {
                if (!d.Pause.WasPressedThisFrame()) continue;
                if (PauseKeyHandler == null || !PauseKeyHandler()) SetPaused(!Paused);
                break;
            }
        }

        /// <summary>Called first when the pause key is pressed. Return true to stop it from pausing or resuming the race.</summary>
        public Func<bool> PauseKeyHandler { get; set; }

        /// <summary>Applies key bindings and the camera view that were changed during the race.</summary>
        public void ApplySettings()
        {
            foreach (var d in humanDrivers) d.ReloadBindings();
            var view = GameRoot.Instance.Settings.cameraMode;
            if (chaseCamera != null && chaseCamera.View != view) chaseCamera.SetView(view);
        }

        public void SetPaused(bool paused)
        {
            if (Paused == paused) return;
            Paused = paused;
            if (IsOnline) HoldLocalInput(paused);
            else
            {
                Time.timeScale = paused ? 0f : playbackSpeed;
                AudioListener.pause = paused;
            }
            PauseChanged?.Invoke(paused);
        }

        /// <summary>Speed of a replay, where 1 is real time and 0 stops the picture.</summary>
        public float PlaybackSpeed
        {
            get => playbackSpeed;
            set
            {
                playbackSpeed = Mathf.Max(0f, value);
                if (!Paused) Time.timeScale = playbackSpeed;
            }
        }

        /// <summary>Moves the race clock. Only works in replays.</summary>
        internal void SeekReplayTicks(int ticks)
        {
            if (Session.IsReplay && ClockRunning) RaceTicks = Mathf.Max(0, ticks);
        }

        void UpdateRanking() => ranking.Update(karts, Battle != null ? Battle : (IComparer<Kart>)LastManStanding);

        /// <summary>Takes a kart out of the ranking when an online racer leaves. The object itself stays.</summary>
        internal void RemoveKart(Kart kart)
        {
            if (!karts.Remove(kart)) return;
            UpdateRanking();
        }

        void EndRace()
        {
            if (IsOnline) SetPaused(false);
            Phase = RacePhase.Finished;
            if (Battle == null && LastManStanding == null && Online == null)
                RaceResultsBuilder.EstimateUnfinished(karts, ranking.Order, TrackRuntime.MainPath.Length, Laps);
            UpdateRanking();
            foreach (var k in karts) k.Progress.StopClock();
            if (TimeTrial != null) TimeTrial.Complete();
            if (Online != null)
            {
                Online.LogStats();
                RaceResultsBuilder.BuildOnline(this, Online, Results);
            }
            else RaceResultsBuilder.Build(this, ranking.Order, Results);
            Phase = RacePhase.Results;
            ResultsReady?.Invoke();
        }

        /// <summary>Goes on from the results to the next race of the cup, the menu or the online lobby.</summary>
        public void Continue()
        {
            SetPaused(false);
            if (IsOnline) ReturnToLobby();
            else if (Session.mode == GameMode.Championship && Session.HasNextRace) SceneFlow.NextRace();
            else SceneFlow.GoToMenu();
        }

        /// <summary>Runs this race again and takes back its points. Does nothing online.</summary>
        public void Restart()
        {
            if (SceneFlow.Busy || IsOnline) return;
            SetPaused(false);
            foreach (var r in Results) r.Rollback();
            SceneFlow.RestartRace();
        }

        /// <summary>Goes to the main menu. Online this also leaves the lobby.</summary>
        public void QuitToMenu()
        {
            if (IsOnline)
            {
                LeaveOnline();
                return;
            }
            SetPaused(false);
            SceneFlow.GoToMenu();
        }
    }
}
