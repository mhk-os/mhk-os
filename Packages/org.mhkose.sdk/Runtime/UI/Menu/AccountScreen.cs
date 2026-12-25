using System.Globalization;
using MHK.Achievements;
using MHK.Core;
using MHK.Online;
using UnityEngine;
using UnityEngine.UIElements;
using AchievementList = MHK.Achievements.Achievements;

namespace MHK.UI
{
    /// <summary>Page to log in, register and manage the online account. Opening it connects to the server.</summary>
    public class AccountScreen : MenuScreen
    {
        const int CountryApplyDelayMs = 600;

        [SerializeField, Tooltip("Chip for Log in and Register (Templates/Chip.uxml).")]
        VisualTreeAsset chipTemplate;
        [SerializeField, Tooltip("Texts of the Log in and Register chips.")]
        string loginTab = "Log in", registerTab = "Register";
        [SerializeField, Tooltip("Submit button text for logging in, for registering and while waiting for the server.")]
        string loginText = "Log in", registerText = "Create Account", busyText = "Please wait";
        [SerializeField, Tooltip("Error when the confirmation differs from the password.")]
        string mismatchText = "The passwords do not match.";
        [SerializeField, Tooltip("Status after registering. {0} is the username.")]
        string welcomeFormat = "Welcome, {0}! Your account is ready.";
        [SerializeField, Tooltip("Country value that follows the player's IP address, with the detected country as {0} and without one.")]
        string autoCountryFormat = "Auto (from IP: {0})", autoCountryText = "Auto (from IP)";
        [SerializeField, Tooltip("Line under the username. {0} is the registration date.")]
        string sinceFormat = "Racing online since {0}";
        [SerializeField, Tooltip("Connection line while connecting, when connected, the addition for an unencrypted connection, when offline and when offline with a reason. {0} is the server and {1} the reason.")]
        string connectingFormat = "Connecting to {0}...", connectedFormat = "Connected to {0}", plaintextSuffix = " (unencrypted)",
            offlineFormat = "Offline: {0}", offlineReasonFormat = "Offline: {1}";
        [SerializeField, Tooltip("Added to the offline line while a reconnect is planned. {0} is the seconds left.")]
        string retryFormat = " Retrying in {0} s.";
        [SerializeField, Tooltip("Note while the -server command line option sets the server. {0} is that server.")]
        string commandLineNote = "The -server option on the command line sets the server ({0}). This field applies when the game starts without it.";
        [SerializeField, Tooltip("Values of the switch that lists the account among the players.")]
        string listedOnText = "On", listedOffText = "Off";
        [SerializeField, Tooltip("Rank line of a ranked player with {0} as the rank and {1} as the points, and of an unranked player with {0} as the points.")]
        string rankFormat = "Rank #{0} with {1} points", unrankedFormat = "Unranked: {0} points. Race online to climb the ranking.";
        [SerializeField, Tooltip("Playtime line from one hour on with {0} as the hours and {1} as the minutes, and below one hour with {0} as the minutes.")]
        string playtimeFormat = "Played {0} h {1} min", playtimeMinutesFormat = "Played {0} min";
        [SerializeField, Tooltip("Texts for deleting the account. The button while waiting, the error for an empty password and the status after deleting with the runs kept or deleted.")]
        string deletingText = "Deleting...", deletePasswordMissing = "Enter your password to confirm.",
            deletedText = "Your account was deleted. Your time trial runs stay on the leaderboards as Anonymous.",
            deletedWithRunsText = "Your account and your time trial runs were deleted.";
        [SerializeField, Tooltip("Texts for changing the username. The question, the question after a refused name with {0} as the reason and {1} as the question, the button, and the status with {0} as the new name.")]
        string renameQuestion = "Your new username: 3 to 20 letters, digits, _ . - (starting and ending with a letter or digit). Others see it everywhere at once and your old name becomes free. You can change it 3 times in 30 days.",
            renameRefusedFormat = "{0}\n\n{1}", renameLabel = "Change", renamedFormat = "Your username is now {0}.";

