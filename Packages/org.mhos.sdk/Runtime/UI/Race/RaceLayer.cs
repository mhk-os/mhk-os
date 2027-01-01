using MHK.Core;
using MHK.Race;

namespace MHK.UI
{
    /// <summary>Base class of the screens above the race HUD. The <see cref="RaceHud"/> opens and closes them.</summary>
    public abstract class RaceLayer : UiScreen
    {
        /// <summary>Set by the HUD before it opens the layer.</summary>
        public RaceManager Race { get; internal set; }
        /// <summary>Set by the HUD before it opens the layer.</summary>
        public RaceHud Hud { get; internal set; }

        protected static UserSettings Settings => GameRoot.Instance.Settings;

        protected override bool ReadyToBind => Race != null && GameRoot.Instance != null;
    }
}
