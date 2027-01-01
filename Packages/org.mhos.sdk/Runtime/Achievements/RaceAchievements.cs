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
    /// <summary>Records the achievement stats of the local players during a race.</summary>
    sealed partial class RaceAchievements : MonoBehaviour
    {
        const float MaxStepMetres = 4f;
        const float FastRaceSeconds = 120f;
        const float PhotoFinishSeconds = 0.25f;
        const int MinRacersForTop3 = 4;
        const int MinRacersForWin = 2;
        const int MinRacersForLast = 4;

        [AutoStaticsCleanup] static RaceAchievements current;
        [AutoStaticsCleanup] static GameSession cupSession;
        [AutoStaticsCleanup] static readonly List<bool> cupWins = new();

        RaceManager race;
        readonly Dictionary<Kart, Vector3> lastPosition = new();
        double metres;
        long topSpeed;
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
            if (session.mode == GameMode.LastManStanding)
            {
                if (best.position != 1 || racers < MinRacersForWin) return;
                AchievementStats.Add(AchievementStats.RacesWon);
                AchievementStats.Add(AchievementStats.LastManStandingWon);
                return;
            }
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

        bool IsPhotoFinish(RaceResult winner)
        {
            foreach (var r in race.Results)
                if (r.position == 2) return Completed(r) && r.lapsDown == 0 && r.time >= winner.time && r.time - winner.time < PhotoFinishSeconds;
            return false;
        }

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
