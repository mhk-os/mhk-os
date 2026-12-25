using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using MHK.Cameras;
using MHK.Core;
using MHK.Karts;
using MHK.Race;
using UnityEngine;

namespace MHK.Ghosts
{
    /// <summary>Runs the ghosts of a time trial or replay, and records and stores the player's run.</summary>
    public class TimeTrialRun : MonoBehaviour
    {
        const float SpawnBudgetSeconds = 0.008f;
        const float DetailKeepFactor = 0.8f;

        RaceManager race;
        GhostRecorder recorder;
        readonly List<GhostPlayer> ghosts = new();
        int lapsSeen;
        float[] detailScores;
        bool[] detailed;

        /// <summary>Ghosts in this race with the reference ghost first, or the watched ghost in a replay.</summary>
        public IReadOnlyList<GhostPlayer> Ghosts => ghosts;
        public bool IsReplay { get; private set; }
        /// <summary>The ghost watched in a replay, null otherwise.</summary>
        public GhostPlayer Spectated { get; private set; }
        /// <summary>The ghost that split times compare with, null without ghosts and in replays.</summary>
        public GhostPlayer Reference { get; private set; }
        /// <summary>The run recorded in this race, null until the race is over and the player finished.</summary>
        public GhostData Run { get; private set; }
        /// <summary>The result of storing the run, null when it was not stored.</summary>
        public GhostSaveResult Saved { get; private set; }
        /// <summary>Raised when the player completes a lap, with its number from 1 and the gap to the reference ghost in seconds, or NaN without one.</summary>
        public event Action<int, float> Split;
        /// <summary>Whether every ghost has spawned. The race waits for this.</summary>
        public bool GhostsLoaded { get; private set; }
        public event Action GhostsReady;
        /// <summary>Share of the ghosts that have spawned, from 0 to 1.</summary>
        public float LoadProgress { get; private set; }

        static IGhostStore Store => GhostStores.Current;

        /// <summary>Sets up the recorder and the ghosts while the race loads. Raced ghosts spawn over the next frames.</summary>
        public void Load(RaceManager raceManager)
        {
            race = raceManager;
            IsReplay = race.Session.IsReplay;
            var root = new GameObject("Ghosts").transform;
            root.SetParent(race.KartsRoot != null ? race.KartsRoot : transform, false);
            if (IsReplay)
            {
                LoadReplay(root);
                MarkGhostsLoaded();
                return;
            }
            if (race.LocalPlayer != null) recorder = GhostRecorder.Attach(race.LocalPlayer, race);
            StartCoroutine(LoadGhosts(PickGhosts(), root));
        }

        void MarkGhostsLoaded()
        {
            LoadProgress = 1f;
            GhostsLoaded = true;
            GhostsReady?.Invoke();
        }

        void LoadReplay(Transform root)
        {
            var id = race.Session.replayGhostId;
            var entry = Store.Find(id);
            var data = Store.Load(entry);
            if (data == null)
            {
                Debug.LogError($"[TimeTrial] Replay ghost '{id}' not found.");
                return;
            }
            Spectated = GhostPlayer.Spawn(data, entry, root, race, true);
            ghosts.Add(Spectated);
            var camera = race.ChaseCamera;
            if (camera == null) return;
            camera.Target = Spectated;
            camera.SnapToTarget();
        }

        List<GhostEntry> PickGhosts()
        {
            var session = race.Session;
            var variant = race.Variant.Key;
            var max = Mathf.Max(1, GameRoot.Instance.Config.maxGhosts);
            var picked = new List<GhostEntry>();
            var ids = new HashSet<string>();
            if (session.raceOwnBest)
            {
                var best = Store.Best(race.Track.Id, variant, race.Laps, session.difficulty);
                if (best != null && ids.Add(best.Id)) picked.Add(best);
            }
            foreach (var id in session.ghostIds)
            {
                if (picked.Count >= max) break;
                if (string.IsNullOrEmpty(id) || ids.Contains(id)) continue;
                var entry = Store.Find(id);
                if (entry != null && entry.header.trackId == race.Track.Id && entry.header.engineClass == (int)session.difficulty
                    && GhostCompatibilityRules.Matches(entry.header, variant, race.Laps) && ids.Add(entry.Id))
                    picked.Add(entry);
            }
            return picked;
        }

