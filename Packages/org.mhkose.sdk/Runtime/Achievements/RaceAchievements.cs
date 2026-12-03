using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Input;
using MHK.Karts;
using MHK.Modding;
using MHK.Online;
using MHK.Powerups;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Achievements
{
    /// <summary>
    /// Records the achievement stats of one race for the local players (<see cref="AchievementStats"/>): the metres they
    /// drive, their top speed and the metres they fly under powerup effects, the hits their powerup uses deal and the hits they
    /// take, their own planted hazards they run into, and at the results their places, wins, times, tracks and
    /// championships. Added by <see cref="RaceManager"/> to every race but menu background races and replays.
    /// </summary>
    sealed partial class RaceAchievements : MonoBehaviour
    {
        // A kart that moved further in one physics step was put back on the track (respawn), it did not drive there.
        const float MaxStepMetres = 4f;
        const float FastRaceSeconds = 120f;
        // Lead (s) over the second that makes a win a photo finish.
        const float PhotoFinishSeconds = 0.25f;
        // Racers needed for a top-3 place, for a win and for a last place to count.
        const int MinRacersForTop3 = 4;
        const int MinRacersForWin = 2;
        const int MinRacersForLast = 4;

        [AutoStaticsCleanup] static RaceAchievements current;
        // The championship whose race wins are followed, and per race whether a local player won it (a restarted race
        // overwrites its entry).
        [AutoStaticsCleanup] static GameSession cupSession;
        [AutoStaticsCleanup] static readonly List<bool> cupWins = new();

        RaceManager race;
        readonly Dictionary<Kart, Vector3> lastPosition = new();
        // Metres driven and not recorded yet.
        double metres;
        // Fastest speed (km/h) recorded this race, so the stat is only written when it is beaten.
        long topSpeed;
        // Horizontal metres flown with each powerup effect active and not recorded yet.
        readonly Dictionary<StatusEffectDefinition, Flight> flights = new();

        sealed class Flight
        {
            public double metres;
        }

        internal void Begin(RaceManager raceManager)
        {
            race = raceManager;
            race.ResultsReady += OnResults;
            current = this;
        }

        void OnDestroy()
        {
            if (current == this) current = null;
            if (race != null) race.ResultsReady -= OnResults;
            RecordDistance();
            RecordFlights();
        }

        static bool IsLocalPlayer(Kart k) => k != null && k.IsHuman && !k.IsRemote;

        // The player drives (not the computer after the line, an autopilot or a benchmark).
        static bool Drives(Kart k) => k.Driver is PlayerKartDriver && !k.IsRemote && !k.Progress.Finished && !k.Eliminated;

        void FixedUpdate()
        {
            if (race.Phase != RacePhase.Racing)
            {
                lastPosition.Clear();
                return;
            }
            var karts = race.Karts;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (!Drives(k))
                {
                    lastPosition.Remove(k);
                    continue;
                }
                var p = k.Physics.Body.position;
                var step = Vector3.zero;
                if (lastPosition.TryGetValue(k, out var before))
                {
                    step = p - before;
                    if (step.magnitude <= MaxStepMetres) metres += step.magnitude;
                    else step = Vector3.zero;
                }
                lastPosition[k] = p;
                RecordSpeed(k.Physics);
                Fly(k, step);
            }
        }

        void RecordSpeed(KartPhysics physics)
        {
            if (!physics.IsGrounded) return;
            var kmh = (long)physics.SpeedKmh;
            if (kmh <= topSpeed) return;
            topSpeed = kmh;
            AchievementStats.Max(AchievementStats.TopSpeedKmh, kmh);
        }

        // In the air the horizontal step counts for every effect a powerup put on the kart. Whole metres are recorded on
        // the ground.
        void Fly(Kart k, Vector3 step)
        {
            if (k.Physics.IsGrounded)
            {
                RecordFlights();
                return;
            }
            var horizontal = new Vector2(step.x, step.z).magnitude;
            if (horizontal <= 0f) return;
            var active = k.Effects.Active;
            for (var e = 0; e < active.Count; e++)
            {
                var effect = active[e];
                if (effect.Usage == 0 || effect.Definition.hostile) continue;
                if (!flights.TryGetValue(effect.Definition, out var flight)) flights[effect.Definition] = flight = new Flight();
                flight.metres += horizontal;
            }
        }

        void RecordFlights()
        {
            foreach (var (effect, flight) in flights)
            {
                var whole = Math.Floor(flight.metres);
                if (whole < 1.0) continue;
                flight.metres -= whole;
                AchievementStats.Add(AchievementStats.FlightMetres(effect.Id), (long)whole);
            }
        }

        void RecordDistance()
        {
            var whole = Math.Floor(metres);
            if (whole < 1.0) return;
            metres -= whole;
            AchievementStats.Add(AchievementStats.DistanceMetres, (long)whole);
        }

        void OnResults()
        {
            RecordDistance();
            var session = race.Session;
            RaceResult best = null;
            foreach (var r in race.Results)
                if (r.isHuman && Completed(r) && (best == null || r.position < best.position)) best = r;
            var racers = race.Results.Count;
            if (session.mode == GameMode.Championship && !session.online) FollowChampionship(session, best != null && best.position == 1 && racers >= MinRacersForWin);
            if (best == null) return;
            AchievementStats.Collect(AchievementStats.TracksFinished, race.Track.Id);
            if (session.mode == GameMode.Battle)
            {
                if (best.position == 1 && racers >= MinRacersForWin) AchievementStats.Add(AchievementStats.BattlesWon);
                return;
            }
            // Last Man Standing: the last one in won the race; places behind are knockouts, not finishes.
            if (session.mode == GameMode.LastManStanding)
            {
                if (best.position != 1 || racers < MinRacersForWin) return;
                AchievementStats.Add(AchievementStats.RacesWon);
                AchievementStats.Add(AchievementStats.LastManStandingWon);
                return;
            }
            // A fast race needs the track's full lap count: a single-lap time trial or a shortened race does not count.
            if (best.time > 0f && best.time < FastRaceSeconds && race.Laps >= race.Track.defaultLaps)
                AchievementStats.Add(AchievementStats.RacesUnder2Min);
            if (session.mode == GameMode.TimeTrial) return;
            AchievementStats.Add(AchievementStats.RacesFinished);
            if (best.position <= 3 && racers >= MinRacersForTop3) AchievementStats.Add(AchievementStats.RacesTop3);
            RecordLastPlace(racers);
            if (best.position != 1 || racers < MinRacersForWin) return;
            AchievementStats.Add(AchievementStats.RacesWon);
            if (session.online && race.Online != null && !race.Online.Solo) AchievementStats.Add(AchievementStats.OnlineRacesWon);
            if (PowerupRoller.ItemsEnabled && LocalKartOf(best) is { } winner && !armed.Contains(winner)) AchievementStats.Add(AchievementStats.RacesWonUnarmed);
            if (IsPhotoFinish(best)) AchievementStats.Add(AchievementStats.PhotoFinishes);
        }

        // Offline every local player finished when the results come; online the server's outcome says.
        static bool Completed(RaceResult r) => r.outcome == null ? r.time > 0f : r.outcome == RaceOutcome.Finished;

        void RecordLastPlace(int racers)
        {
            if (racers < MinRacersForLast) return;
            foreach (var r in race.Results)
                if (r.isHuman && Completed(r) && r.position == racers)
                {
                    AchievementStats.Add(AchievementStats.RacesLast);
                    return;
                }
        }

        // The second crossed the line on the winner's lap less than PhotoFinishSeconds later.
        bool IsPhotoFinish(RaceResult winner)
        {
            foreach (var r in race.Results)
                if (r.position == 2) return Completed(r) && r.lapsDown == 0 && r.time >= winner.time && r.time - winner.time < PhotoFinishSeconds;
            return false;
        }

        // The kart of a local player's result. Offline its racer finds it, online the result has none and the one local player has it.
        Kart LocalKartOf(RaceResult result)
        {
            Kart only = null;
            var locals = 0;
            foreach (var k in race.Karts)
            {
                if (!IsLocalPlayer(k)) continue;
                if (result.racer != null && k.Setup == result.racer) return k;
                only = k;
                locals++;
            }
            return result.racer == null && locals == 1 ? only : null;
        }

        static void FollowChampionship(GameSession session, bool won)
        {
            if (cupSession != session || session.raceIndex == 0)
            {
                cupSession = session;
                cupWins.Clear();
            }
            while (cupWins.Count <= session.raceIndex) cupWins.Add(false);
            cupWins[session.raceIndex] = won;
            if (session.HasNextRace || string.IsNullOrEmpty(session.cupId) || cupWins.Count != session.trackIds.Count || !cupWins.TrueForAll(w => w)) return;
            AchievementStats.Add(AchievementStats.PerfectChampionships);
            AchievementStats.Collect(AchievementStats.PerfectCups, session.cupId);
        }
    }
}