        bool register, deleteBusy, deleteRuns, renameBusy;
        bool serverOpen;
        TextField username, password, confirm, server, deletePassword;
        Button submit, reconnect, deleteConfirm, deleteCancel, rename;
        VisualElement signedOut, signedIn, confirmBlock, status, statusIcon, connectionBar, connectionIcon, serverBox, deleteStatus;
        Label submitLabel, statusLabel, connectionLabel, deleteConfirmLabel, deleteStatusLabel, playtime;
        VisualElement submitIcon;
        SettingChoice country, deleteRunsChoice;
        string deleteConfirmText;
        IVisualElementScheduledItem tick, countryApply;
        bool busy, shownLoggedIn;
        int pendingCountry = -1, sentCountry = -1, countryRequests;
        SettingChoice listed;
        PlayerProfile profile;
        bool? sentListed;
        ulong profileFor;
        int profileRequests;
        long shownPlaytimeMinutes = -1;

        void Reset() => showcaseVisible = false;

        protected override void Bind()
        {
            signedOut = Q<VisualElement>("signed-out");
            signedIn = Q<VisualElement>("signed-in");
            confirmBlock = Q<VisualElement>("confirm-block");
            username = Q<TextField>("username");
            password = Q<TextField>("password");
            confirm = Q<TextField>("confirm");
            submit = OnClick("submit", Submit);
            submitLabel = Q<Label>("submit-label");
            submitIcon = Q<VisualElement>("submit-icon");
            status = Q<VisualElement>("form-status");
            statusIcon = Q<VisualElement>("form-status-icon");
            statusLabel = Q<Label>("form-status-label");
            connectionBar = Q<VisualElement>("connection-bar");
            connectionIcon = Q<VisualElement>("connection-icon");
            connectionLabel = Q<Label>("connection-label");
            reconnect = OnClick("reconnect", OnlineService.Connect);
            OnClick("logout", () => LogOutAsync().LogExceptionsAndForget());
            ChipGroup.Fill(Q<VisualElement>("modes"), chipTemplate, new[] { loginTab, registerTab }, register ? 1 : 0, index =>
            {
                Click();
                register = index == 1;
                ShowStatus(null, false);
                ShowMode();
            });
            foreach (var field in new[] { username, password, confirm })
            {
                field.RegisterCallback<KeyDownEvent>(OnFormKey, TrickleDown.TrickleDown);
                field.RegisterValueChangedCallback(_ => ShowStatus(null, false));
            }
            country = BindChoice("country", () => Countries.All.Count + 1, CountryIndex, CountryText, SelectCountry);
            listed = BindChoice("listed", () => 2, () => Listed ? 0 : 1, i => i == 0 ? listedOnText : listedOffText, i => SetListed(i == 0));
            OnClick("profile", () => Flow.Get<PlayersScreen>()?.OpenMine());
            rename = OnClick("rename", () => AskRename(null, null));
            OnClick("achievements", () => Flow.Show<AchievementsScreen>());
            countryApply = Root.schedule.Execute(ApplyCountry);
            countryApply.Pause();
            BindServer();
            playtime = Q<Label>("account-playtime");
            BindDelete();
            OnlineService.Changed += ShowState;
            AchievementList.Changed += ShowPlaytime;
            tick = Root.schedule.Execute(Tick).Every(500);
            shownLoggedIn = OnlineService.IsLoggedIn;
            FocusTarget = shownLoggedIn ? country.Button : username;
            ShowMode();
            ShowStatus(null, false);
            ShowState();
            OnlineService.Connect();
        }

