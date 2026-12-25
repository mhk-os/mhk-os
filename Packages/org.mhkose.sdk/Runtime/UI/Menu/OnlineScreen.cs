using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using MHK.Core;
using MHK.Modding;
using MHK.Online;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Page with the public lobbies and private rooms. Room links open it and join once the player is logged in.
    /// </summary>
    public class OnlineScreen : MenuScreen
    {
        [SerializeField, Tooltip("Row of the lobby table (Templates/OnlineInstanceRow.uxml).")]
        VisualTreeAsset instanceTemplate;
        [SerializeField, Tooltip("Seconds between refreshes of the list while the page is open.")]
        float refreshSeconds = 5f;

        [Header("Texts")]
        [SerializeField] string loggedOutText = "Log in to race online.";
        [SerializeField, Tooltip("Status while a room link waits for the login. {0} is the room code.")] string linkLoginFormat = "Log in to join room {0}.";
        [SerializeField, Tooltip("Status while joining from a room link. {0} is the room code.")] string linkJoiningFormat = "Joining room {0}...";
        [SerializeField] string loginText = "Log in";
        [SerializeField] string announcingText = "Sending your content to the server...";
        [SerializeField] string codePlaceholder = "Room code";
        [SerializeField] string noLobbiesText = "No lobby yet";
        [SerializeField] string kickedByOwnerText = "The room owner removed you.", kickedByModText = "A moderator removed you.";
        [SerializeField] string closedText = "The lobby closed.";

        const float LogosMinWidth = 1180f;

        static long focusedLobby;

        readonly List<Button> rows = new();
        bool listed;
        List<LobbySummary> lobbies = new();
        bool busy, refreshing;
        IVisualElementScheduledItem refresh;
        Label statusLabel;

        /// <summary>Opens this page now, or at the next start of the menu when it is not running.</summary>
        public static void OpenForLink()
        {
            var flow = MainFlow();
            if (flow == null || flow.Current == null)
            {
                MenuFlow.OpenOnStart = typeof(OnlineScreen);
                return;
            }
            if (flow.Current is OnlineScreen online)
            {
                online.TryPendingJoin();
                return;
            }
            flow.ShowTitle();
            flow.Show<OnlineScreen>();
        }

        /// <summary>The pause menu in a race also has a Menu Flow, but without a title screen.</summary>
        static MenuFlow MainFlow()
        {
            foreach (var f in FindObjectsByType<MenuFlow>(FindObjectsInactive.Exclude))
                if (f.titleScreen != null) return f;
            return null;
        }

        protected override void Bind()
        {
            Selection.lobbyPick = LobbyPick.None;
            listed = false;
            statusLabel = Q<Label>("onl-status-label");
            OnClick("login", () => Flow.Show<AccountScreen>());
            OnClick("account", () => Flow.Show<AccountScreen>());
            OnClick("players", () => Flow.Get<PlayersScreen>()?.Open(true));
            OnClick("refresh", () => Refresh(true));
            OnClick("create", CreateRoom);
            OnClick("join-code", JoinCode);
            var code = Q<TextField>("code");
            code.textEdition.placeholder = codePlaceholder;
            code.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode is not (KeyCode.Return or KeyCode.KeypadEnter)) return;
                e.StopPropagation();
                JoinCode();
            }, TrickleDown.TrickleDown);
            OnlineService.Changed += ShowState;
            OnlineLobby.Changed += ShowState;
            OnlineService.Connect();
            OnlineUi.Spatial(Root, Navigate);
            KeepFocusedInView(Q<ScrollView>("lobby-scroll"), Q<VisualElement>("lobby-list"));
            var list = Q<VisualElement>("lobby-list");
            list.RegisterCallback<GeometryChangedEvent>(_ => list.EnableInClassList("no-logos", list.layout.width < LogosMinWidth));
            SetStatus(null, false);
            FillRows(false);
            ShowLeft();
            ShowState();
            refresh = Root.schedule.Execute(() => Refresh(false)).Every((long)(refreshSeconds * 1000f));
            Refresh(false);
        }

        protected override void Unbind()
        {
            base.Unbind();
            OnlineService.Changed -= ShowState;
            OnlineLobby.Changed -= ShowState;
            refresh?.Pause();
            refresh = null;
            rows.Clear();
            statusLabel = null;
        }

        VisualElement Navigate(VisualElement from, NavigationMoveEvent.Direction d)
        {
            var code = Q<TextField>("code");
            if (d == NavigationMoveEvent.Direction.Left && (from == code || code.Contains(from)) && code.cursorIndex <= 0) return LastRow();
            if (from is not Button row || !rows.Contains(row)) return null;
            if (d is not (NavigationMoveEvent.Direction.Up or NavigationMoveEvent.Direction.Down)) return null;
            var step = d == NavigationMoveEvent.Direction.Down ? 1 : -1;
            for (var i = rows.IndexOf(row) + step; i >= 0 && i < rows.Count; i += step)
                if (OnlineUi.CanFocus(rows[i])) return rows[i];
            return null;
        }

        VisualElement LastRow()
        {
            foreach (var r in rows)
                if (r.userData is LobbySummary l && l.lobbyId == focusedLobby && OnlineUi.CanFocus(r)) return r;
            foreach (var r in rows)
                if (OnlineUi.CanFocus(r)) return r;
            return null;
        }

        bool LoggedIn => OnlineService.IsLoggedIn;

        void ShowState()
        {
            if (statusLabel == null) return;
            Root.Q("page").EnableInClassList("onl-logged-out", !LoggedIn);
            Q<Label>("account-label").text = OnlineService.Username ?? loginText;
            var pending = OnlineLobby.PendingJoinCode;
            Q<Label>("onl-login-label").text = !string.IsNullOrEmpty(OnlineService.LastError) && OnlineService.State == OnlineState.Offline
                ? OnlineService.LastError
                : pending != null ? string.Format(linkLoginFormat, pending) : loggedOutText;
            SetEnabled(LoggedIn && !busy);
            if (!LoggedIn) return;
            ShowContentState();
            TryPendingJoin();
        }

        void SetEnabled(bool on)
        {
            Q<Button>("create").SetEnabled(on);
            Q<Button>("join-code").SetEnabled(on);
            Q<Button>("refresh").SetEnabled(on);
            foreach (var row in rows) row.SetEnabled(on && Joinable(row.userData as LobbySummary));
        }

        void ShowContentState()
        {
            switch (OnlineLobby.Content)
            {
                case ContentAnnouncement.Announcing:
                    SetStatus(announcingText, true);
                    return;
                case ContentAnnouncement.Failed:
                    SetStatus(OnlineLobby.ContentError, false);
                    return;
            }
            if (statusLabel.text == announcingText) SetStatus(null, false);
        }

        void ShowLeft()
        {
            var left = OnlineLobby.LastLeft;
            if (left == null) return;
            OnlineLobby.ForgetLastLeft();
            var text = left.reason switch
            {
                LobbyLeftReason.KickedByOwner => kickedByOwnerText,
                LobbyLeftReason.KickedByModerator => kickedByModText,
                LobbyLeftReason.Closed => closedText,
                _ => "",
            };
            if (!string.IsNullOrEmpty(left.message)) text = string.IsNullOrEmpty(text) ? left.message : text + " " + left.message;
            SetStatus(text, false);
        }

        void SetStatus(string text, bool good)
        {
            if (statusLabel == null) return;
            statusLabel.text = text ?? "";
            var box = Q<VisualElement>("onl-status");
            box.SetVisible(!string.IsNullOrEmpty(text));
            box.EnableInClassList("good", good);
            box.Q(className: "icon")?.SetIcon(good ? "sync" : "warning");
        }

        static bool Joinable(LobbySummary l) => l != null && l.players < l.maxPlayers;

        void FillRows(bool keepFocus)
        {
            var list = Q<VisualElement>("lobby-list");
            var focused = list.panel?.focusController?.focusedElement as Button;
            var refocus = keepFocus && focused != null && (rows.Contains(focused) || (!listed && focused == Q<Button>("create")));
            list.Clear();
            rows.Clear();
            var sorted = new List<LobbySummary>(lobbies);
            sorted.Sort((a, b) =>
            {
                var c = (a.mode == RoomMode.BattleSet).CompareTo(b.mode == RoomMode.BattleSet);
                if (c == 0) c = SetOrder(a).CompareTo(SetOrder(b));
                if (c == 0) c = (a.maxAi > 0).CompareTo(b.maxAi > 0);
                return c != 0 ? c : a.instance.CompareTo(b.instance);
            });
            var i = 0;
            foreach (var l in sorted)
            {
                var row = UiTree.Spawn<Button>(instanceTemplate, list);
                if (row == null) break;
                FillRow(row, l);
                row.SetTransitionDelay(40 + 20 * i++);
                rows.Add(row);
            }
            if (rows.Count == 0)
            {
                var none = new Label(noLobbiesText);
                none.AddToClassList("onl-none");
                list.Add(none);
            }
            SetEnabled(LoggedIn && !busy);
            var target = LastRow() ?? Q<Button>("create");
            FocusTarget = target;
            if (refocus) FocusLater(target);
            listed |= rows.Count > 0;
        }

        static int SetOrder(LobbySummary l)
        {
            var name = OnlineUi.SetName(l.packs);
            for (var i = 0; i < LobbyCategories.All.Count; i++)
                if (OnlineUi.SetName(LobbyCategories.All[i].packs) == name) return i;
            return LobbyCategories.All.Count;
        }

        void FillRow(Button row, LobbySummary l)
        {
            row.userData = l;
            var battle = l.mode == RoomMode.BattleSet;
            var mode = row.Q("row-mode");
            mode.SetIcon(battle ? "swords" : "sports_score");
            mode.tooltip = battle ? "Battles" : "Races";
            row.SetText("row-instance", "#" + l.instance.ToString(CultureInfo.InvariantCulture));
            OnlineUi.PackChips(row.Q<Label>("row-set"), l.packs);
            row.Q("row-set").tooltip = OnlineUi.SetTooltip(l.packs);
            OnlineUi.FillLogos(row.Q("row-logos"), l.packs);
            var ai = row.Q("row-ai");
            ai.EnableInClassList("off", l.maxAi == 0);
            ai.tooltip = l.maxAi > 0 ? "Computer drivers race in every free place." : "Humans only: no computer drivers.";
            row.SetText("row-engine", OnlineUi.EngineClassName(l.engineClass));
            row.SetText("row-players", l.players.ToString(CultureInfo.InvariantCulture) + "/" + l.maxPlayers.ToString(CultureInfo.InvariantCulture));
            row.Q("row-fill").style.width = Length.Percent(l.maxPlayers > 0 ? 100f * Mathf.Clamp01((float)l.players / l.maxPlayers) : 0f);
            var full = l.players >= l.maxPlayers;
            row.EnableInClassList("full", full);
            var (icon, phase) = PhaseOf(l.phase);
            var phaseInfo = row.Q<Label>("row-phase");
            InfoChips.Set(phaseInfo, phase);
            if (l.setRace > 0 && l.phase is LobbyPhase.Loading or LobbyPhase.Countdown or LobbyPhase.Racing or LobbyPhase.Results)
                InfoChips.AddFormat(phaseInfo, "Race {0}/{1}", l.setRace, l.setSize);
            row.Q("row-phase-icon").SetIcon(icon);
            var watch = !full && l.RaceInProgress;
            row.SetText("row-join", full ? "Full" : watch ? "Watch" : "Join");
            if (watch) row.Q(className: "onl-join-pill").Q(className: "icon").SetIcon("visibility");
            row.tooltip = full ? "This lobby is full." : watch ? "Follow live standings and choose whether to race next" : "Join to race or spectate";
            row.RegisterCallback<FocusInEvent>(_ => focusedLobby = l.lobbyId);
            row.clicked += () =>
            {
                Click();
                Join(() => OnlineLobby.Join(l));
            };
        }

        async void Refresh(bool click)
        {
            if (!LoggedIn || refreshing || busy) return;
            refreshing = true;
            var r = await OnlineLobby.ListLobbies();
            refreshing = false;
            if (statusLabel == null) return;
            if (!r.Ok)
            {
                if (click || OnlineLobby.Content != ContentAnnouncement.Failed) SetStatus(r.result.message, false);
                return;
            }
            lobbies = r.value;
            FillRows(true);
        }

        public static (string icon, string text) PhaseOf(LobbyPhase phase) => phase switch
        {
            LobbyPhase.Waiting => ("hourglass_top", "Waiting"),
            LobbyPhase.Voting => ("how_to_vote", "Voting"),
            LobbyPhase.Loading => ("sync", "Loading"),
            LobbyPhase.Countdown => ("counter_3", "Starting"),
            LobbyPhase.Racing => ("sports_score", "Racing"),
            LobbyPhase.Results => ("emoji_events", "Results"),
            _ => ("emoji_events", "Set results"),
        };

        void CreateRoom()
        {
            if (!LoggedIn) return;
            Flow.Get<RoomSettingsScreen>().Open();
        }

        void JoinCode()
        {
            var text = Q<TextField>("code").value;
            if (string.IsNullOrWhiteSpace(text))
            {
                FocusLater(Q<TextField>("code"));
                return;
            }
            Click();
            Join(() => OnlineLobby.JoinByCode(text));
        }

        /// <summary>Joins the room of a link once the player is logged in.</summary>
        internal void TryPendingJoin()
        {
            var code = OnlineLobby.PendingJoinCode;
            if (code == null || !LoggedIn || busy || statusLabel == null) return;
            OnlineLobby.PendingJoinCode = null;
            Q<TextField>("code").SetValueWithoutNotify(code);
            SetStatus(string.Format(linkJoiningFormat, code), true);
            Join(() => OnlineLobby.JoinByCode(code));
        }

        async void Join(Func<Task<OnlineResult>> join)
        {
            if (busy) return;
            busy = true;
            SetEnabled(false);
            var r = await join();
            busy = false;
            if (statusLabel == null)
            {
                if (r.Ok) _ = OnlineLobby.Leave();
                return;
            }
            SetEnabled(LoggedIn);
            if (!r.Ok)
            {
                SetStatus(r.message, false);
                return;
            }
            SetStatus(null, false);
            Flow.Show<LobbyScreen>();
        }
    }
}
