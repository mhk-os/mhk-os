using System;
using System.Collections.Generic;
using System.Globalization;
using MHK.Core;
using MHK.Modding;
using MHK.Online;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Shared bits of the online pages: short names of mod sets ("MHK", "MHK + TINcan", "MHK 2"), the settings of a lobby as
    /// <see cref="InfoChips"/>, ping bars and engine class names.
    /// </summary>
    public static class OnlineUi
    {
        /// <summary>The four original games: together they are "MHK".</summary>
        static readonly string[] BaseGames = { "mhk2", "mhk3", "mhke", "mhkt" };

        // Short names of the known packs; other packs use their title.
        static readonly Dictionary<string, string> ShortNames = new(StringComparer.OrdinalIgnoreCase)
        {
            { "mhk2", "MHK 2" }, { "mhk3", "MHK 3" }, { "mhke", "MHK Extra" }, { "mhkt", "MHK Thunder" }, { "tincan", "TINcan" },
        };

        /// <summary>Most pack names a set name lists before it becomes "N mods".</summary>
        const int MaxNamedPacks = 2;

        /// <summary>
        /// Fills <paramref name="container"/> (a <c>.tabs</c> row) with segmented chips (icon, label, tooltip; a null icon
        /// = label only) with exactly one <c>.selected</c>; picking one moves the selection and calls <paramref name="onPick"/>.
        /// Left / Right move between them like any row of buttons.
        /// </summary>
        public static List<Button> Segmented(VisualElement container, IReadOnlyList<(string icon, string text, string tip)> items, int selected,
            Action<int> onPick)
        {
            container.Clear();
            var buttons = new List<Button>();
            for (var i = 0; i < items.Count; i++)
            {
                var (icon, text, tip) = items[i];
                var chip = new Button { tooltip = tip ?? "" };
                chip.AddToClassList("chip");
                chip.AddToClassList("seg-chip");
                if (!string.IsNullOrEmpty(icon))
                {
                    var iconElement = new VisualElement { pickingMode = PickingMode.Ignore };
                    iconElement.AddToClassList("icon");
                    iconElement.AddToClassList("i-" + icon);
                    chip.Add(iconElement);
                }
                var label = new Label(text) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("seg-chip-label");
                chip.Add(label);
                chip.EnableInClassList("selected", i == selected);
                var index = i;
                chip.clicked += () =>
                {
                    foreach (var other in buttons) other.EnableInClassList("selected", other == chip);
                    onPick(index);
                };
                container.Add(chip);
                buttons.Add(chip);
            }
            return buttons;
        }

        /// <summary>Short name of one pack: "MHK 2", "TINcan", else its title.</summary>
        public static string PackName(string packId) =>
            ShortNames.TryGetValue(packId ?? "", out var name) ? name : UiText.GameName(packId);

        /// <summary>
        /// Short name of a set of packs: the four original games are "MHK", others are added by name ("MHK + TINcan"),
        /// more than two names become "N mods". <see cref="SetTooltip"/> lists them all.
        /// </summary>
        public static string SetName(IReadOnlyList<string> packs) => string.Join(" + ", SetNames(packs));

        public static void PackChips(VisualElement parent, IReadOnlyList<string> packs) =>
            InfoChips.Set(parent, SetNames(packs).ToArray());

        static List<string> SetNames(IReadOnlyList<string> packs)
        {
            if (packs == null || packs.Count == 0) return new List<string> { "-" };
            var names = new List<string>();
            var hasBase = Array.TrueForAll(BaseGames, g => Contains(packs, g));
            if (hasBase) names.Add("MHK");
            foreach (var p in packs)
                if (!(hasBase && Array.IndexOf(BaseGames, p.ToLowerInvariant()) >= 0)) names.Add(PackName(p));
            if (names.Count > MaxNamedPacks)
                return hasBase ? new List<string> { "MHK", $"{names.Count - 1} mods" } : new List<string> { $"{names.Count} mods" };
            return names;
        }

        /// <summary>Every pack of the set by name, one per line (tooltips).</summary>
        public static string SetTooltip(IReadOnlyList<string> packs)
        {
            var names = new List<string>();
            if (packs != null)
                foreach (var p in packs) names.Add(UiText.GameName(p));
            return string.Join("\n", names);
        }

        static bool Contains(IReadOnlyList<string> list, string id)
        {
            foreach (var s in list)
                if (string.Equals(s, id, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Name of engine class <paramref name="engineClass"/> (GameConfig.difficulties), empty outside them.</summary>
        public static string EngineClassName(int engineClass)
        {
            var classes = GameRoot.Instance.Config.difficulties;
            return engineClass >= 0 && engineClass < classes.Length ? classes[engineClass].label : "";
        }

        /// <summary>Engine classes there are (GameConfig.difficulties), at least one.</summary>
        public static int EngineClassCount => Math.Max(1, GameRoot.Instance.Config.difficulties.Length);

        /// <summary>Races of the mode end at the finish line (race sets and championships), so laps and the finish rules apply.</summary>
        public static bool RacesToLine(RoomMode mode) => mode is RoomMode.RaceSet or RoomMode.Championship;

        /// <summary>Knocked out karts drive on as ghosts in the mode (battles and Last Man Standing).</summary>
        public static bool HasGhosts(RoomMode mode) => mode is RoomMode.BattleSet or RoomMode.LastManStandingSet;

        /// <summary>Icon and name of a lobby mode (a championship's cup, or its own track count).</summary>
        public static (string icon, string text) Mode(RoomSettings s) => s.mode switch
        {
            RoomMode.BattleSet => ("swords", "Battles"),
            RoomMode.LastManStandingSet => ("person", "Last Man Standing"),
            RoomMode.Championship when s.CustomTracks => ("emoji_events", TrackCount(s.trackIds.Count)),
            RoomMode.Championship => ("emoji_events", CupName(s.cupId)),
            _ => ("sports_score", "Races"),
        };

        static string TrackCount(int n) => n == 1 ? "1 track" : n.ToString(CultureInfo.InvariantCulture) + " tracks";

        /// <summary>Online races use each track's laps. A vote, an empty list or different counts have no single default.</summary>
        public static int DefaultLaps(RoomSettings room, ContentRegistry content)
        {
            if (room.mode != RoomMode.Championship) return 0;
            var tracks = room.CustomTracks ? null : content.Get<CupDefinition>(room.cupId)?.tracks;
            var count = room.CustomTracks ? room.trackIds.Count : tracks?.Count ?? 0;
            var laps = 0;
            for (var i = 0; i < count; i++)
            {
                var track = tracks != null ? tracks[i] : content.Get<TrackDefinition>(room.trackIds[i]);
                if (track == null || i > 0 && track.defaultLaps != laps) return 0;
                laps = track.defaultLaps;
            }
            return laps;
        }

        /// <summary>Laps of a room as a short text, automatic when the count varies or is not known yet.</summary>
        public static string LapsText(int laps) =>
            laps == 0 ? "Auto laps" : laps == 1 ? "1 lap" : laps.ToString(CultureInfo.InvariantCulture) + " laps";

        /// <summary>Seconds as a short duration, "45 s", "2 min" or "1 min 30 s".</summary>
        public static string Duration(int seconds)
        {
            var minutes = seconds / 60;
            var rest = seconds % 60;
            if (minutes == 0) return rest.ToString(CultureInfo.InvariantCulture) + " s";
            var text = minutes.ToString(CultureInfo.InvariantCulture) + " min";
            return rest == 0 ? text : text + " " + rest.ToString(CultureInfo.InvariantCulture) + " s";
        }

        /// <summary>Name of a lobby's cup, "Championship" when it is not loaded.</summary>
        public static string CupName(string cupId)
        {
            var cup = GameRoot.Instance.Content.Get<Modding.CupDefinition>(cupId);
            return cup != null ? cup.DisplayName : "Championship";
        }

        /// <summary>
        /// The rules of a lobby as chips into <paramref name="row"/> (cleared first). Every lobby shows mode,
        /// engine class, laps (races to the line only), items and AI. <paramref name="detailed"/> (private rooms) adds the
        /// finish rules, the ghosts' items, the track pick and the races per set.
        /// </summary>
        public static void SettingsChips(VisualElement row, RoomSettings s, bool detailed, int? defaultLaps = null)
        {
            InfoChips.Clear(row);
            var (modeIcon, modeText) = Mode(s);
            InfoChips.Add(row, modeIcon, modeText, s.mode == RoomMode.Championship ? "Championship" : null);
            InfoChips.Add(row, "speed", EngineClassName(s.engineClass), "Engine class");
            var toLine = RacesToLine(s.mode);
            if (toLine)
            {
                var laps = s.laps > 0 ? s.laps : defaultLaps ?? DefaultLaps(s, GameRoot.Instance.Content);
                InfoChips.Add(row, "flag", LapsText(laps), s.laps == 0 ? "Every track's own lap count" : "Laps per race");
            }
            InfoChips.Add(row, "redeem", s.items ? s.itemOdds.Count > 0 ? "Custom items" : "Items" : "No items",
                s.items ? s.itemOdds.Count > 0 ? "The host chose which powerups can appear" : "All powerups enabled" : "No items",
                s.items ? InfoChipState.Normal : InfoChipState.Off);
            AiChip(row, s.maxAi);
            InfoChips.Add(row, "bolt", s.slipstream ? "Slipstream" : "No slipstream",
                s.slipstream ? "Follow a kart closely for a speed boost" : "Following a kart gives no boost",
                s.slipstream ? InfoChipState.Normal : InfoChipState.Off);
            if (!detailed) return;
            var collisions = s.racerCollisions switch
            {
                RacerCollisionMode.Off => "No collisions",
                RacerCollisionMode.PowerupStops => "Pass stopped racers",
                _ => "Racer collisions",
            };
            InfoChips.Add(row, "compare_arrows", collisions, RuleRows.CollisionTip(s.racerCollisions),
                s.racerCollisions == RacerCollisionMode.Off ? InfoChipState.Off : InfoChipState.Normal);
            if (toLine)
            {
                InfoChips.Add(row, "hourglass_top", "Wait " + Duration(s.finishWait), "The race goes on this long after the first kart finished.");
                if (s.endAtLine)
                    InfoChips.Add(row, "skip_next", "End at the line",
                        "After the winner finishes, every kart finishes when it next crosses the line. Lapped karts show the laps they are down.");
            }
            if (HasGhosts(s.mode) && s.items)
                InfoChips.Add(row, "visibility_off", s.ghostItems ? "Ghost items" : "No ghost items",
                    s.ghostItems ? "Knocked out karts drive on as ghosts and pick up light powerups." : "Knocked out karts drive on as ghosts through the item boxes.",
                    s.ghostItems ? InfoChipState.Normal : InfoChipState.Off);
            if (s.mode != RoomMode.Championship)
            {
                InfoChips.Add(row, s.OwnerPicks ? "edit" : "how_to_vote", s.OwnerPicks ? "Owner picks" : "Vote", "How the next track is chosen");
                InfoChips.Add(row, "repeat", s.racesPerSet == 1 ? "1 race" : s.racesPerSet.ToString(CultureInfo.InvariantCulture) + " races", "Races per set");
            }
        }

        /// <summary>The AI chip of a lobby: how many computer drivers fill free slots at most (<see cref="RoomSettings.maxAi"/>).</summary>
        public static VisualElement AiChip(VisualElement row, int maxAi, bool iconOnly = false) =>
            InfoChips.Add(row, "smart_toy", iconOnly ? null : maxAi > 0 ? "AI " + maxAi.ToString(CultureInfo.InvariantCulture) : "No AI",
                maxAi > 0 ? $"Computer drivers fill free places, up to {maxAi} per race." : "Humans only, no computer drivers.",
                maxAi > 0 ? InfoChipState.Normal : InfoChipState.Off);

        /// <summary>Ping as signal bars: the icon name for <paramref name="ms"/> (0 = unknown).</summary>
        public static string PingIcon(int ms) => ms <= 0 ? "signal_cellular_alt_1_bar" : ms <= 80 ? "signal_cellular_alt" : ms <= 160 ? "signal_cellular_alt_2_bar" : "signal_cellular_alt_1_bar";

        /// <summary>Ping state: good up to 80 ms, bad above 160 ms.</summary>
        public static InfoChipState PingState(int ms) => ms <= 0 ? InfoChipState.Off : ms <= 80 ? InfoChipState.Good : ms <= 160 ? InfoChipState.Normal : InfoChipState.Bad;

        /// <summary>
        /// The packs' logos in fixed-size boxes (<c>.pack-logo</c>, scaled to fit, equal gaps): logos come in different image
        /// sizes. A pack without a logo (or not loaded) shows the extension icon.
        /// </summary>
        public static void FillLogos(VisualElement row, IReadOnlyList<string> packs)
        {
            row.Clear();
            foreach (var id in packs) row.Add(Logo(FindPack(id), id));
        }

        /// <summary>One logo box (<see cref="FillLogos"/>).</summary>
        public static VisualElement Logo(ContentPack pack, string packId)
        {
            var logo = new VisualElement { pickingMode = PickingMode.Ignore, tooltip = UiText.GameName(packId) };
            logo.AddToClassList("pack-logo");
            if (pack != null && pack.logo != null) logo.SetImage(pack.logo);
            else logo.AddToClassList("pack-logo-missing");
            return logo;
        }

        /// <summary>The loaded pack <paramref name="id"/> (case-insensitive), null when not loaded.</summary>
        public static ContentPack FindPack(string id)
        {
            foreach (var p in GameRoot.Instance.Content.Packs)
                if (p != null && string.Equals(p.packId, id, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        /// <summary>
        /// Icon and name of a player's device (<c>LobbyMember.platform</c>, <c>RaceSlot.platform</c>): a computer for Windows,
        /// macOS and Linux, a phone for Android and iOS, no icon (null) when unknown.
        /// </summary>
        public static (string icon, string name) PlatformIcon(int platform) => platform switch
        {
            1 => ("computer", "Windows"),
            2 => ("computer", "macOS"),
            3 => ("computer", "Linux"),
            4 => ("phone_android", "Android"),
            5 => ("phone_iphone", "iOS"),
            _ => (null, null),
        };

        /// <summary>
        /// Keyboard / gamepad moves on the whole screen <paramref name="root"/> (footer included): the nearest focusable element
        /// whose centre lies beyond the focused element's edge, nearest row (or column) first, then the least sideways, without
        /// wrapping around. The default navigation only takes elements straight in line, wraps around, and is thrown off by
        /// grown (scaled) selected chips and cards. <paramref name="route"/> may decide first: it returns where to go, null for
        /// the nearest, or the element itself to stay. Text fields keep Left / Right for the caret until it reaches their edge,
        /// the text field of a number input (<see cref="NumberInput"/>) leaves them to the input, which steps its value.
        /// </summary>
        public static void Spatial(VisualElement root, Func<VisualElement, NavigationMoveEvent.Direction, VisualElement> route = null)
        {
            // Text fields move the focus themselves (wrapping around) before the event bubbles up: their moves are taken on
            // the way down, every other one on the way up (after controls such as SettingChoice used Left / Right).
            root.RegisterCallback<NavigationMoveEvent>(e => Move(e, true), TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationMoveEvent>(e => Move(e, false));

            void Move(NavigationMoveEvent e, bool fields)
            {
                if (e.target is not VisualElement from || e.direction is NavigationMoveEvent.Direction.None
                        or NavigationMoveEvent.Direction.Next or NavigationMoveEvent.Direction.Previous)
                    return;
                var field = from as TextField ?? from.GetFirstAncestorOfType<TextField>();
                if ((field != null) != fields) return;
                if (field != null && e.direction is NavigationMoveEvent.Direction.Left or NavigationMoveEvent.Direction.Right
                    && field.parent != null && field.parent.ClassListContains("number-input"))
                    return;
                var to = route?.Invoke(from, e.direction);
                if (to == null)
                {
                    var length = field?.value?.Length ?? 0;
                    if (field != null && ((e.direction == NavigationMoveEvent.Direction.Left && field.cursorIndex > 0)
                                          || (e.direction == NavigationMoveEvent.Direction.Right && field.cursorIndex < length)))
                        return;
                    to = Nearest(root, field ?? from, e.direction) ?? from;
                }
                if (to != from && !CanFocus(to)) to = from;
                if (to != from) to.Focus();
                e.StopImmediatePropagation();
                from.focusController?.IgnoreEvent(e);
            }
        }

        // Unscaled rectangle on the panel (layout in the parent's space: a grown selected card keeps its grid cell).
        static Rect Rect(VisualElement v) => v.parent != null ? v.parent.LocalToWorld(v.layout) : v.worldBound;

        static VisualElement Nearest(VisualElement root, VisualElement from, NavigationMoveEvent.Direction d)
        {
            var f = Rect(from);
            var vertical = d is NavigationMoveEvent.Direction.Up or NavigationMoveEvent.Direction.Down;
            var sign = d is NavigationMoveEvent.Direction.Down or NavigationMoveEvent.Direction.Right ? 1f : -1f;
            VisualElement best = null;
            var bestScore = float.MaxValue;
            root.Query<VisualElement>().Where(v => v != from && v.tabIndex >= 0 && CanFocus(v) && !from.Contains(v)).ForEach(v =>
            {
                var c = Rect(v);
                if (c.width <= 0f || c.height <= 0f) return;
                // Ahead: the candidate starts beyond the focused element's far edge (a quarter of the smaller size of overlap
                // allowed: grid rows may overlap a little).
                var ahead = vertical ? (sign > 0 ? c.yMin - f.yMax : f.yMin - c.yMax) : (sign > 0 ? c.xMin - f.xMax : f.xMin - c.xMax);
                if (ahead < -0.25f * (vertical ? Mathf.Min(f.height, c.height) : Mathf.Min(f.width, c.width))) return;
                var gap = Mathf.Max(0f, ahead);
                var side = vertical
                    ? Mathf.Max(0f, Mathf.Max(c.xMin - f.xMax, f.xMin - c.xMax))
                    : Mathf.Max(0f, Mathf.Max(c.yMin - f.yMax, f.yMin - c.yMax));
                var across = vertical ? Mathf.Abs(c.center.x - f.center.x) : Mathf.Abs(c.center.y - f.center.y);
                var score = gap + side * 2f + across * 0.02f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = v;
                }
            });
            return best;
        }

        /// <summary>The element takes the focus now (shown, enabled, focusable).</summary>
        public static bool CanFocus(VisualElement v) =>
            v != null && v.panel != null && v.canGrabFocus && v.resolvedStyle.display != DisplayStyle.None && v.resolvedStyle.visibility == Visibility.Visible;

        /// <summary>The selected chip of a <see cref="Segmented"/> row, else its first.</summary>
        public static VisualElement SelectedChip(VisualElement row) => row.Q(className: "selected") ?? (row.childCount > 0 ? row[0] : null);
    }
}
