using MHK.Core;
using UnityEngine;
using Application = UnityEngine.Device.Application;

namespace MHK.UI
{
    /// <summary>Page with the sound, camera and control options. The pause menu opens it too.</summary>
    public partial class OptionsScreen : MenuScreen
    {
        [SerializeField, Tooltip("Names of the Close, Far and POV cameras, in this order.")]
        string[] cameraModeNames = { "Close", "Far", "POV" };
        [SerializeField, Tooltip("Value of the keyboard and UI layout rows while they are unchanged.")]
        string defaultKeysText = "Default";
        [SerializeField, Tooltip("Value of the keyboard and UI layout rows after the player changed them.")]
        string customKeysText = "Custom";

        protected override void Bind()
        {
            var s = Settings;
            BindTelemetry();
            BindSlider("master-volume", s.masterVolume, v => s.masterVolume = v);
            BindSlider("music-volume", s.musicVolume, v => s.musicVolume = v);
            BindSlider("effects-volume", s.sfxVolume, v => s.sfxVolume = v);
            BindChoice("camera", () => s.cameraMode, v => s.cameraMode = v, CameraModeName);
            BindChoice("touch-controls", () => s.touchControls, v => s.touchControls = v, click: false);
            BindChoice("auto-accelerate", () => s.autoAccelerate, v => s.autoAccelerate = v, click: false);
            BindLink("ui-layout", s.uiLayout.custom ? customKeysText : defaultKeysText, () => Flow.Show<UiLayoutScreen>());
            BindLink("graphics", s.graphics.preset.ToString(), () => Flow.Show<GraphicsScreen>());
            if (Application.isMobilePlatform) SetVisible("controls", false);
            else BindLink("controls", string.IsNullOrEmpty(s.keyBindings) ? defaultKeysText : customKeysText, () => Flow.Show<ControlsScreen>());
        }

        string CameraModeName(CameraMode mode)
        {
            var i = (int)mode;
            return cameraModeNames != null && i < cameraModeNames.Length ? cameraModeNames[i] : mode.ToString();
        }
    }
}
