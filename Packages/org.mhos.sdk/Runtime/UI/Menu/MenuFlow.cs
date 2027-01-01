using System;
using System.Collections.Generic;
using MHK.Audio;
using MHK.Core;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.UI
{
    /// <summary>
    /// Opens the main menu's screens, keeps the back history and holds the player's choices. As an overlay it shows menu
    /// screens over a race.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public partial class MenuFlow : MonoBehaviour
    {
        [Tooltip("Shows the chosen driver and kart on the turntable.")]
        public MenuShowcase showcase;
        [SerializeField, Tooltip("Menu stage with the turntable and the background.")]
        MenuStage stage;
        [SerializeField, Tooltip("Volume of the main menu music and of the player on the Music screen, from 0 to 1.")]
        [Range(0f, 1f)] float menuMusicVolume = 0.6f;
        [SerializeField, Tooltip("Click sound of the menu. When empty, the loaded mod with the highest priority sets it.")]
        AudioClip clickSound;
        [Tooltip("Screen opened at the start.")]
        public MenuScreen titleScreen;
        [Tooltip("Opened first until the player has chosen graphics settings once.")]
        public MenuScreen firstRunScreen;
        [SerializeField, Tooltip("Shows menu screens over another scene, such as Options in the pause menu. Plays no music and opens no start screen.")]
        bool overlay;

        readonly Stack<MenuScreen> history = new();

        public MenuScreen Current { get; private set; }
        public MenuSelection Selection { get; } = new();
        public float MenuMusicVolume => menuMusicVolume;

        /// <summary>Raised when an overlay closes.</summary>
        public event Action Closed;

        /// <summary>Screen the menu opens on top of the title at its next start. Cleared once used.</summary>
        [AutoStaticsCleanup] public static Type OpenOnStart { get; set; }

        ContentRegistry Content => GameRoot.Instance.Content;

        void Awake()
        {
            foreach (var s in GetComponentsInChildren<MenuScreen>(true)) s.gameObject.SetActive(false);
        }

        void Start()
        {
            if (clickSound == null) clickSound = ContentPack.Find(Content.Packs, p => p.uiClick);
            if (overlay) return;
            MusicPlayer.PlayMenu(menuMusicVolume);

            var settings = GameRoot.Instance.Settings;
            Selection.RestoreDriver(settings, Content);
            Selection.difficulty = settings.lastDifficulty;
            ShowcaseSelection();
            var start = settings.graphicsChosen || firstRunScreen == null ? StartScreen() : firstRunScreen;
            Show(start, false);
            var reopen = OpenOnStart;
            OpenOnStart = null;
            if (start != titleScreen) return;
            if (reopen != null) Show(GetComponentInChildren(reopen, true) as MenuScreen);
            else TrackRecordsScreen.ReturnAfterRace(this);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) SaveOpenRaceSettings();
        }

        void OnApplicationQuit() => SaveOpenRaceSettings();

        void SaveOpenRaceSettings()
        {
            if (Current is RaceSettingsScreen or RoomSettingsScreen or TrackListScreen or RecordsScreen or TrackRecordsScreen
                || history.Contains(Get<RaceSettingsScreen>()))
                GameRoot.Instance.SaveSettings();
        }

        MenuScreen StartScreen()
        {
            var baseMods = Get<BaseModsScreen>();
            var wanted = baseMods != null && ModSources.Enabled && ModSources.BaseGamesMissing && !GameRoot.Instance.Settings.baseModsSkipped;
            return wanted ? baseMods : titleScreen;
        }

        public T Get<T>() where T : MenuScreen => GetComponentInChildren<T>(true);

        /// <summary><paramref name="push"/> lets Back return to the current screen.</summary>
        public void Show(MenuScreen screen, bool push = true)
        {
            if (screen == null) return;
            if (push && Current != null && Current != screen) history.Push(Current);
            var previous = Current;
            Current = screen;
            if (previous != null && previous != screen) previous.gameObject.SetActive(false);
            SetShowcaseVisible(screen.ShowcaseVisible);
            if (screen.gameObject.activeSelf) screen.Rebuild();
            else screen.gameObject.SetActive(true);
        }

        public void Show<T>(bool push = true) where T : MenuScreen => Show(Get<T>(), push);

        /// <summary>Also saves the settings. In an overlay, Back from the first screen closes it.</summary>
        public void Back()
        {
            if (history.Count == 0 && !(overlay && Current != null)) return;
            Click();
            GameRoot.Instance.SaveSettings();
            if (history.Count == 0)
            {
                Close();
                return;
            }
            if (Current is CharacterScreen) Selection.trackFixed = false;
            Show(history.Pop(), false);
        }

        /// <summary>Opens the first screen of an overlay. Back from it closes the overlay.</summary>
        public void Open<T>() where T : MenuScreen
        {
            ClearHistory();
            Show<T>(false);
        }

        /// <summary>Closes the overlay without saving.</summary>
        public void Close()
        {
            if (Current == null) return;
            ClearHistory();
            var last = Current;
            Current = null;
            last.gameObject.SetActive(false);
            Closed?.Invoke();
        }

        /// <summary>Also clears the history and a fixed track.</summary>
        public void ShowTitle()
        {
            ClearHistory();
            Selection.trackFixed = false;
            Show(titleScreen, false);
        }

        /// <summary>Opens the download of the built-in mods while they are missing, and the title screen otherwise.</summary>
        public void ShowStart()
        {
            ClearHistory();
            Show(StartScreen(), false);
        }

        public void ClearHistory() => history.Clear();

        public void Click() => AudioManager.PlayUi(clickSound);

        public void SetShowcaseVisible(bool visible)
        {
            if (showcase != null && showcase.gameObject.activeSelf != visible) showcase.gameObject.SetActive(visible);
        }

        /// <summary>The driver wears the player's cosmetics.</summary>
        public void ShowOnTurntable(CharacterDefinition character, KartDefinition kart) =>
            ShowOnTurntable(character, kart, Cosmetics.CosmeticWardrobe.WornChoices(GameRoot.Instance.Settings, Content));

        public void ShowOnTurntable(CharacterDefinition character, KartDefinition kart, IReadOnlyList<Cosmetics.CosmeticChoice> cosmetics)
        {
            if (showcase != null && character != null) showcase.Show(character, kart, Selection.difficulty, cosmetics);
        }

        public void ShowcaseSelection() => ShowOnTurntable(Selection.character, Selection.kart);

        /// <summary>
        /// The area is in viewport units with y pointing up. Null puts the turntable back to its place in the scene.
        /// </summary>
        public void FrameShowcase(Rect? viewportArea)
        {
            if (stage != null) stage.FrameTurntable(viewportArea);
        }

        /// <summary>Pass true to start a drag and false to end it.</summary>
        public void DragShowcase(bool held)
        {
            if (stage != null) stage.DragTurntable(held);
        }

        /// <summary>Positive <paramref name="points"/> mean a drag to the right.</summary>
        public void DragShowcaseBy(float points)
        {
            if (stage != null) stage.DragTurntableBy(points);
        }

        /// <summary>Opens the next page after the driver and kart were picked, and saves the choice.</summary>
        public void ShowTrackChoice()
        {
            GameRoot.Instance.SaveSettings();
            ShowcaseSelection();
            if (Selection.mode == GameMode.Championship) Show<CupScreen>();
            else if (Selection.trackFixed && Selection.track != null) Get<TrackScreen>().Continue(Selection.track);
            else Show<TrackScreen>();
        }
    }
}
