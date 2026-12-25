using System;
using System.Collections.Generic;
using System.Linq;
using MHK.Core;
using MHK.Modding;
using MHK.Powerups;
using MHK.Race;

namespace MHK.UI
{
    /// <summary>What the card pages pick for the online lobby.</summary>
    public enum LobbyPick
    {
        None,
        /// <summary>The player's driver and kart.</summary>
        Loadout,
        /// <summary>A track for the running vote.</summary>
        Vote,
        /// <summary>The room owner's track or cup for the next race.</summary>
        OwnerPick,
        /// <summary>A track for a race against computer drivers.</summary>
        Solo,
    }

    /// <summary>The player's choices in the menu. Builds the race session from them.</summary>
    public sealed class MenuSelection
    {
        /// <summary>Engine class of time trials while the player has no personal best.</summary>
        public const Difficulty TimeTrialClass = Difficulty.Hard;

        public GameMode mode;
        public CharacterDefinition character;
        public KartDefinition kart;
        /// <summary>Null shows all games.</summary>
        public string gameFilter;
        public Difficulty difficulty = Difficulty.Medium;
        public int opponents = GameSession.DefaultOpponents;
        /// <summary>A negative value uses <see cref="DefaultChampionshipOpponents"/>.</summary>
        public int championshipOpponents = -1;
        public int laps = 3;
        public bool useTrackLaps = true;
        public bool slipstream;
        public RacerCollisionMode racerCollisions;
        RacePreferences preferences;
        /// <summary>Setting it restores the variant and time trial laps last used on that track.</summary>
        public TrackDefinition track
        {
            get => pickedTrack;
            set
            {
                if (value != pickedTrack) RestoreTrack(value);
            }
        }
        TrackDefinition pickedTrack;
        /// <summary>Key of the picked variant. Empty is the track's default. Championships pick theirs per race.</summary>
        public string variantKey = "";
        /// <summary>1 races a single lap and 0 the track's own count.</summary>
        public int timeTrialLaps;
        /// <summary>
        /// The track was picked before the driver, so the track page is skipped. Cleared when the player backs out of the
        /// driver page.
        /// </summary>
        public bool trackFixed;
        /// <summary>Time trials race against the personal best.</summary>
        public bool raceOwnBest = true;
        /// <summary>
        /// Other ghosts to race in a time trial, in pick order. They only race on the class, variant and laps they were
        /// driven with.
        /// </summary>
        public readonly List<string> ghostIds = new();
        /// <summary>
        /// Makes the card pages list the lobby's content and send the choice to the lobby. The offline modes clear it.
        /// </summary>
        public LobbyPick lobbyPick;

        public void RestoreDriver(UserSettings settings, ContentRegistry content)
        {
            character = content.Get<CharacterDefinition>(settings.lastCharacterId);
            if (character == null)
            {
                var all = content.All<CharacterDefinition>();
                character = all.Count > 0 ? all[0] : null;
            }
            kart = content.ResolveKart(settings.lastKartId, character);
        }

        void RestoreTrack(TrackDefinition value)
        {
            pickedTrack = value;
            var choice = value != null ? preferences?.ChoiceFor(value.Id) : null;
            variantKey = choice?.variant ?? "";
            timeTrialLaps = choice?.singleLap == true ? 1 : 0;
        }

        public void SelectMode(GameMode next, UserSettings settings, ContentRegistry content)
        {
            mode = next;
            lobbyPick = LobbyPick.None;
            trackFixed = false;
            gameFilter = null;
            raceOwnBest = true;
            ghostIds.Clear();
            RestoreDriver(settings, content);
            preferences = settings.RaceFor(mode);
            difficulty = preferences.difficulty;
            slipstream = mode != GameMode.TimeTrial && preferences.slipstream;
            racerCollisions = preferences.racerCollisions;
            championshipOpponents = mode == GameMode.Championship ? preferences.opponents : -1;
            var minimum = mode is GameMode.Battle or GameMode.LastManStanding ? 1 : 0;
            opponents = mode == GameMode.Championship ? GameSession.DefaultOpponents : Math.Max(minimum, preferences.opponents);
            useTrackLaps = mode != GameMode.SingleRace || preferences.laps <= 0;
            laps = useTrackLaps ? 3 : Math.Min(preferences.laps, CustomRaceSetup.MaxLaps);
            RestoreTrack(content.Get<TrackDefinition>(preferences.trackId));
        }

