using System.Collections.Generic;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Page to choose the kart. In an online lobby it lists only the lobby's karts and picking one returns to the lobby.
    /// </summary>
    public class KartScreen : CardGridScreen<KartDefinition>
    {
        VisualElement speed, acceleration, handling;

        protected override IEnumerable<KartDefinition> Items
        {
            get
            {
                var character = Selection.character;
                var noKart = character != null && character.racesWithoutKart ? Content.Get<KartDefinition>(KartDefinition.NoKartId) : null;
                if (noKart != null) yield return noKart;
                var karts = Selection.lobbyPick == LobbyPick.Loadout ? LobbyScreen.LobbyContent<KartDefinition>() : Content.All<KartDefinition>();
                foreach (var k in karts) yield return k;
            }
        }

        protected override void BindPage()
        {
            speed = Q<VisualElement>("stat-speed");
            acceleration = Q<VisualElement>("stat-acceleration");
            handling = Q<VisualElement>("stat-handling");
            OnClick("cosmetics", () => Flow.Show<CosmeticsScreen>());
        }

        protected override string GameName(string game) =>
            Selection.lobbyPick == LobbyPick.Loadout ? OnlineUi.PackName(game) : UiText.GameName(game);

        protected override string CardTag(KartDefinition k) =>
            GameName(k.IsNoKart && Selection.character != null ? Selection.character.SourceGame : k.SourceGame);

        protected override string InfoGame(KartDefinition k) => CardTag(k);

        protected override Texture2D CardImage(KartDefinition k) => k.IsNoKart && Selection.character != null ? Selection.character.Portrait : k.Icon;

        protected override bool IsSelected(KartDefinition k) => k == Selection.kart;

        protected override void OnShown(KartDefinition k) => Flow.ShowOnTurntable(Selection.character, k);

        protected override void Describe(KartDefinition k)
        {
            SetFill(speed, k.speedRating);
            SetFill(acceleration, k.accelerationRating);
            SetFill(handling, k.handlingRating);
        }

        protected override void Pick(KartDefinition k)
        {
            Selection.kart = k;
            if (Selection.lobbyPick == LobbyPick.Loadout) LobbyScreen.ChooseLoadout(Flow, Selection.character, k);
            else
            {
                Settings.lastKartId = k.Id;
                Flow.ShowTrackChoice();
            }
        }

        static void SetFill(VisualElement bar, float value) => bar.style.scale = new Scale(new Vector3(Mathf.Clamp01(value), 1f, 1f));
    }
}
