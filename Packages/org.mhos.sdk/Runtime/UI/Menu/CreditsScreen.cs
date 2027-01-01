using Application = UnityEngine.Device.Application;

namespace MHK.UI
{
    /// <summary>Credits page with a link to the Discord server.</summary>
    public class CreditsScreen : MenuScreen
    {
        protected override void Bind()
        {
            OnClick("discord", () => Application.OpenURL("https://discord.gg/buJ64SrHxY"));
        }
    }
}