        IEnumerator LoadGhosts(List<GhostEntry> picked, Transform root)
        {
            var started = Time.realtimeSinceStartup;
            var store = Store;
            var loads = new Task<GhostData>[picked.Count];
            for (var i = 0; i < picked.Count; i++)
            {
                var entry = picked[i];
                loads[i] = Task.Run(() => store.Load(entry));
            }
            var frameStart = Time.realtimeSinceStartup;
            for (var i = 0; i < picked.Count; i++)
            {
                while (!loads[i].IsCompleted)
                {
                    yield return null;
                    frameStart = Time.realtimeSinceStartup;
                }
                if (loads[i].IsFaulted) Debug.LogWarning($"[TimeTrial] Could not load ghost {picked[i].Id}: {loads[i].Exception?.GetBaseException().Message}");
                var data = loads[i].Status == TaskStatus.RanToCompletion ? loads[i].Result : null;
                if (data != null) ghosts.Add(GhostPlayer.Spawn(data, picked[i], root, race, false));
                LoadProgress = (i + 1f) / picked.Count;
                if (i + 1 < picked.Count && Time.realtimeSinceStartup - frameStart > SpawnBudgetSeconds)
                {
                    yield return null;
                    frameStart = Time.realtimeSinceStartup;
                }
            }
            Reference = ghosts.Count > 0 ? ghosts[0] : null;
            Debug.Log($"[TimeTrial] {race.Variant}: {ghosts.Count} ghost(s) in {Time.realtimeSinceStartup - started:0.00} s.");
            MarkGhostsLoaded();
        }

        /// <summary>Starts the recording at the start signal.</summary>
        public void OnGo()
        {
            if (recorder != null) recorder.Begin();
        }

        void Update()
        {
            if (race == null) return;
            if (IsReplay) UpdateReplayCamera();
            else if (race.LocalPlayer != null) CheckSplit(race.LocalPlayer);
        }

        void LateUpdate()
        {
            if (race == null || !GhostsLoaded || ghosts.Count == 0) return;
            var count = ghosts.Count;
            var budget = Mathf.Max(1, GameRoot.Instance.Config.ghostDetailCount);
            var cam = race.RaceCamera;
            if (detailed == null || detailed.Length != count)
            {
                detailed = new bool[count];
                detailScores = new float[count];
            }
            var eye = cam != null ? cam.transform.position : Vector3.zero;
            for (var i = 0; i < count; i++)
            {
                var g = ghosts[i];
                detailed[i] = g == Reference || g == Spectated || cam == null;
                detailScores[i] = g.isActiveAndEnabled
                    ? (g.transform.position - eye).sqrMagnitude * (g.Detailed ? DetailKeepFactor * DetailKeepFactor : 1f)
                    : float.PositiveInfinity;
            }
            for (var n = 0; n < budget; n++)
            {
                var nearest = -1;
                for (var i = 0; i < count; i++)
                    if (!detailed[i] && detailScores[i] < float.PositiveInfinity && (nearest < 0 || detailScores[i] < detailScores[nearest]))
                        nearest = i;
                if (nearest < 0) break;
                detailed[nearest] = true;
            }
            for (var i = 0; i < count; i++) ghosts[i].SetDetailed(detailed[i]);
        }

        void UpdateReplayCamera()
        {
            var camera = race.ChaseCamera;
            if (Spectated == null || camera == null) return;
            if (Spectated.Finished && camera.CurrentMode == ChaseCamera.Mode.Chase) camera.CurrentMode = ChaseCamera.Mode.Finished;
            else if (!Spectated.Finished && camera.CurrentMode == ChaseCamera.Mode.Finished) camera.CurrentMode = ChaseCamera.Mode.Chase;
        }

        /// <summary>Length of the watched recording in seconds, 0 outside replays.</summary>
        public float ReplayLength => Spectated != null ? Spectated.Data.Duration : 0f;

        /// <summary>Jumps a replay to a race time in seconds. Does nothing before the start signal.</summary>
        public void Seek(float seconds)
        {
            if (!IsReplay || Spectated == null || !race.ClockRunning) return;
            var dt = (double)Time.fixedDeltaTime;
            var share = race.RenderSeconds / dt - race.RaceTicks;
            race.SeekReplayTicks((int)Math.Round(Mathf.Clamp(seconds, 0f, ReplayLength) / dt - share));
            Spectated.Resync(race.RenderSeconds);
            UpdateReplayCamera();
            if (race.ChaseCamera != null) race.ChaseCamera.SnapToTarget();
        }