        protected override void Unbind()
        {
            base.Unbind();
            OnlineService.Changed -= ShowState;
            AchievementList.Changed -= ShowPlaytime;
            tick?.Pause();
            countryApply?.Pause();
            ApplyCountry();
            tick = countryApply = null;
            username = password = confirm = server = deletePassword = null;
            submit = reconnect = deleteConfirm = deleteCancel = rename = null;
            signedOut = signedIn = confirmBlock = status = statusIcon = connectionBar = connectionIcon = serverBox = submitIcon = deleteStatus = null;
            submitLabel = statusLabel = connectionLabel = deleteConfirmLabel = deleteStatusLabel = playtime = null;
            shownPlaytimeMinutes = -1;
            deleteRunsChoice = null;
            country = null;
            listed = null;
            profile = null;
            profileFor = 0;
            profileRequests++;
            busy = deleteBusy = renameBusy = false;
        }

        void AskRename(string text, string refused)
        {
            var account = OnlineService.Account;
            if (account == null || renameBusy) return;
            var question = refused != null ? string.Format(renameRefusedFormat, refused, renameQuestion) : renameQuestion;
            TextPrompt.Show(rename, question, renameLabel, Rename, AccountRules.MaxUsername, text ?? account.username, false);
        }

        void Rename(string name)
        {
            var account = OnlineService.Account;
            if (account == null || name == account.username) return;
            var error = AccountRules.CheckUsername(name);
            if (error != null) AskRename(name, error);
            else RenameAsync(name).LogExceptionsAndForget();
        }

        async Awaitable RenameAsync(string name)
        {
            var root = Root;
            ShowStatus(null, false);
            renameBusy = true;
            rename.SetEnabled(false);
            var r = await OnlineAccount.ChangeUsername(name);
            if (Root != root || root == null) return;
            renameBusy = false;
            rename.SetEnabled(true);
            if (r.Ok) ShowStatus(string.Format(renamedFormat, OnlineService.Username), true);
            else if (r.status == Status.InvalidUsername || r.status == Status.UsernameTaken) AskRename(name, r.message);
            else ShowStatus(r.message, false);
        }

        void BindDelete()
        {
            OnClick("delete", OpenDelete);
            deleteCancel = OnClick("delete-cancel", CloseDelete);
            deleteConfirm = OnClick("delete-confirm", ConfirmDelete);
            deleteConfirmLabel = Q<Label>("delete-confirm-label");
            deleteConfirmText = deleteConfirmLabel.text;
            deleteStatus = Q<VisualElement>("delete-status");
            deleteStatusLabel = Q<Label>("delete-status-label");
            deletePassword = Q<TextField>("delete-password");
            deletePassword.RegisterCallback<KeyDownEvent>(OnDeleteKey, TrickleDown.TrickleDown);
            deletePassword.RegisterValueChangedCallback(_ => ShowDeleteStatus(null));
            deleteRunsChoice = BindChoice("delete-runs", () => 2, () => deleteRuns ? 1 : 0, i => i == 1 ? listedOnText : listedOffText, i => deleteRuns = i == 1);
            ShowDeleteStatus(null);
        }

        bool DeleteOpen => signedIn != null && signedIn.ClassListContains("deleting");

        void OpenDelete()
        {
            deleteRuns = false;
            deleteRunsChoice.Refresh();
            deletePassword.SetValueWithoutNotify("");
            ShowDeleteStatus(null);
            ShowStatus(null, false);
            signedIn.AddToClassList("deleting");
            FocusLater(deletePassword);
        }

        void CloseDelete()
        {
            if (deleteBusy) return;
            deletePassword.SetValueWithoutNotify("");
            signedIn.RemoveFromClassList("deleting");
            FocusLater(Q<Button>("delete"));
        }

        protected override void GoBack()
        {
            if (DeleteOpen) CloseDelete();
            else base.GoBack();
        }

        void OnDeleteKey(KeyDownEvent e)
        {
            if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
            e.StopPropagation();
            Click();
            ConfirmDelete();
        }

