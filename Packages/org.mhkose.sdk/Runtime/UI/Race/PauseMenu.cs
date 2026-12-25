using MHK.Core;
using MHK.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Pause menu of a race. Standings, Screenshot and Options open over it while the race stays paused.</summary>
    public class PauseMenu : RaceLayer
    {
        const string UiCancelAction = ProjectActions.UiMap + "/Cancel";

        [SerializeField, Tooltip("Menu Flow that holds the Options screen and the screens it links to. Leave empty to hide the Options button.")]
        MenuFlow options;
        [SerializeField, Tooltip("Championship standings before this race.")]
        StandingsTable standings = new();
        [SerializeField, Tooltip("Photo mode opened by the Screenshot button. Leave empty to hide the button.")]
        PhotoMode photo;

        [Header("Online")]
        [SerializeField, Tooltip("Quit button in online races.")]
        string leaveRaceText = "Leave race";
        [SerializeField, Tooltip("Question before leaving an online race.")]
        string leaveRaceQuestion = "Leave the race and the lobby?";
        [SerializeField, Tooltip("Confirm button of the leave question.")]
        string leaveRaceConfirm = "Leave";
        [SerializeField, Tooltip("Button that ends a solo race while someone waits to join. {0} is their name.")]
        string endRaceFormat = "End race for {0}";

        VisualElement panel, standingsColumn, standingsPage;
        Button continueButton, optionsButton, endRaceButton, standingsButton, standingsBack, photoButton;
        InputAction uiCancel;
        bool shownEndRace, standingsOpen;
        /// <summary>
        /// Escape is both cancel and the Pause key. This keeps one press from closing the standings and the menu together.
        /// </summary>
        int standingsClosedFrame = -1;

        bool OptionsOpen => options != null && options.Current != null;

        protected override void Bind()
        {
            panel = Q<VisualElement>("panel");
            panel.RemoveFromClassList("shown");
            continueButton = Q<Button>("continue");
            continueButton.clicked += () => Race.SetPaused(false);
            Q<Button>("restart").clicked += () => Race.Restart();
            optionsButton = Q<Button>("options");
            if (options != null)
            {
                optionsButton.clicked += OpenOptions;
                options.Closed += OnOptionsClosed;
            }
            else optionsButton.SetVisible(false);
            Race.PauseKeyHandler = OnPauseKey;
            BindStandings();
            BindPhoto();
            var quit = Q<Button>("quit");
            endRaceButton = Q<Button>("end-race");
            endRaceButton.SetVisible(false);
            shownEndRace = false;
            if (Race.IsOnline) BindOnline(quit);
            else quit.clicked += () => Race.QuitToMenu();
        }

        void BindStandings()
        {
            standingsColumn = Q<VisualElement>("standings-column");
            standingsColumn.SetVisible(false);
            standingsOpen = false;
            standingsButton = Q<Button>("standings");
            var session = Race.Session;
            var shown = !Race.IsOnline && session.mode == GameMode.Championship && session.raceIndex > 0;
            standingsButton.SetVisible(shown);
            if (!shown) return;
            standingsPage = Q<VisualElement>("standings-page");
            Q<Label>("standings-title").text = standings.FillBeforeCupRace(standingsPage, session, this);
            standingsBack = Q<Button>("standings-back");
            standingsButton.clicked += OpenStandings;
            standingsBack.clicked += CloseStandings;
            Root.RegisterCallback<NavigationCancelEvent>(OnCancel);
        }

        void BindPhoto()
        {
            photoButton = Q<Button>("photo");
            var session = Race.Session;
            var shown = photo != null && session != null && !Race.IsOnline && !Race.IsAttract && Race.RaceCamera != null &&
                        session.mode is GameMode.SingleRace or GameMode.Championship or GameMode.Battle or GameMode.LastManStanding;
            photoButton.SetVisible(shown);
            if (!shown) return;
            photoButton.clicked += OpenPhoto;
            photo.Closed += OnPhotoClosed;
        }

        void OpenPhoto()
        {
            photoButton.Blur();
            photo.Open(Race, Hud);
        }

        void OnPhotoClosed()
        {
            if (IsBound) ShowPanel(photoButton);
        }

        void OpenStandings()
        {
            standingsOpen = true;
            panel.SetVisible(false);
            ShowColumn(standingsColumn, standingsBack);
            standings.Show(standingsPage);
        }

        void CloseStandings()
        {
            standingsOpen = false;
            standingsClosedFrame = Time.frameCount;
            standingsColumn.SetVisible(false);
            ShowPanel(standingsButton);
        }

        void OnCancel(NavigationCancelEvent e)
        {
            if (!standingsOpen) return;
            e.StopPropagation();
            CloseStandings();
        }

        void BindOnline(Button quit)
        {
            Q<Label>("title").text = Race.Track != null ? Race.Track.DisplayName : "";
            Q<Button>("restart").SetVisible(false);
            quit.Q<VisualElement>(className: "icon")?.SetIcon("logout");
            var label = quit.Q<Label>(className: "button-label");
            if (label != null) label.text = leaveRaceText;
            quit.clicked += () => ConfirmPrompt.Show(panel, leaveRaceQuestion, leaveRaceConfirm, () => Race.QuitToMenu(), () => quit.Focus());
            endRaceButton.clicked += () =>
            {
                Race.Online?.EndSoloRaceEarly();
                Race.SetPaused(false);
            };
            RefreshEndRace();
        }

        void Update()
        {
            if (IsBound && Race != null && Race.IsOnline) RefreshEndRace();
        }

        void RefreshEndRace()
        {
            var online = Race.Online;
            var waiting = online != null && online.Solo && online.JoinWaitingUser != null && !online.EndRequested && online.Results == null;
            if (waiting == shownEndRace) return;
            shownEndRace = waiting;
            var focused = endRaceButton.focusController != null && endRaceButton.focusController.focusedElement == endRaceButton;
            endRaceButton.SetVisible(waiting);
            if (waiting) endRaceButton.Q<Label>("end-race-label").text = string.Format(endRaceFormat, online.JoinWaitingUser);
            else if (focused) continueButton.Focus();
        }

        protected override void AfterBind() => ShowPanel(continueButton);

        protected override void Unbind()
        {
            if (options != null)
            {
                if (OptionsOpen)
                {
                    options.Close();
                    GameRoot.Instance.SaveSettings();
                }
                options.Closed -= OnOptionsClosed;
            }
            if (photo != null)
            {
                photo.Closed -= OnPhotoClosed;
                photo.Close();
            }
            if (Race != null) Race.PauseKeyHandler = null;
            panel = standingsColumn = standingsPage = null;
            continueButton = optionsButton = endRaceButton = standingsButton = standingsBack = photoButton = null;
            standingsOpen = false;
        }

        void ShowPanel(Button focus) => ShowColumn(panel, focus);

        static void ShowColumn(VisualElement column, Button focus)
        {
            column.SetVisible(true);
            column.RemoveFromClassList("shown");
            column.schedule.Execute(() => column.AddToClassList("shown")).ExecuteLater(UiAnim.FrameMs);
            focus.Focus();
        }

        void OpenOptions()
        {
            options.Selection.track = Race.Track;
            panel.SetVisible(false);
            options.Open<OptionsScreen>();
        }

        void OnOptionsClosed()
        {
            Race.ApplySettings();
            if (Hud != null) Hud.ApplySettings();
            if (IsBound) ShowPanel(optionsButton);
        }

        bool OnPauseKey()
        {
            if (photo != null && photo.TakePauseKey()) return true;
            if (standingsOpen)
            {
                CloseStandings();
                return true;
            }
            if (standingsClosedFrame == Time.frameCount) return true;
            if (!OptionsOpen) return false;
            uiCancel ??= InputSystem.actions != null ? InputSystem.actions.FindAction(UiCancelAction) : null;
            if (uiCancel != null && uiCancel.WasPressedThisFrame()) return true;
            var root = options.Current.Root;
            if (root == null) return true;
            var target = root.focusController?.focusedElement as VisualElement ?? root;
            using var e = NavigationCancelEvent.GetPooled();
            target.SendEvent(e);
            return true;
        }
    }
}
