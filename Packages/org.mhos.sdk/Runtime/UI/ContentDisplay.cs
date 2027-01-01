using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Names and pictures of tracks, drivers and karts looked up by id. Content that is not loaded shows its saved name and
    /// a placeholder picture.
    /// </summary>
    public static class ContentDisplay
    {
        public const string MissingTrackText = "No mod has this track.";
        const string MissingDriverFormat = "{0}\nNo mod has this driver.";
        const string MissingKartFormat = "{0}\nNo mod has this kart.";
        public const string MissingClass = "missing";

        static ContentRegistry Content => GameRoot.Instance.Content;
        static SaveData Save => GameRoot.Instance.Save;

        public static string TrackName(string id)
        {
            var track = Content.Get<TrackDefinition>(id);
            return track != null ? track.DisplayName : Known(Save.knownTracks, id, false);
        }

        public static string TrackGame(string id)
        {
            var track = Content.Get<TrackDefinition>(id);
            return track != null ? UiText.GameName(track.SourceGame) : Known(Save.knownTracks, id, true);
        }

        public static string CharacterName(string id)
        {
            var character = Content.Get<CharacterDefinition>(id);
            return character != null ? character.DisplayName : Known(Save.knownCharacters, id, false);
        }

        public static string KartName(string id)
        {
            var kart = Content.Get<KartDefinition>(id);
            return kart != null ? kart.DisplayName : Known(Save.knownKarts, id, false);
        }

        /// <summary>Fills the driver and kart pictures below <paramref name="parent"/>. An empty id hides its picture.</summary>
        public static void SetDriver(VisualElement parent, string characterId, string kartId)
        {
            var character = Content.Get<CharacterDefinition>(characterId);
            var portrait = character != null ? character.Portrait : null;
            SetPicture(parent.Q("driver-portrait"), characterId, character != null, portrait, CharacterName(characterId), MissingDriverFormat);
            var kart = Content.Get<KartDefinition>(kartId);
            if (kart != null && kart.IsNoKart) kartId = null;
            SetPicture(parent.Q("driver-kart"), kartId, kart != null, kart != null ? kart.Icon : null, KartName(kartId), MissingKartFormat);
        }

        static void SetPicture(VisualElement e, string id, bool loaded, Texture2D image, string name, string missingFormat)
        {
            if (e == null) return;
            var hasId = !string.IsNullOrEmpty(id);
            e.style.visibility = hasId ? Visibility.Visible : Visibility.Hidden;
            e.style.backgroundImage = image != null ? new StyleBackground(image) : new StyleBackground(StyleKeyword.Null);
            e.EnableInClassList(MissingClass, hasId && !loaded);
            e.tooltip = !hasId ? "" : loaded ? name : string.Format(missingFormat, name);
        }

        static string Known(List<KnownContent> list, string id, bool game)
        {
            var known = SaveData.Find(list, id);
            if (known == null) return game ? "" : id;
            return game ? known.game : known.name;
        }
    }
}