        void ConfirmDelete()
        {
            if (deleteBusy) return;
            if (string.IsNullOrEmpty(deletePassword.value))
            {
                ShowDeleteStatus(deletePasswordMissing);
                FocusLater(deletePassword);
                return;
            }
            DeleteAsync(deletePassword.value, deleteRuns).LogExceptionsAndForget();
        }

        async Awaitable DeleteAsync(string pass, bool runs)
        {
            var root = Root;
            ShowDeleteStatus(null);
            SetDeleteBusy(true);
            var r = await OnlineAccount.Delete(pass, runs);
            if (Root != root || root == null) return;
            SetDeleteBusy(false);
            deletePassword.SetValueWithoutNotify("");
            if (!r.Ok)
            {
                ShowDeleteStatus(r.message);
                FocusLater(r.status == Status.InvalidCredentials ? deletePassword : deleteConfirm);
                return;
            }
            signedIn.RemoveFromClassList("deleting");
            username.SetValueWithoutNotify("");
            ClearPasswords();
            ShowStatus(runs ? deletedWithRunsText : deletedText, true);
            FocusLater(username);
        }

        void SetDeleteBusy(bool on)
        {
            deleteBusy = on;
            deletePassword.SetEnabled(!on);
            deleteConfirm.SetEnabled(!on);
            deleteCancel.SetEnabled(!on);
            deleteRunsChoice.Button.SetEnabled(!on);
            deleteConfirmLabel.text = on ? deletingText : deleteConfirmText;
        }

        void ShowDeleteStatus(string text)
        {
            if (deleteStatus == null) return;
            deleteStatus.SetVisible(!string.IsNullOrEmpty(text));
            deleteStatusLabel.text = text ?? "";
        }

        void BindServer()
        {
            serverBox = Q<VisualElement>("server-box");
            server = Q<TextField>("server");
            server.SetValueWithoutNotify(Settings.onlineServer);
            server.textEdition.placeholder = OnlineEndpoint.DefaultText(BuildInfo.Number);
            server.RegisterCallback<KeyDownEvent>(OnServerKey, TrickleDown.TrickleDown);
            if (OnlineEndpoint.FromCommandLine) Q<Label>("server-note").text = string.Format(commandLineNote, OnlineService.EndpointText);
            OnClick("server-toggle", () =>
            {
                serverOpen = !serverOpen;
                ShowServer();
                if (serverOpen) FocusLater(server);
            });
            OnClick("server-apply", ApplyServer);
            if (OnlineService.EndpointError != null) serverOpen = true;
            ShowServer();
        }

        void ShowServer() => serverBox.SetVisible(serverOpen);

        void ApplyServer()
        {
            var text = server.value.Trim();
            if (text.Length > 0 && !OnlineEndpoint.TryParse(text, out _, out var error))
            {
                ShowStatus(error, false);
                FocusLater(server);
                return;
            }
            ShowStatus(null, false);
            OnlineService.SetServer(text);
            OnlineService.Connect();
        }

        void OnServerKey(KeyDownEvent e)
        {
            if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
            e.StopPropagation();
            Click();
            ApplyServer();
        }

        void OnFormKey(KeyDownEvent e)
        {
            if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
            e.StopPropagation();
            Click();
            Submit();
        }

        void ShowMode()
        {
            confirmBlock.SetVisible(register);
            submitLabel.text = busy ? busyText : register ? registerText : loginText;
            submitIcon.SetIcon(register ? "person_add" : "login");
        }

        void SetBusy(bool on)
        {
            busy = on;
            username.SetEnabled(!on);
            password.SetEnabled(!on);
            confirm.SetEnabled(!on);
            submit.SetEnabled(!on);
            ShowMode();
        }

        void ShowStatus(string text, bool good)
        {
            if (status == null) return;
            status.SetVisible(!string.IsNullOrEmpty(text));
            status.EnableInClassList("good", good);
            statusIcon.SetIcon(good ? "check" : "error");
            statusLabel.text = text ?? "";
        }

