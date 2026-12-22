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
    /// Builds and runs one race from the current <see cref="GameSession"/>: loads the track, spawns karts, runs the
    /// phases and publishes results. Execution order -100 so <see cref="RaceTime"/> already counts the current physics
    /// step for karts and ghost recorders.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public partial class RaceManager : MonoBehaviour
    {
        [Header("Scene references")]
        [Tooltip("Input actions asset the player drivers read (Kart map).")]
        [SerializeField] InputActionAsset controls;
        [Tooltip("Race camera following the local player.")]
        [SerializeField] ChaseCamera chaseCamera;
        [Tooltip("Spawned karts are parented here.")]
        [SerializeField] Transform kartsRoot;

        [Header("Debug")]
        [Tooltip("Track id used when the Race scene is played without a session.")]
        [SerializeField] string debugTrackId;
        [Tooltip("Variant key used when the Race scene is played without a session (e.g. core.reverse+core.night), empty = the track's default.")]
        [SerializeField] string debugVariant;
        [Tooltip("Computer opponents when the Race scene is played without a session.")]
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
        /// <summary>Battle rules, null in circuit races.</summary>
        public BattleRules Battle { get; private set; }
        public bool IsBattle => Session != null && Session.mode == GameMode.Battle;
        /// <summary>Last Man Standing rules (a kart knocked out every lap), null in the other modes.</summary>
        public LastManStandingRules LastManStanding { get; private set; }
        /// <summary>Loading progress 0..1 during <see cref="RacePhase.Loading"/>: the track scene, then the karts.</summary>
        public float LoadProgress { get; private set; }
        /// <summary>The race could not be built (track missing or broken), it stays in <see cref="RacePhase.Loading"/>.</summary>
        public bool LoadFailed { get; private set; }
        /// <summary>Time trial (ghosts, recording, replay), null in the other modes.</summary>
        public TimeTrialRun TimeTrial { get; private set; }
        /// <summary>The race clock runs (from GO).</summary>
        public bool ClockRunning { get; private set; }
        /// <summary>Physics steps since GO.</summary>
        public int RaceTicks { get; private set; }
        /// <summary>
        /// Seconds left until GO while the intro and the countdown run (scaled frame time, so only visuals may follow
        /// it), held at their whole length while the track loads, 0 from GO. The <see cref="RaceClock"/> before GO.
        /// </summary>
        public float SecondsToGo { get; private set; }
        public ChaseCamera ChaseCamera => chaseCamera;
        public Transform KartsRoot => kartsRoot;
        /// <summary>Menu background race (<see cref="RunAsAttract"/>): no music, no intro, nobody to pause it.</summary>
        public bool IsAttract { get; private set; }
        /// <summary>The loaded track scene, invalid until it loaded.</summary>
        public UnityEngine.SceneManagement.Scene TrackScene { get; private set; }
        /// <summary>The overlay scenes of <see cref="Variant"/> loaded on top of <see cref="TrackScene"/> (modifier order).</summary>
        public IReadOnlyList<UnityEngine.SceneManagement.Scene> OverlayScenes => overlayScenes;
        /// <summary>
        /// The variant of <see cref="Track"/> this race runs (the session's key resolved when the race starts): its options,
        /// overlays and rules (reverse, headlights, wet grip). Null before then.
        /// </summary>
        public TrackVariant Variant { get; private set; }

        /// <summary>Camera the race is seen through: the chase camera's, else the main camera.</summary>
        public Camera RaceCamera
        {
            get
            {
                if (raceCamera == null) raceCamera = chaseCamera != null ? chaseCamera.GetComponent<Camera>() : Camera.main;
                return raceCamera;
            }
        }

        /// <summary>
        /// Race clock: seconds from GO, <see cref="RaceTicks"/> × the physics step (the same value as each racer's
        /// <see cref="RacerProgress.RaceClock"/>), 0 before GO.
        /// </summary>
        public float RaceTime => (float)(RaceTicks * (double)Time.fixedDeltaTime);

        /// <summary>
        /// Race time of the picture drawn now: <see cref="RaceTicks"/> plus the frame's share of the next physics step
        /// (rigidbody interpolation), exactly <see cref="RaceTime"/> inside a physics step. Double precision, so a
        /// ghost samples its ticks exactly however long the race.
        /// </summary>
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
        /// <summary><see cref="RenderSeconds"/> as a float (event stamps, displays).</summary>
        public float RenderTime => (float)RenderSeconds;

        public event Action<int> CountdownTick;
        public event Action<Kart> KartFinished;
        public event Action ResultsReady;
        public event Action<bool> PauseChanged;

        /// <summary>Share of <see cref="LoadProgress"/> taken by the track scene, spawning the karts (and ghosts) takes the rest.</summary>
        const float TrackLoadShare = 0.9f;
        /// <summary>Share of the rest taken by the karts in a time trial, loading the ghosts takes what is left.</summary>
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
                // Not an error: the online race ended (left the lobby, connection lost) before this scene started.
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
            // An arena runs its circuit course in races and its arena course in battles, whatever the session's key says.
            // Online setups and championships may carry the plain key.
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
            yield return null; // let colliders settle before placing karts
            yield return SpawnKarts();
            AttachModeRules();
            AttachOnline();
            yield return WaitForGhosts();
            Debug.Log($"[Race] {Track.Id}: track scene {trackLoaded - loadStart:0.00} s, karts and ghosts {Time.realtimeSinceStartup - trackLoaded:0.00} s.");
            if (!IsAttract) MusicPlayer.PlayTrack(Track);

            if (IsOnline)
            {
                // Ended while loading (connection lost, lobby gone): the loading screen goes, Update returns to the lobby.
                if (Online == null) Phase = RacePhase.Intro;
                else yield return RunOnlineStart();
                yield break;
            }
            yield return RunIntro();
            yield return RunCountdown();
            StartRacing();
        }

        // Time trials: the ghosts load over frames after the karts; the loading screen stays up until they are all there.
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

        /// <summary>Share of <see cref="LoadProgress"/> reached when every kart is spawned.</summary>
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

        /// <summary>
        /// Runs <paramref name="session"/> as the menu's background race instead of the GameRoot's session. Call right
        /// after instantiating, before Start.
        /// </summary>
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

        // A failed load returns to the main menu (SceneFlow): online it opens on the lobby, or the online page once out of it.
        static void PrepareOnlineMenu()
        {
            UI.MenuFlow.OpenOnStart = MHK.Online.OnlineLobby.InLobby ? typeof(UI.LobbyScreen) : typeof(UI.OnlineScreen);
        }

        // The track scene, then the overlay scenes of the variant's options (modifier order). The variant changes the track
        // before anything measures it: reverse turns its lines round, the overlays' environment applies before the sky domes
        // copy their materials, the weather before karts touch the ground.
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
        /// Laps of the current race of <paramref name="session"/> on <paramref name="track"/>: the cup's override, else the
        /// race's own count (<see cref="GameSession.raceLaps"/>), else the track's or the session's count; int.MaxValue in
        /// battles (no finish line), one per knockout in Last Man Standing (<see cref="LastManStandingRules.LapsFor"/>),
        /// online there the server's count.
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

        /// <summary>Computer driver of this race's engine class.</summary>
        public AIKartDriver CreateAiDriver(int seed) => new(Difficulty, seed);

        /// <summary>Lets the computer drive <paramref name="kart"/> (autopilot after the line, benchmarks).</summary>
        public void HandToAi(Kart kart, int seed) => kart.Driver = CreateAiDriver(seed);

        // The loading screen fades out (it waits for this phase) while the camera orbits the player's kart.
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
                // MHK2: beeps when trunc(T + 1) changes to 3, 2, 1 and GO at 0.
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
                // A remote racer's start is its own client's business.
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
            // Places on the line: a knockout (battle, Last Man Standing) also "finishes" a kart but takes no place.
            if (!kart.Eliminated) finishCounter++;
            // Races only (in battles an elimination also "finishes" a kart): the local racer's and, as AI host, the AI
            // karts' finishes go to the server.
            if (Online != null && Battle == null) Online.OnKartFinished(kart, p);
            KartFinished?.Invoke(kart);
            if (Battle != null || !kart.IsHuman) return;
            // An online ghost (knocked out, driving on) keeps the chase camera.
            if (kart == LocalPlayer && chaseCamera != null && !kart.IsGhost) chaseCamera.CurrentMode = ChaseCamera.Mode.Finished;
            // Knocked out of Last Man Standing: parked with its losing reaction, booed, the rules end the race.
            if (kart.Eliminated)
            {
                PlayFinishCrowd(kart, false);
                return;
            }
            HandToAi(kart, kart.RacerIndex + 100);
            var podium = finishCounter <= 3;
            kart.Celebrate(podium);
            PlayFinishCrowd(kart, podium);
            // Online races end with the server's result, shown once the finish had its moment.
            if (IsOnline)
            {
                if (kart == LocalPlayer) finishTimer = GameRoot.Instance.Config.finishGraceSeconds;
            }
            else if (karts.Where(k => k.IsHuman).All(k => k.Progress.Finished))
                finishTimer = GameRoot.Instance.Config.finishGraceSeconds;
        }

        // MHK2: the crowd cheers a human crossing the line in the top three and boos the others, once, as a 2D sound at
        // full volume (RACE_finish / RACE_failure), from the track's game or the reference game.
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
                // The online race ended while this scene loaded or ran (connection lost, lobby gone): back to the lobby.
                if (Phase != RacePhase.Results && Phase != RacePhase.Loading && !SceneFlow.Busy && !abandoned)
                {
                    abandoned = true;
                    SetPaused(false);
                    MHK.Online.OnlineLobby.ReturnToLobby();
                }
                return;
            }
            if (finishTimer > 0f) finishTimer -= Time.unscaledDeltaTime;
            // The result may come before GO too (taken out while loading, a race with one human ended early).
            if (Online.Results != null && finishTimer <= 0f && Phase is RacePhase.Intro or RacePhase.Countdown or RacePhase.Racing)
                EndRace();
        }

        bool RaceOver()
        {
            if (TimeTrial != null && TimeTrial.IsReplay) return TimeTrial.ReplayOver;
            if (Battle != null) return Battle.TickRoundEnd(Time.deltaTime);
            if (LastManStanding != null) return LastManStanding.TickRaceEnd(Time.deltaTime);
            // A time trial runs on for the finish grace after the line (the ghost records its run-out).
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

        /// <summary>
        /// Gets the Pause key before it toggles the pause and returns true when it took the press (the pause menu's
        /// options use it as Back, so the race stays paused while they are open).
        /// </summary>
        public Func<bool> PauseKeyHandler { get; set; }

        /// <summary>Applies settings the pause menu's options changed mid-race: key rebinds and the camera view.</summary>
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
            // Online the race goes on for everybody: the menu only covers it.
            if (IsOnline) HoldLocalInput(paused);
            else
            {
                Time.timeScale = paused ? 0f : playbackSpeed;
                AudioListener.pause = paused;
            }
            PauseChanged?.Invoke(paused);
        }

        /// <summary>
        /// Speed the race runs at while it is not paused (the time scale): 1 = real time, 0 holds the picture. Replays
        /// change it, a race leaves it at 1.
        /// </summary>
        public float PlaybackSpeed
        {
            get => playbackSpeed;
            set
            {
                playbackSpeed = Mathf.Max(0f, value);
                if (!Paused) Time.timeScale = playbackSpeed;
            }
        }

        /// <summary>Replay seeking (<see cref="TimeTrialRun.Seek"/>): the race clock jumps to <paramref name="ticks"/>.</summary>
        internal void SeekReplayTicks(int ticks)
        {
            if (Session.IsReplay && ClockRunning) RaceTicks = Mathf.Max(0, ticks);
        }

        void UpdateRanking() => ranking.Update(karts, Battle != null ? Battle : (IComparer<Kart>)LastManStanding);

        /// <summary>Takes a kart out of the race (an online racer that left): no longer ranked or shown.</summary>
        internal void RemoveKart(Kart kart)
        {
            if (!karts.Remove(kart)) return;
            UpdateRanking();
        }

        void EndRace()
        {
            // Online the race can end while the menu covers it: the results take over (keys and focus go to them).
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

        /// <summary>Called by the results UI: next race of the cup, else back to the menu (online: back to the lobby).</summary>
        public void Continue()
        {
            SetPaused(false);
            if (IsOnline) ReturnToLobby();
            else if (Session.mode == GameMode.Championship && Session.HasNextRace) SceneFlow.NextRace();
            else SceneFlow.GoToMenu();
        }

        /// <summary>Runs this race again, taking back the points and time it awarded. Not online (the server starts races).</summary>
        public void Restart()
        {
            if (SceneFlow.Busy || IsOnline) return; // already leaving (a second click must not take the points again)
            SetPaused(false);
            foreach (var r in Results) r.Rollback();
            SceneFlow.RestartRace();
        }

        /// <summary>Back to the main menu; online it leaves the race and the lobby (<see cref="LeaveOnline"/>).</summary>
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