        public void RememberRace(UserSettings settings)
        {
            preferences = settings.RaceFor(mode);
            preferences.difficulty = settings.lastDifficulty = difficulty;
            preferences.slipstream = mode != GameMode.TimeTrial && slipstream;
            preferences.racerCollisions = racerCollisions;
            preferences.opponents = mode == GameMode.Championship ? championshipOpponents : opponents;
            if (mode == GameMode.SingleRace) preferences.laps = useTrackLaps ? 0 : laps;
            if (mode != GameMode.Championship && track != null)
                preferences.RememberTrack(track.Id, variantKey, mode == GameMode.TimeTrial && timeTrialLaps == 1);
        }

        public string ModeName => mode switch
        {
            GameMode.Championship => "Championship",
            GameMode.TimeTrial => "Time Trial",
            GameMode.Battle => "Battle",
            GameMode.LastManStanding => "Last Man Standing",
            _ => "Single Race",
        };

        public static int MaxOpponents => Math.Max(0, GameRoot.Instance.Config.maxRacers - 1);

        /// <summary>One opponent for every loaded driver except the player's, up to <see cref="MaxOpponents"/>.</summary>
        public int DefaultChampionshipOpponents =>
            Math.Min(MaxOpponents, GameRoot.Instance.Content.All<CharacterDefinition>().Count(c => c != character));

        public int ChampionshipOpponents => championshipOpponents >= 0 ? Math.Min(championshipOpponents, MaxOpponents) : DefaultChampionshipOpponents;

        /// <summary>Falls back to the track's default when it does not have the picked variant.</summary>
        public TrackVariant VariantOf(TrackDefinition t)
        {
            var set = TrackVariants.Of(t);
            return set?.ForMode(set.Resolve(variantKey) ?? set.Default, mode == GameMode.Battle);
        }

        public int TimeTrialLapsOn(TrackDefinition t) => timeTrialLaps == 1 ? 1 : t.defaultLaps;

        /// <summary>
        /// <paramref name="setups"/> are the races of a custom championship in the order of the tracks. Their random options
        /// are rolled here.
        /// </summary>
        public GameSession BuildSession(IEnumerable<TrackDefinition> tracks, int opponentCount, IReadOnlyList<CustomRaceSetup> setups = null)
        {
            var list = tracks.ToList();
            var session = new GameSession
            {
                mode = mode,
                difficulty = difficulty,
                laps = Math.Clamp(laps, 1, CustomRaceSetup.MaxLaps),
                lapsFromTrack = useTrackLaps || mode != GameMode.SingleRace,
                slipstream = mode != GameMode.TimeTrial && slipstream,
                racerCollisions = racerCollisions,
            };
            session.trackIds.AddRange(list.Select(t => t.Id));
            if (mode != GameMode.TimeTrial) ApplyItemOdds(session);
            if (mode is GameMode.SingleRace or GameMode.Battle or GameMode.LastManStanding)
                session.variants.AddRange(list.Select(t => VariantOf(t)?.Key ?? ""));
            else if (mode == GameMode.Championship && setups != null) RollCustomChampionship(session, list, setups);
            session.racers.Add(PlayerSetup());
            AddOpponents(session, opponentCount);
            session.ResetStandings();
            return session;
        }

