using UnityEngine;
using UnityEngine.InputSystem;

namespace MHK.Input
{
    /// <summary>Settings of the shared input actions. The gameplay maps stay off here because every player uses a copy.</summary>
    public static class ProjectActions
    {
        public const string UiMap = "UI";
        public const string KartMap = "Kart";
        const string PressAndHoldKey = "ApplePressAndHoldEnabled";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void DisableGameplayMaps()
        {
            var actions = InputSystem.actions;
            if (actions == null) return;
            foreach (var map in actions.actionMaps)
                if (map.name != UiMap) map.Disable();
        }

        /// <summary>Holding a letter key on macOS opens the accent menu, which would take over the driving keys.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void DisableAccentMenu()
        {
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            if (PlayerPrefs.GetInt(PressAndHoldKey, 1) == 0) return;
            PlayerPrefs.SetInt(PressAndHoldKey, 0);
            PlayerPrefs.Save();
#endif
        }

        /// <summary>Keeps input methods from catching held letter keys during a race.</summary>
        public static void DisableTextComposition()
        {
            foreach (var device in InputSystem.devices)
                if (device is Keyboard keyboard) keyboard.SetIMEEnabled(false);
        }
    }
}