        void Submit()
        {
            if (busy) return;
            var name = username.value.Trim();
            var pass = password.value;
            string error;
            TextField wrong;
            if (register)
            {
                error = AccountRules.CheckUsername(name);
                wrong = username;
                if (error == null)
                {
                    error = AccountRules.CheckPassword(pass, name);
                    wrong = password;
                }
                if (error == null && pass != confirm.value)
                {
                    error = mismatchText;
                    wrong = confirm;
                }
            }
            else
            {
                error = AccountRules.CheckLogin(name, pass);
                wrong = string.IsNullOrWhiteSpace(name) ? username : password;
            }
            if (error != null)
            {
                ShowStatus(error, false);
                FocusLater(wrong);
                return;
            }
            SubmitAsync(name, pass, register).LogExceptionsAndForget();
        }

        async Awaitable SubmitAsync(string name, string pass, bool registering)
        {
            var root = Root;
            ShowStatus(null, false);
            SetBusy(true);
            var result = registering ? await OnlineService.Register(name, pass) : await OnlineService.Login(name, pass);
            if (Root != root || root == null) return;
            SetBusy(false);
            if (result.Ok)
            {
                ClearPasswords();
                ShowStatus(registering ? string.Format(welcomeFormat, OnlineService.Username) : null, true);
                return;
            }
            ShowStatus(result.message, false);
            if (result.status == Status.InvalidCredentials || result.status == Status.InvalidPassword)
            {
                ClearPasswords();
                FocusLater(password);
            }
            else if (result.status == Status.UsernameTaken || result.status == Status.InvalidUsername) FocusLater(username);
            else FocusLater(submit);
        }

        void ClearPasswords()
        {
            password.SetValueWithoutNotify("");
            confirm.SetValueWithoutNotify("");
        }

        async Awaitable LogOutAsync()
        {
            var root = Root;
            var result = await OnlineService.Logout();
            if (Root != root || root == null) return;
            ShowStatus(result.Ok ? null : result.message, false);
        }

        void ShowState()
        {
            if (signedIn == null) return;
            var account = OnlineService.Account;
            var loggedIn = account != null;
            signedOut.SetVisible(!loggedIn);
            signedIn.SetVisible(loggedIn);
            if (loggedIn)
            {
                Q<Label>("account-name").text = account.username;
                SetVisible("moderator-badge", account.IsModerator);
                Q<Label>("account-since").text = string.Format(sinceFormat, account.created.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.InvariantCulture));
                country.Refresh();
                if (profileFor != account.id) LoadProfile(account.id);
            }
            else
            {
                profileFor = 0;
                signedIn.RemoveFromClassList("deleting");
            }
            if (loggedIn != shownLoggedIn)
            {
                shownLoggedIn = loggedIn;
                FocusLater(loggedIn ? country.Button : username);
            }
            ShowConnection();
            ShowPlaytime();
        }

        void Tick()
        {
            ShowConnection();
            ShowPlaytime();
        }

        void ShowPlaytime()
        {
            if (playtime == null) return;
            var shown = OnlineService.Account != null && AchievementList.Synced;
            playtime.SetVisible(shown);
            if (!shown) return;
            var minutes = PlaytimeTracker.Seconds / 60;
            if (minutes == shownPlaytimeMinutes) return;
            shownPlaytimeMinutes = minutes;
            playtime.text = minutes < 60 ? string.Format(CultureInfo.InvariantCulture, playtimeMinutesFormat, minutes)
                : string.Format(CultureInfo.InvariantCulture, playtimeFormat, minutes / 60, minutes % 60);
        }

