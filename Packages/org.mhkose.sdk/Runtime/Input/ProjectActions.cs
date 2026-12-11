using UnityEngine;
using UnityEngine.InputSystem;

namespace MHK.Input
{
    /// <summary>
    /// The project-wide actions asset (MHKControls): its UI map drives UI Toolkit navigation everywhere, the gameplay
    /// maps only run on per-player copies (<see cref="PlayerKartDriver"/>), so they stay off in the shared asset.
    /// </summary>
    public static class ProjectActions
    {
        public const string UiMap = "UI";
        public const string KartMap = "Kart";
        // macOS setting of the app's defaults domain, where PlayerPrefs live too.
        const string PressAndHoldKey = "ApplePressAndHoldEnabled";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void DisableGameplayMaps()
        {
            var actions = InputSystem.actions;
            if (actions == null) return;
            foreach (var map in actions.actionMaps)
                if (map.name != UiMap) map.Disable();
        }

        // macOS opens its accent menu when a letter key is held down (C to look back) and then takes the arrow keys for
        // that menu, so the kart stops answering the steering and throttle keys. The game turns the menu off for itself.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void DisableAccentMenu()
        {
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            if (PlayerPrefs.GetInt(PressAndHoldKey, 1) == 0) return;
            PlayerPrefs.SetInt(PressAndHoldKey, 0);
            PlayerPrefs.Save();
#endif
        }

        /// <summary>
        /// Turns the text input composition (IME) of every keyboard off for racing, so held letter keys stay game keys
        /// and no input method window takes the keys pressed with them.
        /// </summary>
        public static void DisableTextComposition()
        {
            foreach (var device in InputSystem.devices)
                if (device is Keyboard keyboard) keyboard.SetIMEEnabled(false);
        }
    }
}
