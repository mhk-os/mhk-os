using System.Collections.Generic;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Page to choose the driver. In an online lobby it lists only the lobby's drivers.</summary>
    public class CharacterScreen : CardGridScreen<CharacterDefinition>
    {
        [SerializeField, Tooltip("Special powerup shown for characters without one.")]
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
