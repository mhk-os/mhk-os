using MHK.Core;
using MHK.Modding;
using MHK.Online;
using UnityEngine;
using UnityEngine.UIElements;
using Application = UnityEngine.Device.Application;

namespace MHK.UI
{
    /// <summary>The title screen with the game modes, options and account.</summary>
    public class TitleScreen : MenuScreen
    {
        [SerializeField, Tooltip("Account button text when no login is stored.")]
        string loginText = "Log in";
        [SerializeField, Tooltip("Account button tooltips while connecting, while offline with {0} as the reason, the reason when none is known, and after a refused login with {0} as the server's message.")]
        string connectingTip = "Connecting to the server...", offlineTip = "Offline: {0}", unknownOfflineReason = "not connected",
            refusedTip = "Not logged in: {0}";
        [SerializeField, Tooltip("Page height in panel units below which the logo gets smaller to leave room for the buttons.")]
        float compactHeight = 1000f;

        Button getMods, gameUpdate, account;
        Label accountLabel;
        VisualElement modsDot, accountIcon;
        string accountTip;

        protected override void Bind()
        {
            var logo = GameRoot.Instance.Config.gameLogo;
            var hasLogo = logo != null;
            Q<VisualElement>("logo").SetImage(logo);
            SetVisible("logo-wrap", hasLogo);
            SetVisible("logo-text", !hasLogo);
            Q<Label>("version").text = BuildInfo.Commit;
            var page = Q<VisualElement>("page");
            page.RegisterCallback<GeometryChangedEvent>(_ => page.EnableInClassList("title-compact", page.layout.height < compactHeight));
            FrameShowcaseIn(Q<VisualElement>("showcase-area"));
            getMods = OnClick("get-mods", () => ModsScreen.OpenModsSection(Flow));
            if (ModSources.BaseGamesMissing && !ModSources.AnyDownloading) FocusTarget = getMods;
            modsDot = Q<VisualElement>("mods-dot");
            gameUpdate = OnClick("game-update", () => Application.OpenURL(GameUpdate.ReleaseUrl));
            account = OnClick("account", () => Flow.Show<AccountScreen>());
            OnClick("achievements", () => Flow.Show<AchievementsScreen>());
            OnClick("credits", () => Flow.Show<CreditsScreen>());
            accountTip = account.tooltip;
            accountLabel = Q<Label>("account-label");
            accountIcon = Q<VisualElement>("account-icon");
            BindModes();
            ModSources.Changed += ShowSources;
            GameUpdate.Changed += ShowGameUpdate;
            OnlineService.Changed += ShowAccount;
            ShowSources();
            ShowGameUpdate();
            ShowAccount();
        }

        protected override void Unbind()
        {
            base.Unbind();
            ModSources.Changed -= ShowSources;
            GameUpdate.Changed -= ShowGameUpdate;
            OnlineService.Changed -= ShowAccount;
            getMods = gameUpdate = account = null;
            accountLabel = null;
            modsDot = accountIcon = null;
        }

        void BindModes()
        {
            OnClick("championship", () => StartMode(GameMode.Championship));
            OnClick("single-race", () => StartMode(GameMode.SingleRace));
            OnClick("time-trials", () => Flow.Show<RecordsScreen>());
            OnClick("battle", () => StartMode(GameMode.Battle));
            OnClick("last-man-standing", () => StartMode(GameMode.LastManStanding));
            OnClick("online", () => Flow.Show<OnlineScreen>());
            OnClick("mods", () => Flow.Show<ModsScreen>());
            OnClick("options", () => Flow.Show<OptionsScreen>());
            OnClick("music", () => Flow.Show<MusicScreen>());
            var quit = OnClick("quit", Application.Quit, click: false);
            quit.SetVisible(!Application.isMobilePlatform && Application.platform != RuntimePlatform.WebGLPlayer);
        }

        void ShowSources()
        {
            if (getMods == null) return;
            var downloading = ModSources.AnyDownloading;
            getMods.SetVisible(ModSources.BaseGamesMissing && !downloading);
            var updates = ModSources.HasUpdates(ModSources.Kind.Mod) || ModSources.HasUpdates(ModSources.Kind.AssetPack);
            NotifyDot.Show(modsDot, updates, downloading);
        }

        void ShowGameUpdate()
        {
            if (gameUpdate == null) return;
            gameUpdate.SetVisible(BuildInfo.Number > 0 && GameUpdate.Available && !string.IsNullOrEmpty(GameUpdate.ReleaseUrl));
        }

        void ShowAccount()
        {
            if (account == null) return;
            var name = OnlineService.Username;
            var state = OnlineService.State;
            var error = OnlineService.LastError;
            var online = name == null || state == OnlineState.LoggedIn;
            var connecting = !online && (state == OnlineState.Connecting || (state == OnlineState.Connected && string.IsNullOrEmpty(error)));
            var offline = !online && !connecting && state == OnlineState.Offline;
            accountLabel.text = name ?? loginText;
            account.EnableInClassList("connecting", connecting);
            account.EnableInClassList("offline", !online && !connecting);
            accountIcon.SetIcon(online ? "account_circle" : connecting ? "sync" : offline ? "cloud_off" : "error");
            account.tooltip = online ? accountTip
                : connecting ? connectingTip
                : offline ? string.Format(offlineTip, string.IsNullOrEmpty(error) ? unknownOfflineReason : error)
                : string.Format(refusedTip, error);
        }

        void StartMode(GameMode mode)
        {
            Selection.SelectMode(mode, Settings, Content);
            Flow.Show<CharacterScreen>();
        }
    }
}
