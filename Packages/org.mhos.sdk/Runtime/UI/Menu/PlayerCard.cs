using System;
using System.Collections.Generic;
using System.Globalization;
using MHK.Online;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Texts of the player cards and rank tags.</summary>
    [Serializable]
    public sealed class PlayerCardTexts
    {
        [Tooltip("Rank next to a name and on the card. {0} is the rank.")]
        public string rankFormat = "#{0}";
        [Tooltip("Tooltip of a rank. {0} is the rank and {1} the score.")]
        public string rankTipFormat = "Rank {0} with {1} points";
        [Tooltip("Shown on the card of a player without a rank.")]
        public string unrankedText = "Unranked";
        [Tooltip("Score on the card. {0} is the points.")]
        public string scoreFormat = "{0} points";
        [Tooltip("Tooltip of the card's rank and score.")]
        public string scoreTip = "Ranking: points from online races";
        [Tooltip("Badge of a moderator.")]
        public string moderatorText = "Moderator";
        [Tooltip("Last activity while the player is online and when there was none, and the tooltip.")]
        public string onlineNowText = "Online now", neverActiveText = "Never", lastActiveTip = "Last active";
        [Tooltip("Tooltip of the registration date.")]
        public string registeredTip = "Registered";
        [Tooltip("Playtime from one hour on with {0} as the hours and {1} as the minutes, below one hour with {0} as the minutes, and its tooltip.")]
        public string playtimeFormat = "{0} h {1} min", playtimeMinutesFormat = "{0} min", playtimeTip = "Time played";
        [Tooltip("Headings of the card's sections. Only moderators see the last one.")]
        public string racesHeading = "Online races", timeTrialsHeading = "Time trials", moderationHeading = "Moderation";
        [Tooltip("Tooltips of the numbers for online races.")]
        public string racesTip = "Online races raced", winsTip = "Wins", podiumsTip = "Podiums (top three)";
        [Tooltip("Tooltips of the numbers for time trials.")]
        public string ttRunsTip = "Runs on the leaderboards", ttBoardsTip = "Leaderboards with a run", ttBestTip = "Best leaderboard rank";
        [Tooltip("Chip of a disabled account and its tooltip. {0} is the reason. Only moderators see it.")]
        public string disabledText = "Disabled", disabledTipFormat = "Disabled: {0}";
        [Tooltip("Tooltips of the hidden and reported runs. Only moderators see them.")]
        public string hiddenRunsTip = "Hidden runs", flaggedRunsTip = "Runs other players reported";
        [Tooltip("Shown while the profile loads.")]
        public string loadingText = "Loading";
        [Tooltip("Buttons to kick the player, open their time trial runs and disable or enable the account.")]
        public string kickText = "Kick", runsText = "Time trial runs", disableText = "Disable", enableText = "Enable";
        [Tooltip(".NET date format of the card.")]
        public string dateFormat = "d MMM yyyy";

        /// <summary>Formats seconds as hours and minutes. Returns "-" when nothing was recorded.</summary>
        public string Playtime(long seconds)
        {
            if (seconds <= 0) return "-";
            var minutes = seconds / 60;
            return minutes < 60 ? string.Format(CultureInfo.InvariantCulture, playtimeMinutesFormat, minutes)
                : string.Format(CultureInfo.InvariantCulture, playtimeFormat, minutes / 60, minutes % 60);
        }
    }

    /// <summary>What a screen offers on its player cards.</summary>
    public sealed class PlayerCardOptions
    {
        /// <summary>Menu that opens the player's time trial runs. Null hides the button.</summary>
        public MenuFlow runsFlow;
        /// <summary>Shows the result of a moderator action. The flag is false for errors.</summary>
        public Action<string, bool> report;
        /// <summary>Called after a moderator changed the account.</summary>
        public Action changed;
    }

    /// <summary>Small profile that opens next to a player's name on hover or focus. Clicking the name keeps it open.</summary>
    public static partial class PlayerCard
    {
        const long HoverDelayMs = 350, FocusDelayMs = 450, HideDelayMs = 300;
        const float NavigatedSeconds = 1f;
        const float Gap = 6f, EdgeMargin = 12f;
        const string NameClass = "player-name", PanelClass = "pcard", ShownClass = "shown";

        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        static readonly PlayerCardTexts DefaultTexts = new();

        sealed class Target
        {
            public VisualElement trigger, anchor;
            public long accountId;
            public string username;
            public PlayerCardOptions options;
            public Action<VisualElement> kick;
        }

        sealed class Shown
        {
            public Target target;
            public VisualElement host, panel;
            public PlayerCardTexts texts;
            public readonly List<Button> buttons = new();
            public PlayerProfile profile;
            public string error;
            /// <summary><c>loaded</c> is false while only the cached summary is shown.</summary>
            public bool loaded, pinned;
        }

        [AutoStaticsCleanup] static Shown shown;
        [AutoStaticsCleanup] static IVisualElementScheduledItem later;
        [AutoStaticsCleanup] static Target laterFor, refocused;
        [AutoStaticsCleanup] static float navigatedAt = float.NegativeInfinity;
        [AutoStaticsCleanup] static readonly HashSet<IPanel> watchedPanels = new();

        /// <summary>Uses the texts of the Players screen, or the defaults when there is none.</summary>
        public static PlayerCardTexts Texts
        {
            get
            {
                var screen = UnityEngine.Object.FindAnyObjectByType<PlayersScreen>(FindObjectsInactive.Include);
                return screen != null && screen.CardTexts != null ? screen.CardTexts : DefaultTexts;
            }
        }

        /// <summary>
        /// Opens the card from a name. <paramref name="kick"/> removes the player from the lobby, and null hides that
        /// button.
        /// </summary>
        public static void Attach(VisualElement name, long accountId, string username, PlayerCardOptions options, Action<VisualElement> kick = null) =>
            Attach(name, name, accountId, username, options, kick);

        /// <summary>Opens the card from <paramref name="trigger"/> and places it at <paramref name="anchor"/>.</summary>
        public static void Attach(VisualElement trigger, VisualElement anchor, long accountId, string username, PlayerCardOptions options,
            Action<VisualElement> kick = null)
        {
            if (trigger == null || anchor == null || accountId <= 0) return;
            var t = new Target { trigger = trigger, anchor = anchor, accountId = accountId, username = username ?? "", options = options, kick = kick };
            if (trigger == anchor) anchor.AddToClassList(NameClass);
            if (trigger is Button button) button.clicked += () => Toggle(t);
            else
            {
                trigger.focusable = !InsideButton(trigger);
                trigger.pickingMode = PickingMode.Position;
                trigger.RegisterCallback<PointerDownEvent>(e => OnPointerDown(t, e));
                trigger.RegisterCallback<NavigationSubmitEvent>(e =>
                {
                    e.StopPropagation();
                    Open(t, true, true);
                });
            }
            trigger.RegisterCallback<PointerEnterEvent>(e =>
            {
                if (e.pointerType == UnityEngine.UIElements.PointerType.mouse && !IsShownFor(t)) Schedule(t, () => Open(t, false, false), HoverDelayMs);
                else if (IsShownFor(t)) CancelLater();
            });
            trigger.RegisterCallback<PointerLeaveEvent>(_ => OnLeave(t));
            trigger.RegisterCallback<AttachToPanelEvent>(e => WatchNavigation(e.destinationPanel));
            if (trigger.panel != null) WatchNavigation(trigger.panel);
            trigger.RegisterCallback<FocusInEvent>(_ =>
            {
                if (refocused == t)
                {
                    refocused = null;
                    return;
                }
                if (!IsShownFor(t) && Time.unscaledTime - navigatedAt < NavigatedSeconds) Schedule(t, () => Open(t, false, false), FocusDelayMs);
            });
            trigger.RegisterCallback<FocusOutEvent>(e => OnFocusOut(t, e));
            anchor.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (IsShownFor(t)) Place(shown);
            });
            anchor.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (!IsShownFor(t)) return;
                var s = shown;
                s.host.schedule.Execute(() =>
                {
                    if (shown == s && s.target == t) Close(false);
                });
            });
            if (shown != null && shown.target.accountId == accountId && shown.target.anchor.panel == null && ScreenOf(anchor) == shown.host)
            {
                shown.target = t;
                Render(shown);
            }
        }

        static void WatchNavigation(IPanel panel)
        {
            if (panel == null || !watchedPanels.Add(panel)) return;
            panel.visualTree.RegisterCallback<NavigationMoveEvent>(_ => navigatedAt = Time.unscaledTime, TrickleDown.TrickleDown);
        }

        public static void Close() => Close(false);

        static bool InsideButton(VisualElement e)
        {
            for (var p = e.parent; p != null; p = p.parent)
                if (p is Button) return true;
            return false;
        }

        static bool IsShownFor(Target t) => shown != null && shown.target == t;

        static void Schedule(Target t, Action action, long delayMs)
        {
            CancelLater();
            laterFor = t;
            later = t.trigger.schedule.Execute(() =>
            {
                laterFor = null;
                action();
            });
            later.ExecuteLater(delayMs);
        }

        static void CancelLater()
        {
            later?.Pause();
            later = null;
            laterFor = null;
        }

        static void OnPointerDown(Target t, PointerDownEvent e)
        {
            if (e.button != 0) return;
            var touch = e.pointerType != UnityEngine.UIElements.PointerType.mouse;
            if (!touch && InsideButton(t.trigger)) return;
            e.StopPropagation();
            Toggle(t);
        }

        static void Toggle(Target t)
        {
            if (IsShownFor(t) && shown.pinned) Close(true);
            else Open(t, true, true);
        }

        static void OnLeave(Target t)
        {
            if (laterFor == t) CancelLater();
            if (IsShownFor(t) && !shown.pinned) Schedule(t, () => Close(false), HideDelayMs);
        }

        static void OnFocusOut(Target t, FocusOutEvent e)
        {
            if (laterFor == t) CancelLater();
            if (!IsShownFor(t)) return;
            if (e.relatedTarget is VisualElement next && shown.panel.Contains(next)) return;
            Close(false);
        }

        static void Open(Target t, bool pin, bool focusCard)
        {
            CancelLater();
            var host = ScreenOf(t.anchor);
            if (host == null) return;
            if (shown != null && shown.target.accountId == t.accountId && shown.host == host)
            {
                shown.target = t;
                shown.pinned |= pin;
                Render(shown);
            }
            else
            {
                Close(false);
                var panel = new VisualElement { focusable = false };
                panel.AddToClassList("panel");
                panel.AddToClassList(PanelClass);
                shown = new Shown { target = t, host = host, panel = panel, texts = Texts, pinned = pin };
                var s = shown;
                panel.RegisterCallback<PointerEnterEvent>(_ => CancelLater());
                panel.RegisterCallback<PointerLeaveEvent>(_ =>
                {
                    if (shown == s && !s.pinned) Schedule(s.target, () => Close(false), HideDelayMs);
                });
                panel.RegisterCallback<NavigationMoveEvent>(e => OnNavigate(s, e));
                panel.RegisterCallback<NavigationCancelEvent>(e =>
                {
                    e.StopPropagation();
                    Close(true);
                });
                panel.RegisterCallback<GeometryChangedEvent>(_ => Place(s));
                panel.RegisterCallback<DetachFromPanelEvent>(_ =>
                {
                    if (shown == s) Close(false);
                });
                host.RegisterCallback<PointerDownEvent>(OnHostPointerDown, TrickleDown.TrickleDown);
                host.RegisterCallback<WheelEvent>(OnHostWheel, TrickleDown.TrickleDown);
                host.Add(panel);
                if (OnlineProfiles.TryGetSummary(t.accountId, out var summary)) s.profile = new PlayerProfile { player = summary };
                Render(s);
                LoadAsync(s, t.accountId).LogExceptionsAndForget();
            }
            if (focusCard && shown.buttons.Count > 0) shown.buttons[0].Focus();
        }

        static void Close(bool refocus)
        {
            CancelLater();
            var s = shown;
            if (s == null) return;
            shown = null;
            s.host.UnregisterCallback<PointerDownEvent>(OnHostPointerDown, TrickleDown.TrickleDown);
            s.host.UnregisterCallback<WheelEvent>(OnHostWheel, TrickleDown.TrickleDown);
            s.panel.RemoveFromHierarchy();
            var trigger = s.target.trigger;
            if (!refocus || trigger.panel == null || !trigger.canGrabFocus || trigger.focusController?.focusedElement == trigger) return;
            refocused = s.target;
            trigger.Focus();
        }

        static void OnHostPointerDown(PointerDownEvent e)
        {
            if (shown == null || e.target is not VisualElement v) return;
            if (shown.panel.Contains(v) || shown.target.trigger.Contains(v)) return;
            Close(false);
        }

        static void OnHostWheel(WheelEvent e)
        {
            if (shown != null && !(e.target is VisualElement v && shown.panel.Contains(v))) Close(false);
        }

        static void OnNavigate(Shown s, NavigationMoveEvent e)
        {
            if (s.buttons.Count == 0 || e.target is not VisualElement from) return;
            var at = from is Button b ? s.buttons.IndexOf(b) : -1;
            var step = e.direction is NavigationMoveEvent.Direction.Up or NavigationMoveEvent.Direction.Left or NavigationMoveEvent.Direction.Previous ? -1 : 1;
            s.buttons[Mathf.Clamp(at < 0 ? 0 : at + step, 0, s.buttons.Count - 1)].Focus();
            e.StopPropagation();
            from.focusController?.IgnoreEvent(e);
        }

        static async Awaitable LoadAsync(Shown s, long accountId)
        {
            var r = await OnlineProfiles.Get(accountId);
            if (shown != s || s.target.accountId != accountId) return;
            if (r.Ok)
            {
                s.profile = r.value;
                s.loaded = true;
            }
            else s.error = r.result.message;
            Render(s);
        }

        static void Render(Shown s)
        {
            var t = s.target;
            var x = s.texts;
            var p = s.profile;
            var summary = p?.player;
            var focusedInside = s.panel.focusController?.focusedElement is VisualElement f && s.panel.Contains(f);
            s.panel.Clear();
            s.buttons.Clear();
            var head = Box(s.panel, "pcard-head");
            var name = new Label(summary != null && summary.username.Length > 0 ? summary.username : t.username);
            name.AddToClassList("pcard-name");
            head.Add(name);
            var badges = Box(head, "info-chips");
            badges.AddToClassList("pcard-badges");
            var country = summary?.country;
            if (!string.IsNullOrEmpty(country)) InfoChips.Add(badges, null, country.ToUpperInvariant(), Countries.Name(country));
            if (summary != null && summary.IsModerator) InfoChips.Add(badges, "shield_person", x.moderatorText, null, InfoChipState.On);
            if (summary != null)
            {
                var rank = Box(s.panel, "pcard-rank-row");
                rank.tooltip = x.scoreTip;
                rank.Add(Text(summary.rank > 0 ? string.Format(Invariant, x.rankFormat, summary.rank) : x.unrankedText, "pcard-rank"));
                rank.Add(Text(string.Format(Invariant, x.scoreFormat, summary.score), "pcard-score"));
                var dates = Chips(s.panel);
                InfoChips.Add(dates, "person_add", Date(summary.created, x), x.registeredTip);
                InfoChips.Add(dates, "history", summary.online ? x.onlineNowText : summary.lastActive == default ? x.neverActiveText : Date(summary.lastActive, x),
                    x.lastActiveTip, summary.online ? InfoChipState.Good : InfoChipState.Normal);
                if (summary.playtime >= 0) InfoChips.Add(dates, "hourglass_top", x.Playtime(summary.playtime), x.playtimeTip);
            }
            var full = s.loaded;
            if (full)
            {
                Heading(s.panel, x.racesHeading);
                var races = Chips(s.panel);
                InfoChips.Add(races, "sports_score", Count(p.races), x.racesTip);
                InfoChips.Add(races, "emoji_events", Count(p.wins), x.winsTip, p.wins > 0 ? InfoChipState.On : InfoChipState.Normal);
                InfoChips.Add(races, "military_tech", Count(p.podiums), x.podiumsTip);
                Heading(s.panel, x.timeTrialsHeading);
                var tt = Chips(s.panel);
                InfoChips.Add(tt, "timer", Count(p.ttRuns), x.ttRunsTip);
                InfoChips.Add(tt, "map", Count(p.ttBoards), x.ttBoardsTip);
                InfoChips.Add(tt, "leaderboard", p.ttBestRank > 0 ? string.Format(Invariant, x.rankFormat, p.ttBestRank) : "-", x.ttBestTip,
                    p.ttBestRank is > 0 and <= 3 ? InfoChipState.On : InfoChipState.Normal);
                if (OnlineService.IsModerator)
                {
                    Heading(s.panel, x.moderationHeading);
                    var mod = Chips(s.panel);
                    if (p.disabled) InfoChips.Add(mod, "gavel", x.disabledText, string.Format(x.disabledTipFormat, p.disabledReason), InfoChipState.Bad);
                    InfoChips.Add(mod, "visibility_off", Count(p.hiddenRuns), x.hiddenRunsTip, p.hiddenRuns > 0 ? InfoChipState.Normal : InfoChipState.Off);
                    InfoChips.Add(mod, "flag", Count(p.flaggedRuns), x.flaggedRunsTip, p.flaggedRuns > 0 ? InfoChipState.Bad : InfoChipState.Off);
                    if (p.disabled && !string.IsNullOrEmpty(p.disabledReason)) s.panel.Add(Text(p.disabledReason, "pcard-note"));
                }
            }
            else s.panel.Add(Text(s.error ?? x.loadingText, "pcard-note"));
            AddActions(s, full);
            if (focusedInside && s.buttons.Count > 0) s.buttons[0].Focus();
            Place(s);
        }

        static void AddActions(Shown s, bool full)
        {
            var t = s.target;
            var x = s.texts;
            var me = OnlineService.Account;
            var self = me != null && (long)me.id == t.accountId;
            var row = Box(s.panel, "pcard-actions");
            if (t.kick != null && !self) AddButton(s, row, "close", x.kickText, "danger", () => t.kick(t.anchor));
            if (t.options?.runsFlow != null)
                AddButton(s, row, "timer", x.runsText, "secondary", () => t.options.runsFlow.Get<PlayerRunsScreen>()?.Open(t.accountId, Name(s)));
            var p = s.profile;
            if (full && OnlineService.IsModerator && !self && !(p.player.IsModerator && !p.disabled))
                AddButton(s, row, "gavel", p.disabled ? x.enableText : x.disableText, "danger", () =>
                    ModerationPrompts.ToggleAccount(t.anchor, t.accountId, Name(s), t.options?.report ?? NoReport, () =>
                    {
                        OnlineProfiles.Invalidate(t.accountId);
                        t.options?.changed?.Invoke();
                    }));
            row.SetVisible(row.childCount > 0);
        }

        static void NoReport(string text, bool good) { }

        static string Name(Shown s) => s.profile?.player != null && s.profile.player.username.Length > 0 ? s.profile.player.username : s.target.username;

        static void AddButton(Shown s, VisualElement row, string icon, string text, string kind, Action action)
        {
            var b = new Button();
            b.AddToClassList("mhk-button");
            b.AddToClassList("small");
            b.AddToClassList(kind);
            var i = new VisualElement { pickingMode = PickingMode.Ignore };
            i.AddToClassList("icon");
            i.SetIcon(icon);
            b.Add(i);
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("button-label");
            b.Add(l);
            b.clicked += () =>
            {
                UnityEngine.Object.FindAnyObjectByType<MenuFlow>()?.Click();
                Close(false);
                action();
            };
            row.Add(b);
            s.buttons.Add(b);
        }

        static void Place(Shown s)
        {
            var size = s.panel.layout.size;
            if (shown != s || s.target.anchor.panel == null || float.IsNaN(size.x) || size.x <= 0f) return;
            var a = s.host.WorldToLocal(s.target.anchor.worldBound);
            var area = s.host.layout.size;
            var x = Mathf.Clamp(a.xMin, EdgeMargin, Mathf.Max(EdgeMargin, area.x - size.x - EdgeMargin));
            var y = a.yMax + Gap;
            if (y + size.y > area.y - EdgeMargin) y = Mathf.Max(EdgeMargin, a.yMin - Gap - size.y);
            s.panel.style.left = x;
            s.panel.style.top = y;
            s.panel.AddToClassList(ShownClass);
        }

        static VisualElement ScreenOf(VisualElement from)
        {
            var top = from?.panel?.visualTree;
            if (top == null) return null;
            var e = from;
            while (e.parent != null && e.parent != top) e = e.parent;
            return e;
        }

        static VisualElement Box(VisualElement parent, string cls)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList(cls);
            parent.Add(e);
            return e;
        }

        static VisualElement Chips(VisualElement parent)
        {
            var e = Box(parent, InfoChips.ContainerClass);
            e.AddToClassList("pcard-chips");
            return e;
        }

        static void Heading(VisualElement parent, string text) => parent.Add(Text(text, "pcard-heading"));

        static Label Text(string text, string cls)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList(cls);
            return l;
        }

        static string Count(int n) => n.ToString(Invariant);

        static string Date(DateTime utc, PlayerCardTexts x) => utc == default ? "-" : utc.ToLocalTime().ToString(x.dateFormat, Invariant);
    }
}