        void ShowConnection()
        {
            if (connectionLabel == null) return;
            var endpoint = OnlineService.EndpointText;
            var error = OnlineService.LastError;
            string text;
            switch (OnlineService.State)
            {
                case OnlineState.Connecting:
                    text = string.Format(connectingFormat, endpoint);
                    break;
                case OnlineState.Connected:
                case OnlineState.LoggedIn:
                    text = string.Format(connectedFormat, endpoint) + (OnlineService.Encrypted ? "" : plaintextSuffix);
                    if (!string.IsNullOrEmpty(error)) text += ". " + error;
                    break;
                default:
                    text = string.Format(string.IsNullOrEmpty(error) ? offlineFormat : offlineReasonFormat, endpoint, error);
                    var retry = Mathf.CeilToInt(OnlineService.RetryIn);
                    if (retry > 0) text += string.Format(retryFormat, retry);
                    break;
            }
            connectionLabel.text = text;
            var online = OnlineService.State >= OnlineState.Connected;
            connectionBar.EnableInClassList("online", online);
            connectionIcon.SetIcon(online ? "cloud_done" : OnlineService.State == OnlineState.Connecting ? "sync" : "cloud_off");
            reconnect.SetVisible(OnlineService.State == OnlineState.Offline && OnlineService.EndpointError == null);
        }

        bool Listed => sentListed ?? profile?.listed ?? true;

        void LoadProfile(ulong id)
        {
            profileFor = id;
            profile = null;
            Q<Label>("account-rank").SetVisible(false);
            listed.Refresh();
            LoadProfileAsync(id, ++profileRequests).LogExceptionsAndForget();
        }

        async Awaitable LoadProfileAsync(ulong id, int request)
        {
            var r = await OnlineProfiles.Get((long)id, true);
            if (request != profileRequests || listed == null) return;
            if (!r.Ok)
            {
                ShowStatus(r.result.message, false);
                return;
            }
            profile = r.value;
            var p = profile.player;
            var rank = Q<Label>("account-rank");
            rank.text = p.rank > 0 ? string.Format(CultureInfo.InvariantCulture, rankFormat, p.rank, p.score)
                : string.Format(CultureInfo.InvariantCulture, unrankedFormat, p.score);
            rank.SetVisible(true);
            listed.Refresh();
        }

        void SetListed(bool on)
        {
            sentListed = on;
            SetListedAsync(on).LogExceptionsAndForget();
        }

        async Awaitable SetListedAsync(bool on)
        {
            var r = await OnlineProfiles.SetListed(on);
            if (listed == null) return;
            sentListed = null;
            if (r.Ok && profile != null) profile.listed = on;
            listed.Refresh();
            if (!r.Ok) ShowStatus(r.message, false);
        }

        int CountryIndex()
        {
            if (pendingCountry >= 0) return pendingCountry;
            if (sentCountry >= 0) return sentCountry;
            var account = OnlineService.Account;
            if (account == null || account.countryFromIp) return 0;
            return Countries.IndexOf(account.country) + 1;
        }

        string CountryText(int index)
        {
            if (index > 0) return Countries.All[index - 1].name;
            var ip = OnlineService.IpCountry;
            return string.IsNullOrEmpty(ip) ? autoCountryText : string.Format(autoCountryFormat, ip);
        }

        void SelectCountry(int index)
        {
            pendingCountry = index;
            countryApply?.ExecuteLater(CountryApplyDelayMs);
        }

        void ApplyCountry()
        {
            var index = pendingCountry;
            if (index < 0) return;
            pendingCountry = -1;
            sentCountry = index;
            ApplyCountryAsync(index == 0 ? "" : Countries.All[index - 1].code, ++countryRequests).LogExceptionsAndForget();
        }

        async Awaitable ApplyCountryAsync(string code, int request)
        {
            var result = await OnlineService.SetCountry(code);
            if (request != countryRequests) return;
            sentCountry = -1;
            if (country == null) return;
            country.Refresh();
            ShowStatus(result.Ok ? null : result.message, false);
        }
    }
}
