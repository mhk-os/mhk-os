using System.Collections.Generic;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Driver choice (Character.uxml): a card per character and the info panel below the showcase. The hovered or
    /// focused card is described and put on the turntable, picking one goes on to the kart. For the online lobby
    /// (<see cref="LobbyPick.Loadout"/>) it lists the lobby's drivers only.
    /// </summary>
    public class CharacterScreen : CardGridScreen<CharacterDefinition>
    {
        [SerializeField, Tooltip("Special fact value of characters without a special powerup.")]
        string noSpecialName = "Random item";

        VisualElement kartLine, specialThumb, specialSymbol, kartThumb;
        Label specialText, kartText;

        protected override IEnumerable<CharacterDefinition> Items =>
            Selection.lobbyPick == LobbyPick.Loadout ? LobbyScreen.LobbyContent<CharacterDefinition>() : Content.All<CharacterDefinition>();

        protected override void BindPage()
        {
            specialText = Q<Label>("info-special-text");
            specialThumb = Q<VisualElement>("info-special-thumb");
            specialSymbol = Q<VisualElement>("info-special-symbol");
            kartLine = Q<VisualElement>("info-kart");
            kartText = Q<Label>("info-kart-text");
            kartThumb = Q<VisualElement>("info-kart-thumb");
        }

        protected override string GameName(string game) =>
            Selection.lobbyPick == LobbyPick.Loadout ? OnlineUi.PackName(game) : UiText.GameName(game);

        protected override string CardTag(CharacterDefinition c) => "";

        protected override Texture2D CardImage(CharacterDefinition c) => c.Portrait;

        protected override bool IsSelected(CharacterDefinition c) => c == Selection.character;

        protected override void OnShown(CharacterDefinition c) => Flow.ShowOnTurntable(c, DefaultKart(c));

        // In the lobby the driver's default kart counts only when it is lobby content (the No kart always is).
        KartDefinition DefaultKart(CharacterDefinition c)
        {
            if (Selection.lobbyPick == LobbyPick.None && c == Selection.character && Selection.kart != null) return Selection.kart;
            var kart = Content.DefaultKart(c);
            return Selection.lobbyPick != LobbyPick.Loadout || (kart != null && kart.IsNoKart)
                   || LobbyScreen.LobbyContent<KartDefinition>().Contains(kart) ? kart : null;
        }

        protected override void Describe(CharacterDefinition c)
        {
            var special = c.specialPowerup;
            specialText.text = special != null ? special.DisplayName : noSpecialName;
            var specialIcon = special != null ? special.Icon : null;
            specialThumb.SetImage(specialIcon);
            specialSymbol.SetVisible(specialIcon == null);
            var kart = DefaultKart(c);
            kartLine.SetVisible(kart != null);
            if (kart != null)
            {
                kartText.text = kart.DisplayName;
                kartThumb.SetImage(kart.Icon);
            }
        }

        protected override void Pick(CharacterDefinition c)
        {
            Selection.kart = DefaultKart(c);
            Selection.character = c;
            if (Selection.lobbyPick != LobbyPick.Loadout)
            {
                Settings.lastCharacterId = c.Id;
                Settings.lastKartId = Selection.kart?.Id;
            }
            Flow.Show<KartScreen>();
        }
    }
}
