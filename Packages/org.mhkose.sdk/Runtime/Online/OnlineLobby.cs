using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MHK.Core;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>Where the announcement of the loaded content stands (ContentHello, needed before any lobby request).</summary>
    public enum ContentAnnouncement
    {
        /// <summary>Not logged in, or the content or connection changed since the last announcement.</summary>
        None,
        Announcing,
        Announced,
        /// <summary>The server refused it or did not answer: <see cref="OnlineLobby.ContentError"/>.</summary>
        Failed,
    }

    /// <summary>
    /// Lobbies on the server (docs/protocol.md, multiplayer): announces the loaded content after every login, reconnect
    /// and content reload (answering the manifests the server asks for), lists the public lobbies, joins, creates and
    /// leaves lobbies, and keeps the lobby the player is in up to date from the lobby pushes. Main thread only; failures
    /// are results, never exceptions. Races start from RaceSetup (OnlineRace) and come back with <see cref="ReturnToLobby"/>.
    /// </summary>
    public static partial class OnlineLobby
    {
        // Manifests of every pack in one frame: a few hundred KiB at most.
        static readonly TimeSpan ManifestTimeout = TimeSpan.FromSeconds(60);
        // Lobby countdowns compare with the server clock: refreshed by a ping now and then while in a lobby.
        const float ClockRefreshSeconds = 60f;

        [AutoStaticsCleanup] static LobbyState current;
        [AutoStaticsCleanup] static bool joining;
        [AutoStaticsCleanup] static LobbyState joiningState;
        [AutoStaticsCleanup] static RaceResults lastResults;
        [AutoStaticsCleanup] static LobbyLeftPush lastLeft;
        [AutoStaticsCleanup] static ContentAnnouncement content;
        [AutoStaticsCleanup] static string contentError;
        // Not generated: the cleanup would Dispose() the task, which throws while it still runs. ForgetRequests drops it.
        [NoAutoStaticsCleanup] static Task<OnlineResult> announcing;
        // What the last announcement (or failure) was for: account, content version and connection.
        [AutoStaticsCleanup] static ulong announcedAccount;
        [AutoStaticsCleanup] static int announcedVersion = -1;
        [AutoStaticsCleanup] static ContentRegistry announcedRegistry;
        [AutoStaticsCleanup] static int announcedConnection = -1;
        [AutoStaticsCleanup] static int connection;
        [AutoStaticsCleanup] static OnlineState lastState;
        [AutoStaticsCleanup] static long clockOffsetMs;
        [AutoStaticsCleanup] static float clockAt = -1f;
        [AutoStaticsCleanup] static bool clockPending;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ForgetRequests() => announcing = null;

        /// <summary>The lobby, the content announcement or the results changed (main thread).</summary>
        public static event Action Changed;

        /// <summary>Someone joined while this player is the only human racing (their name): the race may end early (<see cref="EndRaceEarly"/>).</summary>
        public static event Action<string> SoloRaceJoinWaiting;

        /// <summary>The result of a race arrived (also kept in <see cref="LastResults"/>).</summary>
        public static event Action<RaceResults> ResultsReceived;

        /// <summary>The player is no longer in the lobby: left, kicked, the lobby closed or the connection was lost.</summary>
        public static event Action<LobbyLeftPush> Left;

        /// <summary>The lobby the player is in, null when none.</summary>
        public static LobbyState Current => current;

        public static bool InLobby => current != null;

        /// <summary>The newest race result (of the current lobby), null before the first one.</summary>
        public static RaceResults LastResults => lastResults;

        /// <summary>Why the player last left a lobby without asking, null when they left themselves or never were in one.</summary>
        public static LobbyLeftPush LastLeft => lastLeft;

        /// <summary>The player saw why they left (<see cref="LastLeft"/>): it is not shown again.</summary>
        public static void ForgetLastLeft() => lastLeft = null;

        public static ContentAnnouncement Content => content;

        /// <summary>Why the announcement failed, null otherwise.</summary>
        public static string ContentError => contentError;

        /// <summary>A join link (<see cref="JoinLinks"/>) waits for the Online screen to log in and join, null when none.</summary>
        public static string PendingJoinCode
        {
            get => pendingJoinCode;
            internal set
            {
                pendingJoinCode = value;
                KeepRunningInBackground();
            }
        }

        [AutoStaticsCleanup] static string pendingJoinCode;

        /// <summary>The logged-in account's id as lobbies list it, 0 when logged out.</summary>
        public static long MyAccountId => OnlineService.Account != null ? unchecked((long)OnlineService.Account.id) : 0;

        /// <summary>The player's own member entry, null outside a lobby.</summary>
        public static LobbyMember Me => current?.Member(MyAccountId);

        /// <summary>The player owns the private room they are in.</summary>
        public static bool IsOwner => current != null && current.IsPrivate && (Me?.owner ?? false);

        /// <summary>The server clock now (Unix milliseconds), estimated from the last ping.</summary>
        public static long ServerNowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + clockOffsetMs;

        /// <summary>Seconds until the lobby's phase ends, 0 without a timer.</summary>
        public static float PhaseSecondsLeft => current == null || current.phaseEnds == 0 ? 0f : Mathf.Max(0f, (current.phaseEnds - ServerNowMs) / 1000f);

        static ContentRegistry Registry => GameRoot.Instance != null ? GameRoot.Instance.Content : null;

        /// <summary>
        /// Announces the loaded content unless that already happened for this login, connection and content (then it
        /// succeeds at once); concurrent callers share one announcement.
        /// </summary>
        public static Task<OnlineResult> EnsureContent()
        {
            if (!OnlineService.IsLoggedIn) return Task.FromResult(new OnlineResult(Status.NotLoggedIn, "Log in on the Account screen first."));
            if (announcing != null) return announcing;
            if (content == ContentAnnouncement.Announced && UpToDate) return Task.FromResult(OnlineResult.Success);
            announcing = AnnounceAsync();
            return announcing;
        }

        static bool UpToDate =>
            OnlineService.Account != null && announcedAccount == OnlineService.Account.id && announcedConnection == connection
            && Registry != null && Registry == announcedRegistry && announcedVersion == Registry.Version;

        static async Task<OnlineResult> AnnounceAsync()
        {
            var registry = Registry;
            var account = OnlineService.Account;
            var forConnection = connection;
            announcedRegistry = registry;
            SetContent(ContentAnnouncement.Announcing, null);
            try
            {
                var manifests = ContentManifests.Build(registry);
                var version = registry.Version;
                var hello = new ContentHelloRequest
                {
                    rulesVersion = RulesVersion.Current, gameplay = new List<GameplayPack>(manifests.Count), problem = ContentManifests.Problem,
                };
                foreach (var m in manifests)
                {
                    hello.packs.Add(new PackRef { packId = m.packId, commit = m.commit });
                    hello.gameplay.Add(m.gameplay);
                }
                var r = await OnlineService.Call(LobbyMessageType.ContentHello, hello.Write, ContentHelloAnswer.Read, true);
                if (!r.Ok) return Fail(r.result, account, version, forConnection);
                var owed = new List<PackManifest>();
                foreach (var m in manifests)
                    if (r.value.missing.Exists(id => string.Equals(id, m.packId, StringComparison.OrdinalIgnoreCase))) owed.Add(m);
                if (owed.Count > 0)
                {
                    var sent = await OnlineService.Call(LobbyMessageType.ContentManifests, w => PackManifest.WriteList(w, owed), _ => true, true, ManifestTimeout);
                    if (!sent.Ok) return Fail(sent.result, account, version, forConnection);
                }
                Debug.Log($"[Online] Content announced: {manifests.Count} packs, {owed.Count} manifests sent.");
                Remember(account, version, forConnection);
                SetContent(ContentAnnouncement.Announced, null);
                return OnlineResult.Success;
            }
            finally
            {
                announcing = null;
            }
        }

        static OnlineResult Fail(OnlineResult result, Account account, int version, int forConnection)
        {
            Remember(account, version, forConnection);
            SetContent(ContentAnnouncement.Failed, result.message);
            Debug.LogWarning($"[Online] Content announcement failed: {result.message}");
            return result;
        }

        static void Remember(Account account, int version, int forConnection)
        {
            announcedAccount = account != null ? account.id : 0;
            announcedVersion = version;
            announcedConnection = forConnection;
        }

        static void SetContent(ContentAnnouncement next, string error)
        {
            content = next;
            contentError = error;
            Changed?.Invoke();
        }

        /// <summary>Public lobbies (every category's instances) of this game version.</summary>
        public static async Task<OnlineResult<List<LobbySummary>>> ListLobbies()
        {
            var ready = await EnsureContent();
            if (!ready.Ok) return ready;
            return await OnlineService.Call(LobbyMessageType.ListLobbies, null, LobbySummary.ReadList, true);
        }

        /// <summary>Join by id. Players can compare packs in the room or spectate without the required mods.</summary>
        public static Task<OnlineResult> Join(LobbySummary lobby)
        {
            return JoinWith(LobbyMessageType.JoinLobby, w =>
            {
                w.I64(lobby.lobbyId);
                w.String("", LobbyLimits.Code);
            });
        }

        /// <summary>Joins a private room by its code (case and spaces ignored).</summary>
        public static Task<OnlineResult> JoinByCode(string code)
        {
            code = JoinLinks.NormalizeCode(code);
            if (code == null) return Task.FromResult(new OnlineResult(Status.BadRequest, "A room code has 6 letters and digits."));
            return JoinWith(LobbyMessageType.JoinLobby, w =>
            {
                w.I64(0);
                w.String(code, LobbyLimits.Code);
            });
        }

        /// <summary>Joins the fullest instance of public category <paramref name="category"/> that has room.</summary>
        public static Task<OnlineResult> QuickJoin(int category)
        {
            return JoinWith(LobbyMessageType.QuickJoin, w => w.U8((byte)category));
        }

        /// <summary>Opens a private room owned by the player.</summary>
        public static Task<OnlineResult> CreateRoom(RoomSettings settings)
        {
            return JoinWith(LobbyMessageType.CreateRoom, settings.Write);
        }

        static async Task<OnlineResult> JoinWith(ushort type, Action<WireWriter> body)
        {
            var ready = await EnsureContent();
            if (!ready.Ok) return ready;
            if (joining) return OnlineResult.Failed("Already joining a lobby.");
            joining = true;
            var r = await OnlineService.Call(type, body, LobbyState.Read, true);
            joining = false;
            var pushed = joiningState;
            joiningState = null;
            if (!r.Ok) return r.result;
            if (r.value.revision == 0)
            {
                await OnlineService.Call(LobbyMessageType.LeaveLobby, null, true);
                current = null;
                Changed?.Invoke();
                return new OnlineResult(Status.BadRequest, "The server did not send the room’s pack revision.");
            }
            lastLeft = null;
            if (current == null || current.summary.lobbyId != r.value.summary.lobbyId) lastResults = null;
            // A live update can arrive before the join response resumes on the main thread.
            var joined = r.value;
            if (pushed?.summary.lobbyId == joined.summary.lobbyId && pushed.revision >= joined.revision &&
                pushed.Member(MyAccountId)?.joined == joined.Member(MyAccountId)?.joined) joined = pushed;
            Apply(joined);
            RefreshClock();
            ChooseDefaultLoadout();
            return OnlineResult.Success;
        }

        public static Task<OnlineResult> Spectate(bool watch) => Request(LobbyMessageType.Spectate, w => w.Bool(watch));

        /// <summary>Changes the settings of the player's room (owner, while it waits).</summary>
        public static Task<OnlineResult> UpdateRoom(RoomSettings settings) =>
            Request(LobbyMessageType.UpdateRoom, settings.WriteFields, settings.WriteCollisions);

        /// <summary>Leaves the lobby (also when the server is gone: the lobby is forgotten here either way).</summary>
        public static async Task<OnlineResult> Leave()
        {
            if (current == null) return OnlineResult.Success;
            current = null;
            lastResults = null;
            lastLeft = null;
            Changed?.Invoke();
            return await OnlineService.Call(LobbyMessageType.LeaveLobby, null, true);
        }

        /// <summary>
        /// Chooses the player's driver and kart (lobby content), remembered as the next default. The cosmetics the player
        /// wears go with them.
        /// </summary>
        public static Task<OnlineResult> SetLoadout(string characterId, string kartId)
        {
            var settings = GameRoot.Instance.Settings;
            settings.lastOnlineCharacterId = characterId ?? "";
            settings.lastOnlineKartId = kartId ?? "";
            GameRoot.Instance.SaveSettings();
            return Request(LobbyMessageType.SetLoadout, w => WriteLoadout(w, characterId, kartId));
        }

        /// <summary>Sends the cosmetics the player wears now with the loadout it has in the lobby (none without one).</summary>
        public static void RefreshCosmetics()
        {
            var me = Me;
            if (me == null || !me.Participating || !me.HasLoadout) return;
            Request(LobbyMessageType.SetLoadout, w => WriteLoadout(w, me.characterId, me.kartId)).LogFailure("cosmetics");
        }

        // The cosmetics follow driver and kart, so servers that do not know them ignore them (bodies are append-only).
        static void WriteLoadout(WireWriter w, string characterId, string kartId)
        {
            w.String(characterId ?? "", LobbyLimits.ContentId);
            w.String(kartId ?? "", LobbyLimits.ContentId);
            var root = GameRoot.Instance;
            CosmeticWire.Write(w, Cosmetics.CosmeticWardrobe.WornChoices(root.Settings, root.Content), LobbyLimits.ContentId);
        }

        public static Task<OnlineResult> SetReady(bool ready) => Request(LobbyMessageType.SetReady, w => w.Bool(ready));

        /// <summary>Votes for the next track and its variant key while voting is open, "" = Random.</summary>
        public static Task<OnlineResult> Vote(string trackId, string variant) => Request(LobbyMessageType.Vote, w => TrackChoice(w, trackId, variant));

        /// <summary>
        /// Owner of a private room: starts the next race on <paramref name="trackId"/> with the variant key
        /// <paramref name="variant"/> (owner pick), or the voting ("").
        /// </summary>
        public static Task<OnlineResult> StartRace(string trackId, string variant) => Request(LobbyMessageType.StartRace, w => TrackChoice(w, trackId, variant));

        static void TrackChoice(WireWriter w, string trackId, string variant)
        {
            w.String(trackId ?? "", LobbyLimits.ContentId);
            w.String(variant ?? "", LobbyLimits.Variant);
        }

        /// <summary>
        /// Owner of an owner-pick race room, between sets: starts <paramref name="cupId"/> as the next set, its
        /// <paramref name="trackIds"/> in race order (the first race starts at once, <see cref="StartRace"/> runs the next ones).
        /// </summary>
        public static Task<OnlineResult> StartCup(string cupId, IReadOnlyList<string> trackIds) => Request(LobbyMessageType.StartCup, w =>
        {
            w.String(cupId ?? "", LobbyLimits.ContentId);
            LobbyWire.Strings(w, trackIds, LobbyLimits.CupTracks, LobbyLimits.ContentId);
        });

        /// <summary>Ends the player's race against AI early (someone waits to race them).</summary>
        public static Task<OnlineResult> EndRaceEarly() => Request(LobbyMessageType.EndRaceEarly, null);

        /// <summary>Removes a member: the room owner within the room, moderators anywhere (audit-logged).</summary>
        public static Task<OnlineResult> KickMember(long accountId, string reason) => Request(LobbyMessageType.KickMember, w =>
        {
            w.I64(accountId);
            w.String(LobbyWire.Clip(reason, LobbyLimits.KickReason), LobbyLimits.KickReason);
        });

        static async Task<OnlineResult> Request(ushort type, Action<WireWriter> body, Action<WireWriter> afterRevision = null)
        {
            var lobby = current;
            var ready = await EnsureContent();
            if (!ready.Ok) return ready;
            if (type is LobbyMessageType.KickMember or LobbyMessageType.EndRaceEarly) return await OnlineService.Call(type, body, true);
            if (lobby == null || current?.summary.lobbyId != lobby.summary.lobbyId || lobby.revision == 0 || current.revision != lobby.revision)
                return new OnlineResult(Status.BadRequest, "This room changed. Review the new settings first.");
            if (!lobby.compareOnly && type is LobbyMessageType.SetReady or LobbyMessageType.StartRace or LobbyMessageType.StartCup or LobbyMessageType.Vote or LobbyMessageType.SetLoadout)
            {
                var problem = OnlineRace.ContactProblem(Registry, lobby.settings.packs);
                if (!string.IsNullOrEmpty(problem)) return new OnlineResult(Status.BadRequest, problem);
            }
            return await OnlineService.Call(type, w =>
            {
                body(w);
                w.U32(lobby.revision);
                afterRevision?.Invoke(w);
            }, true);
        }

        /// <summary>After an online race: the main menu with the lobby screen (the online screen when the lobby is gone).</summary>
        public static void ReturnToLobby()
        {
            UI.MenuFlow.OpenOnStart = InLobby ? typeof(UI.LobbyScreen) : typeof(UI.OnlineScreen);
            SceneFlow.GoToMenu();
        }

        // The last online loadout when it is content here, else the last menu driver, else the first ones, each with
        // the driver's default kart when that is content too (the No kart always is).
        static void ChooseDefaultLoadout()
        {
            var me = Me;
            var registry = Registry;
            if (me == null || !me.Participating || me.HasLoadout || registry == null) return;
            var packs = current.settings.packs;
            var characters = ContentManifests.LobbyContent<CharacterDefinition>(registry, packs);
            var karts = ContentManifests.LobbyContent<KartDefinition>(registry, packs);
            if (characters.Count == 0 || karts.Count == 0) return;
            var settings = GameRoot.Instance.Settings;
            var character = Pick(characters, settings.lastOnlineCharacterId) ?? Pick(characters, settings.lastCharacterId) ?? characters[0];
            var kart = Pick(karts, settings.lastOnlineKartId);
            var fallback = registry.DefaultKart(character);
            if (kart == null && fallback != null && (fallback.IsNoKart || karts.Contains(fallback))) kart = fallback;
            kart ??= karts[0];
            Request(LobbyMessageType.SetLoadout, w => WriteLoadout(w, character.Id, kart.Id)).LogFailure("default loadout");
        }

        static T Pick<T>(List<T> list, string id) where T : ContentDefinition =>
            string.IsNullOrEmpty(id) ? null : list.Find(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));

        static void Apply(LobbyState state)
        {
            current = state;
            Changed?.Invoke();
        }

        // Clock offset from a ping: the server time at the middle of the round trip.
        static async void RefreshClock()
        {
            if (clockPending) return;
            clockPending = true;
            try
            {
                var sent = DateTimeOffset.UtcNow;
                var r = await OnlineService.Call(MessageType.Ping, new PingRequest { clientTime = sent }.Write, PingResponse.Read, false);
                if (!r.Ok) return;
                var now = DateTimeOffset.UtcNow;
                var middle = sent.ToUnixTimeMilliseconds() + (now - sent).Ticks / TimeSpan.TicksPerMillisecond / 2;
                clockOffsetMs = r.value.serverTime.ToUnixTimeMilliseconds() - middle;
                clockAt = Time.realtimeSinceStartup;
                Changed?.Invoke();
            }
            finally
            {
                clockPending = false;
            }
        }

        // From the host: pushes of the lobby range and the race results.
        internal static void OnPush(ushort type, WireReader body)
        {
            try
            {
                switch (type)
                {
                    case LobbyPushType.LobbyState:
                        var state = LobbyState.Read(body);
                        if (current == null || current.summary.lobbyId != state.summary.lobbyId)
                        {
                            if (joining) joiningState = state;
                            return;
                        }
                        if (current.revision > state.revision) return;
                        var inactive = Me?.Participating != true || current.revision != state.revision;
                        Apply(state);
                        if (inactive) ChooseDefaultLoadout();
                        break;
                    case LobbyPushType.LobbyLeft:
                        var left = LobbyLeftPush.Read(body);
                        if (current == null) return;
                        LeftLobby(left);
                        break;
                    case LobbyPushType.SoloRaceJoinWaiting:
                        SoloRaceJoinWaiting?.Invoke(body.String(LobbyLimits.Username));
                        break;
                    case LobbyPushType.RaceResults:
                        lastResults = RaceResults.Read(body);
                        ResultsReceived?.Invoke(lastResults);
                        Changed?.Invoke();
                        break;
                }
            }
            catch (WireFormatException e)
            {
                Debug.LogWarning($"[Online] Malformed lobby push {type}: {e.Message}");
            }
        }

        static void LeftLobby(LobbyLeftPush left)
        {
            current = null;
            lastResults = null;
            lastLeft = left;
            Debug.Log($"[Online] Left the lobby ({left.reason}): {left.message}");
            Left?.Invoke(left);
            Changed?.Invoke();
        }

        // Announce again after a reconnect, login or content reload.
        internal static void Tick()
        {
            var state = OnlineService.State;
            if (state != lastState)
            {
                if (lastState == OnlineState.LoggedIn || state < OnlineState.Connected) ConnectionEnded(state);
                if (state == OnlineState.LoggedIn) connection++;
                lastState = state;
            }
            KeepRunningInBackground();
            if (state != OnlineState.LoggedIn || announcing != null || Registry == null) return;
            if (!UpToDate) EnsureContent().LogFailure("content announcement");
            if (current != null && (clockAt < 0f || Time.realtimeSinceStartup - clockAt > ClockRefreshSeconds)) RefreshClock();
        }

        static void ConnectionEnded(OnlineState state)
        {
            if (content != ContentAnnouncement.None) SetContent(ContentAnnouncement.None, null);
            if (current != null && state < OnlineState.LoggedIn)
            {
                if (OnlineRace.Current != null && OnlineRace.Current.CanResume) return;
                LostRace();
            }
        }

        internal static void LostRace()
        {
            LeftLobby(new LobbyLeftPush { reason = LobbyLeftReason.Closed, message = "The connection to the server was lost." });
        }

        // In a lobby the game keeps running without the focus: an unfocused client would miss RaceSetup and the race
        // start. The same while a room link waits to log in and join (a game started by a link may open behind other
        // windows). BackgroundRun gives the player's own setting back once nothing else (the race, a mod download) needs it.
        static void KeepRunningInBackground() => BackgroundRun.Keep(typeof(OnlineLobby), current != null || pendingJoinCode != null);

        /// <summary>The lobby no longer keeps the game running in the background (the game root shuts down).</summary>
        internal static void StopRunningInBackground() => BackgroundRun.Keep(typeof(OnlineLobby), false);

        static void LogFailure(this Task<OnlineResult> task, string what) => LogFailureAsync(task, what);

        static async void LogFailureAsync(Task<OnlineResult> task, string what)
        {
            var r = await task;
            if (!r.Ok && r.status != Status.NotLoggedIn) Debug.LogWarning($"[Online] {what}: {r.message}");
        }
    }
}