        void CheckSplit(Kart player)
        {
            var laps = player.Progress.LapTimes.Count;
            if (laps <= lapsSeen) return;
            lapsSeen = laps;
            var reference = Reference != null ? Reference.Data.header : null;
            var delta = reference != null && reference.lapTimes.Length >= laps
                ? player.Progress.LapStartTime - reference.LapEndTime(laps)
                : float.NaN;
            Split?.Invoke(laps, delta);
        }

        /// <summary>True a moment after the watched recording ended, or when there is no watched ghost.</summary>
        public bool ReplayOver => Spectated == null || Spectated.ShownTime >= Spectated.Data.Duration + GameRoot.Instance.Config.replayEndSeconds;

        /// <summary>Stops the recording at the end of the race and stores the run if the player finished.</summary>
        public void Complete()
        {
            if (recorder == null) return;
            recorder.Stop();
            var player = race.LocalPlayer;
            if (player == null || !player.Progress.Finished || recorder.FrameCount < 2 || Run != null) return;
            var root = GameRoot.Instance;
            var hadId = !string.IsNullOrEmpty(root.Settings.playerId);
            var header = CreateRunHeader(player, root);
            if (!hadId) root.SaveSettings();
            Run = recorder.Build(header);
            StoreRun();
        }

        GhostHeader CreateRunHeader(Kart player, GameRoot root)
        {
            var settings = root.Settings;
            var track = race.Track;
            var session = race.Session;
            return new GhostHeader
            {
                id = Guid.NewGuid().ToString("N"),
                gameBuild = BuildInfo.Commit,
                rulesVersion = RulesVersion.Current,
                playerName = settings.SignatureName,
                playerId = settings.EnsurePlayerId(),
                dateUtcTicks = DateTime.UtcNow.Ticks,
                trackId = track.Id,
                trackPackId = track.OwnerPackId,
                trackPackVersion = track.OwnerPackCommit,
                trackVersion = race.Variant.ContentVersion,
                variant = race.Variant.Key,
                kartId = player.KartDef != null ? player.KartDef.Id : "",
                kartVersion = player.KartDef != null ? player.KartDef.contentVersion : 0,
                characterId = player.Character != null ? player.Character.Id : "",
                engineClass = (int)session.difficulty,
                engineClassLabel = root.Config.GetDifficulty(session.difficulty).label,
                laps = race.Laps,
                tickSeconds = Time.fixedDeltaTime,
                speedScale = player.Physics.SpeedScale,
                finishTime = player.Progress.FinishTime,
                lapTimes = player.Progress.LapTimes.ToArray(),
                cosmetics = player.Setup?.cosmetics != null ? new List<Cosmetics.CosmeticChoice>(player.Setup.cosmetics) : new List<Cosmetics.CosmeticChoice>(),
            };
        }

        void StoreRun()
        {
            try
            {
                Saved = Store.SaveRun(Run);
                if (Saved.newRecord) MHK.Online.OnlineTimeTrials.AutoUploadBest(Saved.entry);
                Debug.Log($"[TimeTrial] Run {UI.UiText.Clock(Run.header.finishTime)} stored ({Saved.entry?.kind}, " +
                          $"new record: {Saved.newRecord}, {Run.frames.Length} ticks).");
            }
            catch (Exception e)
            {
                Debug.LogError($"[TimeTrial] Could not store the run: {e.Message}");
            }
        }

        /// <summary>Creates a session that replays a ghost.</summary>
        public static GameSession ReplaySession(GhostEntry entry)
        {
            var s = new GameSession
            {
                mode = GameMode.TimeTrial,
                difficulty = (Difficulty)entry.header.engineClass,
                laps = Mathf.Max(1, entry.header.laps),
                lapsFromTrack = false,
                powerupsEnabled = false,
                slipstream = false,
                replayGhostId = entry.Id,
            };
            s.trackIds.Add(entry.header.trackId);
            s.variants.Add(entry.header.variant ?? "");
            return s;
        }
    }
}
