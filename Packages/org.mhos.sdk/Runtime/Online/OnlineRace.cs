using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>
    /// Connects one online race to the server, from its setup until the player is back in the lobby. One player's game, the
    /// AI host, simulates the AI karts for everyone.
    /// </summary>
    [DefaultExecutionOrder(-90)]
    public sealed partial class OnlineRace : MonoBehaviour
    {
        [AutoStaticsCleanup] public static OnlineRace Current { get; private set; }

        public RaceSetup Setup { get; private set; }
        public long RaceId => Setup.raceId;
        public int LocalSlot => Setup.yourSlot;
        /// <summary>Whether the local player is the only human in the race.</summary>
        public bool Solo => humans == 1;
        /// <summary>Whether the race counts towards the lobby's set. A solo race in a public lobby does not.</summary>
        public bool InSet => Setup.setRace > 0;
        /// <summary>Slot of the player whose game simulates the AI karts, or NoSlot without AI.</summary>
        public int AiHostSlot { get; private set; }
        public uint Epoch { get; private set; }
        bool awaitingMotionRecovery;
        /// <summary>Whether this client simulates the AI karts. After a change of host this stays false until their last states arrive.</summary>
        public bool IsAiHost => AiHostSlot == LocalSlot && !LocalLeft && !awaitingMotionRecovery;
        public int AiCount => aiSlots.Count;
        public bool Battle => Setup.Battle;

        /// <summary>The race content this client loaded, null before that. The server's plan replaces it.</summary>
        public RaceLoaded Loaded { get; private set; }

        /// <summary>Whether the server has set the time of the start signal.</summary>
        public bool HasGo => goServerMs != 0;
        /// <summary>Server time of the start signal in Unix milliseconds, 0 until it is known.</summary>
        public long GoServerMs => goServerMs;
        /// <summary>Estimated server time in Unix milliseconds. It is the local time until <see cref="ClockSynced"/>.</summary>
        public double ServerNowMs => udp != null ? udp.ServerNowMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        public bool ClockSynced => udp != null && udp.Synced;
        /// <summary>Whether the countdown can start. It waits for the clock sync, but only for <see cref="ClockWaitSeconds"/>.</summary>
        public bool ClockReady => ClockSynced || (HasGo && Time.realtimeSinceStartup - goReceivedAt > ClockWaitSeconds);
        /// <summary>How long the start waits for the clock sync before it uses the local clock.</summary>
        public const float ClockWaitSeconds = 2f;
        /// <summary>Seconds until the start signal, infinite until its time is known.</summary>
        public double SecondsToGo => HasGo ? (goServerMs - ServerNowMs) / 1000.0 : double.PositiveInfinity;

        /// <summary>Converts a time from <see cref="Time.timeAsDouble"/> to server time in Unix milliseconds.</summary>
        public double ServerMsAtGameTime(double gameSeconds) =>
            udp != null && gameClockKnown ? (gameSeconds - gameMinusUdpSeconds) * 1000.0 + udp.ClockOffsetMs : ServerNowMs;

        /// <summary>Server time in Unix milliseconds when the first kart finished, 0 before that. Battles and Last Man Standing never set it.</summary>
        public long FirstFinishServerMs { get; private set; }
        public bool AnyFinished => FirstFinishServerMs != 0;
        /// <summary>Seconds until the race ends, infinite until the first kart finished.</summary>
        public double FinishWaitSecondsLeft =>
            AnyFinished ? Math.Max(0.0, Setup.finishWait - (ServerNowMs - FirstFinishServerMs) / 1000.0) : double.PositiveInfinity;
        /// <summary>Whether this is a Last Man Standing race, where the server decides who is knocked out.</summary>
        public bool LastManStanding => Setup.LastManStanding;

        /// <summary>Physics steps since the start signal, 0 before it.</summary>
        public int Tick => RaceManager.Current != null ? RaceManager.Current.RaceTicks : 0;

        /// <summary>Whether the server removed the local player from the race.</summary>
        public bool LocalLeft { get; private set; }
        public int LocalLeftOutcome { get; private set; }
        public string LocalLeftMessage { get; private set; } = "";

        /// <summary>The server's result of this race, null until it arrives.</summary>
        public RaceResults Results { get; private set; }

        /// <summary>Name of someone who waits for this solo race to end, null if nobody does.</summary>
        public string JoinWaitingUser { get; private set; }
        /// <summary>Whether the player asked to end the solo race early.</summary>
        public bool EndRequested { get; private set; }

        /// <summary>Raised with the slot and new state of a kart that another client simulates. The state is reused afterwards, so don't keep it.</summary>
        public event Action<int, KartState> RemoteState;
        /// <summary>Raised for each message of this race, after the race has handled it.</summary>
        public event Action<IRacePush> Pushed;
        /// <summary>Raised at the start signal.</summary>
        public event Action Going;
        public event Action ResultsArrived;

        OnlineRaceUdp udp;
        long goServerMs;
        readonly Dictionary<int, Kart> kartsBySlot = new();
        readonly Dictionary<int, int> rttBySlot = new();
        readonly HashSet<int> leftSlots = new();
        readonly HashSet<int> aiSlots = new();
        readonly HashSet<Kart> aiKarts = new();
        readonly HashSet<int> aiFinishSent = new(), aiFinished = new();
        int humans;
        float previousMaxDeltaTime;
        /// <summary>Longest frame in seconds that physics catches up with, so the race keeps pace with the server after a hitch.</summary>
        const float OnlineMaxDeltaTime = 0.25f;
        bool startRequested;
        bool ending;
        float goReceivedAt;
        bool endAtLineArmed;

        /// <summary>Returns the kart in a slot, null if it left or has not spawned.</summary>
        public Kart KartOf(int slot) => kartsBySlot.TryGetValue(slot, out var k) && k != null ? k : null;

        /// <summary>Returns the slot of a kart, or NoSlot if it is not in this race.</summary>
        public int SlotOf(Kart kart)
        {
            if (kart == null) return RaceProtocol.NoSlot;
            foreach (var pair in kartsBySlot)
                if (pair.Value == kart) return pair.Key;
            return RaceProtocol.NoSlot;
        }

        /// <summary>Returns a racer's round trip time to the server in milliseconds, 0 if unknown.</summary>
        public int RttMs(int slot)
        {
            if (slot == LocalSlot) return udp != null ? udp.RttMs : 0;
            return rttBySlot.TryGetValue(slot, out var ms) ? ms : 0;
        }

        /// <summary>Whether <see cref="RttMs"/> was measured. A measured time can also be 0.</summary>
        public bool RttKnown(int slot) => slot == LocalSlot ? udp != null && udp.Synced : rttBySlot.ContainsKey(slot);

        /// <summary>Whether a racer has loaded the race. For other racers this is true once their kart states arrive.</summary>
        public bool IsLoaded(int slot) => slot == LocalSlot ? Loaded != null : rttBySlot.ContainsKey(slot) && !leftSlots.Contains(slot);

        /// <summary>Sends a message to the server. Returns false if it could not be sent.</summary>
        public bool Notify(IRaceNotify m)
        {
            if (m == null || ending || Recovering && m.Type != RaceProtocol.PlanAck) return false;
            try
            {
                if (m.Type is RaceProtocol.RaceLoaded or RaceProtocol.UnknownContent or RaceProtocol.PlanAck)
                    return OnlineService.Notify(m.Type, m.Write);
                if (OnlineService.Notify(RaceRecovery.Owned, w =>
                {
                    w.U32(Epoch);
                    w.U16(m.Type);
                    m.Write(w);
                })) return true;
                Debug.LogWarning($"[OnlineRace] Notify {m.Type} not sent: not connected.");
            }
            catch (ArgumentException e)
            {
                Debug.LogException(e);
            }
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Listen()
        {
            OnlineService.PushReceived -= OnServicePush;
            OnlineService.PushReceived += OnServicePush;
        }

        static void OnServicePush(ushort type, WireReader body)
        {
            if (type != RaceProtocol.ProjectileGone && type is not (>= 540 and <= RaceRecovery.Snapshot) &&
                (type < RaceProtocol.RaceSetup || type > RaceProtocol.AiHost || type == RaceProtocol.RaceResults)) return;
            try
            {
                if (type == RaceProtocol.RaceSetup)
                {
                    Begin(RaceSetup.Read(body));
                    return;
                }
                if (type == RaceRecovery.Event)
                {
                    if (Current != null) Current.ReceiveEvent(body);
                    return;
                }
                if (type == RaceRecovery.Snapshot)
                {
                    if (Current != null) Current.Restore(RaceRecovery.Read(body));
                    return;
                }
                var push = ReadPush(type, body);
                if (push != null && Current != null && push.RaceId == Current.RaceId) Current.Handle(push);
            }
            catch (WireFormatException e)
            {
                Debug.LogWarning($"[OnlineRace] Malformed race push {type}: {e.Message}");
            }
        }

        internal static IRacePush ReadPush(ushort type, WireReader r) => type switch
        {
            RaceProtocol.RacePlan => RacePlan.Read(r),
            RaceProtocol.RaceGo => RaceGo.Read(r),
            RaceProtocol.ItemGranted => ItemGranted.Read(r),
            RaceProtocol.ItemBoxTaken => ItemBoxTaken.Read(r),
            RaceProtocol.ItemDenied => ItemDenied.Read(r),
            Inventory.Push => Inventory.Read(r),
            RaceProtocol.ItemUsed => ItemUsed.Read(r),
            RaceProtocol.ItemUseRejected => ItemUseRejected.Read(r),
            RaceProtocol.ProjectileCorrect => ProjectileCorrect.Read(r),
            RaceProtocol.ProjectileGone => ProjectileGone.Read(r),
            RaceProtocol.HitApplied => HitApplied.Read(r),
            RaceProtocol.HitForce => HitForce.Read(r),
            ContactApplied.Push => ContactApplied.Read(r),
            EffectEnded.Push => EffectEnded.Read(r),
            RaceProtocol.PlayerFinished => PlayerFinished.Read(r),
            RaceProtocol.PlayerLeftRace => PlayerLeftRace.Read(r),
            RaceProtocol.Eliminated => Eliminated.Read(r),
            RaceProtocol.BridgeTriggered => BridgeTriggered.Read(r),
            RaceProtocol.AiHost => AiHost.Read(r),
            _ => null,
        };

        static void Begin(RaceSetup setup)
        {
            var root = GameRoot.Instance;
            if (root == null) return;
            var lobby = OnlineLobby.Current;
            if (lobby == null || lobby.summary.lobbyId != setup.lobbyId)
            {
                Debug.Log($"[OnlineRace] Ignored the setup of race {setup.raceId}: not in lobby {setup.lobbyId}.");
                return;
            }
            var running = RaceManager.Current;
            if (running != null && !running.IsOnline && !running.IsAttract)
            {
                Debug.Log($"[OnlineRace] Ignored the setup of race {setup.raceId}: an offline race is running.");
                return;
            }
            if (Current != null) Current.End();
            var go = new GameObject($"Online race {setup.raceId}");
            go.transform.SetParent(root.transform, false);
            var race = go.AddComponent<OnlineRace>();
            race.Setup = setup;
            race.raceServer = OnlineService.EndpointText;
            race.AiHostSlot = setup.aiHost;
            race.Epoch = setup.aiHost == RaceProtocol.NoSlot ? 0u : 1u;
            foreach (var s in setup.grid)
                if (s.ai) race.aiSlots.Add(s.slot);
                else race.humans++;
            Current = race;
            BackgroundRun.Keep(race, true);
            race.previousMaxDeltaTime = Time.maximumDeltaTime;
            Time.maximumDeltaTime = Mathf.Max(Time.maximumDeltaTime, OnlineMaxDeltaTime);
            race.udp = new OnlineRaceUdp(OnlineService.EndpointHost, setup, race.Epoch);
            Debug.Log($"[OnlineRace] Race {setup.raceId} on {setup.trackId}: slot {setup.yourSlot} of {setup.grid.Count}, " +
                      $"{race.aiSlots.Count} AI (host slot {setup.aiHost}), UDP {OnlineService.EndpointHost}:{setup.udpPort}.");
            OnlineLobby.ResultsReceived += race.TakeResults;
            OnlineLobby.SoloRaceJoinWaiting += race.OnJoinWaiting;
            OnlineLobby.Changed += race.OnLobbyChanged;
            race.startRequested = true;
        }

        void Update()
        {
            if (LocalLeft && !HasGo && !SceneFlow.Busy && !ending)
            {
                End();
                OnlineLobby.ReturnToLobby();
                return;
            }
            if (startRequested && !SceneFlow.Busy)
            {
                startRequested = false;
                SceneFlow.StartSession(BuildSession(Setup));
            }
            SyncGameClock();
            PumpUdp();
            UpdateConnection();
        }

        void FixedUpdate()
        {
            ServerStepTick = HasGo && ClockSynced
                ? (ServerMsAtGameTime(Time.fixedTimeAsDouble) - GoServerMs) * RaceProtocol.TickRate / 1000.0
                : null;
            PumpUdp();
            if (Recovering || ++fixedSteps % StateEveryTicks != 0) return;
            SendLocalState();
            SendAiStates();
        }

        void OnLobbyChanged()
        {
            if (!OnlineLobby.InLobby && !ending) Abandon("No longer in the lobby");
        }

        void Abandon(string why)
        {
            Debug.LogWarning($"[OnlineRace] {why}; leaving the race.");
            End();
            if (!SceneFlow.Busy) OnlineLobby.ReturnToLobby();
        }

        void OnJoinWaiting(string username)
        {
            if (Solo && Results == null) JoinWaitingUser = string.IsNullOrEmpty(username) ? "Someone" : username;
        }

        /// <summary>Ends a solo race so the waiting player can join. The local player then counts as not finished.</summary>
        public async void EndSoloRaceEarly()
        {
            if (!Solo || EndRequested || Results != null) return;
            EndRequested = true;
            var r = await OnlineLobby.EndRaceEarly();
            if (!r.Ok && this != null)
            {
                EndRequested = false;
                Debug.LogWarning($"[OnlineRace] End race early failed: {r.message}");
            }
        }

        /// <summary>Closes the online race. The caller has to change the scene.</summary>
        public void End()
        {
            if (ending) return;
            LogStats();
            Teardown();
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (!ending) Teardown();
        }

        void Teardown()
        {
            ending = true;
            OnlineLobby.ResultsReceived -= TakeResults;
            OnlineLobby.SoloRaceJoinWaiting -= OnJoinWaiting;
            OnlineLobby.Changed -= OnLobbyChanged;
            ReleaseSentKarts();
            udp?.Dispose();
            udp = null;
            BackgroundRun.Keep(this, false);
            Time.maximumDeltaTime = previousMaxDeltaTime;
            if (Current == this) Current = null;
        }

        static GameSession BuildSession(RaceSetup s)
        {
            var session = new GameSession
            {
                mode = s.Battle ? GameMode.Battle : s.LastManStanding ? GameMode.LastManStanding : GameMode.SingleRace,
                difficulty = (Difficulty)Mathf.Clamp(s.engineClass, 0, EngineClassCount - 1),
                lapsFromTrack = s.laps == 0,
                laps = s.laps == 0 ? 3 : s.laps,
                powerupsEnabled = s.items,
                online = true,
                ghostItems = s.ghostItems,
                slipstream = s.slipstream,
                racerCollisions = s.racerCollisions,
            };
            session.trackIds.Add(s.trackId);
            session.variants.Add(s.variant);
            foreach (var o in s.itemOdds) session.powerupOdds.Add(new PowerupOdds { id = o.powerupId, percent = o.percent });
            var root = GameRoot.Instance;
            foreach (var slot in s.grid)
            {
                var local = slot.slot == s.yourSlot;
                session.racers.Add(new RacerSetup
                {
                    characterId = slot.characterId,
                    kartId = slot.kartId,
                    isHuman = local,
                    playerIndex = local ? 0 : -1,
                    displayName = slot.ai ? CharacterName(slot.characterId) : slot.username,
                    onlineSlot = slot.slot,
                    country = slot.country,
                    platform = slot.platform,
                    cosmetics = CosmeticsOf(slot, local, s.seed, root),
                });
            }
            session.ResetStandings();
            return session;
        }

        static List<Cosmetics.CosmeticChoice> CosmeticsOf(RaceSlot slot, bool local, ulong seed, GameRoot root)
        {
            if (local) return Cosmetics.CosmeticWardrobe.WornChoices(root.Settings, root.Content);
            if (!slot.ai || !root.Settings.aiCosmetics) return slot.cosmetics;
            return Cosmetics.CosmeticWardrobe.RandomOutfit(root.Content, new System.Random(unchecked((int)seed * 31 + slot.slot)));
        }

        /// <summary>Returns the name of an AI driver, or the character's id if it is not installed.</summary>
        public static string CharacterName(string characterId)
        {
            var root = GameRoot.Instance;
            var c = root != null && !string.IsNullOrEmpty(characterId) ? root.Content.Get<CharacterDefinition>(characterId) : null;
            return c != null ? c.DisplayName : characterId ?? "";
        }

        /// <summary>Assigns a kart to its slot. The race calls this when it spawns the kart.</summary>
        public void Register(int slot, Kart kart)
        {
            if (slot < 0 || kart == null) return;
            kartsBySlot[slot] = kart;
            if (slot == LocalSlot) WatchLocalKart(kart);
            else if (aiSlots.Contains(slot))
            {
                aiKarts.Add(kart);
                HostOrFollow(slot, kart);
            }
            else if (kart.TryGetComponent<RemoteKart>(out var remote)) RegisterRemote(slot, remote);
        }

        public bool IsAi(int slot) => aiSlots.Contains(slot);

        public bool IsAiKart(Kart kart) => kart != null && aiKarts.Contains(kart);

        /// <summary>Tells the server that the track and karts are ready, or why this client can't race.</summary>
        public void SendLoaded(RaceLoaded loaded)
        {
            if (LocalLeft || ending) return;
            loaded.raceId = RaceId;
            loaded.revision = Setup.revision;
            if (!Setup.slipstream) loaded.effects.RemoveAll(id => string.Equals(id, KartSlipstream.EffectId, StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(loaded.problem)) BuildContactRules(loaded);
            if (loaded.boxes.Count > RaceProtocol.MaxItemBoxes || loaded.bridges.Count > RaceProtocol.MaxBridges)
                loaded.problem = $"Track {loaded.trackId} has too many boxes or bridges for online play.";
            if (loaded.pool.Count > RaceProtocol.MaxPool || loaded.effects.Count > RaceProtocol.MaxEffects ||
                loaded.contactRules.Count > RaceProtocol.MaxPool || loaded.specialPool.Count > RaceProtocol.MaxPool ||
                loaded.randomSpecials.Count > RaceProtocol.MaxPool)
                loaded.problem = "Too many powerups or effects. Reduce the selected gameplay packs.";
            if (!string.IsNullOrEmpty(loaded.problem))
            {
                ReportLoadProblem(loaded.problem);
                return;
            }
            Loaded = loaded;
            Notify(loaded);
            Debug.Log($"[OnlineRace] Loaded: track version {loaded.trackVersion}, variant '{loaded.variant}', {loaded.laps} laps, {loaded.boxes.Count} boxes, " +
                      $"{loaded.pool.Count} pool entries, {loaded.effects.Count} effects.");
        }

        /// <summary>Lists the status effect ids of a lobby's packs, or of all packs if null. Every client needs the same order.</summary>
        public static List<string> EffectTable(ContentRegistry registry, IReadOnlyList<string> packs)
        {
            var ids = new List<string>();
            foreach (var def in registry.Effective)
                if (def is StatusEffectDefinition e && (packs == null || ContentManifests.IsLobbyContent(registry, e, packs)))
                    ids.Add(e.Id.ToLowerInvariant());
            ids.Sort(StringComparer.Ordinal);
            return ids;
        }

        /// <summary>Called by the race in the physics step of the start signal.</summary>
        public void OnGo() => Going?.Invoke();

        /// <summary>Reports a finish to the server if this client simulates the kart. Ignores battles and Last Man Standing.</summary>
        public void OnKartFinished(Kart kart, RacerProgress p)
        {
            if (kart == null || Battle || LastManStanding || kart.Eliminated) return;
            int slot;
            if (kart == localKart)
            {
                if (LocalLeft) return;
                slot = RaceProtocol.NoSlot;
            }
            else if (IsAiHost && IsAiKart(kart))
            {
                slot = SlotOf(kart);
                if (!aiFinishSent.Add(slot) || aiFinished.Contains(slot)) return;
            }
            else return;
            NoteFinish(p.FinishTime);
            var m = new Finished { raceId = RaceId, finishMs = Mathf.RoundToInt(p.FinishTime * 1000f), tick = Tick, slot = slot };
            foreach (var lap in p.LapTimes) m.lapMs.Add(Mathf.RoundToInt(lap * 1000f));
            if (!Notify(m) && kart == localKart) pendingFinish = m;
        }

        static int EngineClassCount
        {
            get
            {
                var root = GameRoot.Instance;
                return root != null && root.Config != null && root.Config.difficulties != null ? Mathf.Max(1, root.Config.difficulties.Length) : 1;
            }
        }

        void NoteFinish(float finishSeconds)
        {
            if (Battle || LastManStanding || !HasGo) return;
            var at = goServerMs + (long)Math.Round(finishSeconds * 1000.0);
            if (FirstFinishServerMs == 0 || at < FirstFinishServerMs) FirstFinishServerMs = at;
            if (!Setup.endAtLine || endAtLineArmed) return;
            endAtLineArmed = true;
            foreach (var kart in kartsBySlot.Values)
                if (kart != null) kart.Progress.FinishAtNextLine();
        }

        /// <summary>Stores the server's result. Ignores results of other races.</summary>
        public void TakeResults(RaceResults results)
        {
            if (results == null || results.raceId != RaceId || Results != null) return;
            Results = results;
            ResultsArrived?.Invoke();
        }

        void Handle(IRacePush push)
        {
            switch (push)
            {
                case RacePlan plan:
                    AcceptPlan(plan);
                    break;
                case RaceGo g:
                    if (PlanRevision == 0 || PlanRevision != Setup.revision || LocalLeft) return;
                    goServerMs = g.goMs;
                    goReceivedAt = Time.realtimeSinceStartup;
                    Debug.Log($"[OnlineRace] GO in {SecondsToGo:0.000} s (clock {(udp != null && udp.Synced ? "synced" : "not synced")}, RTT {RttMs(LocalSlot)} ms).");
                    break;
                case ContactApplied contact:
                    ApplyContact(contact);
                    break;
                case EffectEnded ended:
                    EndContact(ended);
                    break;
                case PlayerFinished f:
                    if (IsAi(f.slot)) FinishAi(f);
                    else FinishRemote(f);
                    break;
                case AiHost h:
                    if (h.epoch <= Epoch) return;
                    ChangeAiHost(h.slot, h.epoch);
                    break;
                case PlayerLeftRace left:
                    RemoveRacer(left);
                    break;
            }
            Pushed?.Invoke(push);
        }

        void FinishRemote(PlayerFinished f)
        {
            NoteFinish(f.finishMs / 1000f);
            var kart = KartOf(f.slot);
            if (kart == null || !kart.IsRemote) return;
            var laps = new List<float>(f.lapMs.Count);
            foreach (var ms in f.lapMs) laps.Add(ms / 1000f);
            kart.Progress.SetRemoteLapTimes(laps);
            kart.Progress.ServerFinish(f.finishMs / 1000f, FinishedLaps(f));
        }

        void FinishAi(PlayerFinished f)
        {
            aiFinished.Add(f.slot);
            NoteFinish(f.finishMs / 1000f);
            var kart = KartOf(f.slot);
            if (kart == null) return;
            if (kart.IsRemote)
            {
                var laps = new List<float>(f.lapMs.Count);
                foreach (var ms in f.lapMs) laps.Add(ms / 1000f);
                kart.Progress.SetRemoteLapTimes(laps);
            }
            kart.Progress.ServerFinish(f.finishMs / 1000f, FinishedLaps(f));
        }

        static int FinishedLaps(PlayerFinished f) => f.lapMs.Count > 0 ? f.lapMs.Count : int.MaxValue;

        internal void ChangeAiHost(int slot, uint epoch)
        {
            if (epoch <= Epoch) return;
            Epoch = epoch;
            udp?.ChangeEpoch(epoch);
            AiHostSlot = slot;
            awaitingMotionRecovery = HasGo && slot == LocalSlot;
            aiFinishSent.Clear();
            Debug.Log($"[OnlineRace] AI host is slot {slot}, epoch {epoch}.");
            foreach (var ai in aiSlots)
            {
                var kart = KartOf(ai);
                if (kart == null) continue;
                if (remotes.TryGetValue(ai, out var remote) && remote != null) remote.ResetMotion();
                HostOrFollow(ai, kart);
                Powerups.OnlineItems.ForgetMotion(ai);
            }
        }

        internal void CompleteMotionRecovery()
        {
            if (!awaitingMotionRecovery) return;
            awaitingMotionRecovery = false;
            foreach (var ai in aiSlots)
            {
                var kart = KartOf(ai);
                if (kart == null) continue;
                HostOrFollow(ai, kart);
                if (kart.Progress.Finished) OnKartFinished(kart, kart.Progress);
            }
        }

        void RemoveRacer(PlayerLeftRace left)
        {
            if (left.slot == LocalSlot)
            {
                LocalLeft = true;
                LocalLeftOutcome = left.outcome;
                LocalLeftMessage = left.message ?? "";
                if (!HasGo) planProblem = LocalLeftMessage;
                var own = KartOf(left.slot);
                if (own != null) own.ControlsEnabled = false;
                Debug.Log($"[OnlineRace] Removed from the race (outcome {left.outcome}): {left.message}");
                return;
            }
            leftSlots.Add(left.slot);
            var kart = KartOf(left.slot);
            kartsBySlot.Remove(left.slot);
            rttBySlot.Remove(left.slot);
            if (kart != null && kart.TryGetComponent<RemoteKart>(out var remote))
            {
                leftStats.Add(remote.StatsReport() + " (left)");
                remote.Leave();
            }
        }

        public bool HasLeft(int slot) => leftSlots.Contains(slot);
    }
}
