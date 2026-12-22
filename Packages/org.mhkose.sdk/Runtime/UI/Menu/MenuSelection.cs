using System;
using System.Collections.Generic;
using System.Linq;
using MHK.Core;
using MHK.Modding;
using MHK.Powerups;
using MHK.Race;

namespace MHK.UI
{
    /// <summary>What the card pages pick for the online lobby (<see cref="LobbyScreen"/>), None in the offline modes.</summary>
    public enum LobbyPick
    {
        None,
        /// <summary>Driver, then kart: the player's loadout (lobby content only).</summary>
        Loadout,
        /// <summary>A track or arena of the lobby (or Random) for the running vote.</summary>
        Vote,
        /// <summary>The room owner's track for the next race, or between sets of an owner-pick race room a cup (the Cup page) as the next set.</summary>
        OwnerPick,
        /// <summary>A track (or Random) for a race against AI while the player is alone in the lobby.</summary>
        Solo,
    }

    /// <summary>The player's choices while walking through the menu, and the race session built from them.</summary>
    public sealed class MenuSelection
    {
        /// <summary>Engine class time trials start in while no personal best picks one (the hub, a track's page): 150cc.</summary>
        public const Difficulty TimeTrialClass = Difficulty.Hard;

        public GameMode mode;
        public CharacterDefinition character;
        public KartDefinition kart;
        /// <summary>Source-game filter of the card browsers (null = all).</summary>
        public string gameFilter;
        public Difficulty difficulty = Difficulty.Medium;
        /// <summary>Computer opponents of a single race, battle or Last Man Standing.</summary>
        public int opponents = GameSession.DefaultOpponents;
        /// <summary>Computer opponents of a championship, below 0 = <see cref="DefaultChampionshipOpponents"/>.</summary>
        public int championshipOpponents = -1;
        public int laps = 3;
        public bool useTrackLaps = true;
        public bool slipstream;
        public RacerCollisionMode racerCollisions;
        RacePreferences preferences;
        /// <summary>Picking another track restores that track's variant and time trial laps in this mode.</summary>
        public TrackDefinition track
        {
            get => pickedTrack;
            set
            {
                if (value != pickedTrack) RestoreTrack(value);
            }
        }
        TrackDefinition pickedTrack;
        /// <summary>
        /// Single race, battle and time trial: key of the picked variant of <see cref="track"/>
        /// (<see cref="TrackVariant.Key"/>, "" = the track's default). Championships pick theirs per race (<see cref="BuildSession"/>).
        /// </summary>
        public string variantKey = "";
        /// <summary>Time trial: laps to race, 1 for a single lap, 0 for the track's default (<see cref="TrackDefinition.defaultLaps"/>).</summary>
        public int timeTrialLaps;
        /// <summary>
        /// <see cref="track"/> was chosen before the driver (a time trial from the track's records page): the kart page goes
        /// straight on to what follows the track choice. Cleared when the player backs out of the driver page.
        /// </summary>
        public bool trackFixed;
        /// <summary>Time trial: race the personal best of the track and class (picked on the records page, or nothing picked).</summary>
        public bool raceOwnBest = true;
        /// <summary>
        /// Time trial: the other ghosts picked on the records page (stored or downloaded), in pick order. They race only
        /// when the race settings keep the engine class, variant and laps they were driven with.
        /// </summary>
        public readonly List<string> ghostIds = new();
        /// <summary>
        /// The card pages work for the online lobby: they list the lobby's content only and hand the choice to the lobby
        /// instead of starting a race. Set by the lobby screen, cleared by the offline modes.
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

        /// <summary>Computer opponents a local race has at most (<see cref="GameConfig.maxRacers"/> minus the player).</summary>
        public static int MaxOpponents => Math.Max(0, GameRoot.Instance.Config.maxRacers - 1);

        /// <summary>Championship opponents until the player sets a number: every loaded driver but the player's, at most <see cref="MaxOpponents"/>.</summary>
        public int DefaultChampionshipOpponents =>
            Math.Min(MaxOpponents, GameRoot.Instance.Content.All<CharacterDefinition>().Count(c => c != character));

        /// <summary>The championship's opponents: the player's number, else <see cref="DefaultChampionshipOpponents"/>.</summary>
        public int ChampionshipOpponents => championshipOpponents >= 0 ? Math.Min(championshipOpponents, MaxOpponents) : DefaultChampionshipOpponents;

        /// <summary>
        /// The picked variant of <paramref name="t"/>: <see cref="variantKey"/> when the track offers it, else its default,
        /// with the course the mode needs (<see cref="TrackVariantSet.ForMode"/>).
        /// </summary>
        public TrackVariant VariantOf(TrackDefinition t)
        {
            var set = TrackVariants.Of(t);
            return set?.ForMode(set.Resolve(variantKey) ?? set.Default, mode == GameMode.Battle);
        }

        /// <summary>Laps of a time trial on <paramref name="t"/>: 1 when <see cref="timeTrialLaps"/> asks for a single lap, else the track's default.</summary>
        public int TimeTrialLapsOn(TrackDefinition t) => timeTrialLaps == 1 ? 1 : t.defaultLaps;

        /// <summary>
        /// Session for <paramref name="tracks"/>: the player plus <paramref name="opponentCount"/> computer drivers. All races
        /// except time trials respect the player's item switches (<see cref="ItemOdds.PlayerOdds"/>). A custom championship (<paramref name="setups"/>, same order as the tracks) races each
        /// track with its fixed options and laps (<see cref="CustomRaceSetup"/>, a missing setup = all random), the random
        /// ones rolled now with one generator for the whole championship. Cups use <see cref="BuildCupSession"/>.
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

        /// <summary>
        /// Championship session of <paramref name="cup"/>: its tracks in order, each in the variant the cup sets for it
        /// (<see cref="CupDefinition.VariantAt"/>, the track's default unless the cup says otherwise), with the cup's laps.
        /// </summary>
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

        // Each race's variant and laps, the random options rolled with one generator for the whole championship.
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

        /// <summary>
        /// A time trial on <paramref name="track"/> (the picked variant and laps, <see cref="TimeTrialLapsOn"/>) against the
        /// ghosts picked on its records page.
        /// </summary>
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

        // Freeze the selection for the entire cup. Leave the default pool implicit.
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

        // Random drivers of every loaded pack, each once per round of a new random order (the player's driver only when
        // there is no other), on random karts of every pack: core games and mods mix on every track. Drivers that race
        // without a kart keep racing without one.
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