        /// <summary>Races the cup's tracks in order with the variants and laps the cup sets.</summary>
        public GameSession BuildCupSession(CupDefinition cup, int opponentCount)
        {
            var tracks = new List<TrackDefinition>(cup.tracks.Count);
            var keys = new List<string>(cup.tracks.Count);
            for (var i = 0; i < cup.tracks.Count; i++)
            {
                if (cup.tracks[i] == null) continue;
                tracks.Add(cup.tracks[i]);
                keys.Add(cup.VariantAt(i)?.Key ?? "");
            }
            var session = BuildSession(tracks, opponentCount);
            session.variants.AddRange(keys);
            session.cupId = cup.Id;
            if (cup.lapsOverride > 0)
            {
                session.lapsFromTrack = false;
                session.laps = cup.lapsOverride;
            }
            return session;
        }

        static void RollCustomChampionship(GameSession session, List<TrackDefinition> tracks, IReadOnlyList<CustomRaceSetup> setups)
        {
            var rng = new System.Random();
            for (var i = 0; i < tracks.Count; i++)
            {
                var setup = i < setups.Count ? setups[i] : null;
                var variant = setup != null ? setup.Roll(tracks[i], rng) : TrackVariants.Of(tracks[i])?.Random(rng);
                variant = variant?.Set.ForMode(variant, false);
                session.variants.Add(variant?.Key ?? "");
                session.raceLaps.Add(setup != null ? Math.Clamp(setup.laps, 0, CustomRaceSetup.MaxLaps) : 0);
            }
        }

        /// <summary>Builds a time trial against the ghosts picked on the track's records page.</summary>
        public GameSession BuildTimeTrialSession(TrackDefinition track)
        {
            var session = BuildSession(new[] { track }, 0);
            session.powerupsEnabled = false;
            session.variants.Add(VariantOf(track)?.Key ?? "");
            var laps = TimeTrialLapsOn(track);
            session.lapsFromTrack = laps == track.defaultLaps;
            session.laps = laps;
            session.raceOwnBest = raceOwnBest;
            session.ghostIds.AddRange(ghostIds);
            return session;
        }

        static void ApplyItemOdds(GameSession session)
        {
            var root = GameRoot.Instance;
            var own = ItemOdds.PlayerOdds(root.Content, root.Settings, session.powerupOdds);
            session.powerupsEnabled = ItemOdds.AnyEnabled(root.Content, session.powerupOdds, session.mode == GameMode.Battle);
            if (!own) session.powerupOdds.Clear();
        }

        RacerSetup PlayerSetup() => new()
        {
            characterId = character.Id,
            kartId = KartId(kart != null ? kart : GameRoot.Instance.Content.DefaultKart(character)),
            isHuman = true,
            playerIndex = 0,
            displayName = character.DisplayName,
            cosmetics = Cosmetics.CosmeticWardrobe.WornChoices(GameRoot.Instance.Settings, GameRoot.Instance.Content),
        };

        void AddOpponents(GameSession session, int count)
        {
            var root = GameRoot.Instance;
            var content = root.Content;
            var drivers = content.All<CharacterDefinition>().Where(c => c != character).ToList();
            if (drivers.Count == 0) drivers.AddRange(content.All<CharacterDefinition>());
            var karts = AiRoster.Karts(content);
            var round = new List<CharacterDefinition>(drivers.Count);
            var outfits = (preferences?.aiCosmetics ?? root.Settings.aiCosmetics) ? new System.Random(UnityEngine.Random.Range(int.MinValue, int.MaxValue)) : null;
            for (var i = 0; i < count && drivers.Count > 0; i++)
            {
                if (i % drivers.Count == 0)
                {
                    round.Clear();
                    round.AddRange(drivers.OrderBy(_ => UnityEngine.Random.value));
                }
                var c = round[i % drivers.Count];
                session.racers.Add(new RacerSetup
                {
                    characterId = c.Id,
                    kartId = KartId(AiRoster.KartFor(content, c, karts)),
                    isHuman = false,
                    displayName = c.DisplayName,
                    cosmetics = outfits != null ? Cosmetics.CosmeticWardrobe.RandomOutfit(content, outfits) : new List<Cosmetics.CosmeticChoice>(),
                });
            }
        }

        static string KartId(KartDefinition k) => k != null ? k.Id : null;
    }
}
