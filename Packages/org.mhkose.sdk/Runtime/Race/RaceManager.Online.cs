using System;
using System.Collections;
using MHK.Cameras;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Online;
using UnityEngine;

namespace MHK.Race
{
    public partial class RaceManager
    {
        /// <summary>Null offline and after the online race has ended.</summary>
        public OnlineRace Online { get; private set; }
        /// <summary>Stays true after the online race has ended, for example on the results screen.</summary>
        public bool IsOnline => Session != null && Session.online;
        /// <summary>For testing. The computer drives the local kart in online races. Set with <c>-autopilot</c> on the command line.</summary>
        public static bool OnlineAutopilot { get; set; } = CommandLine.Has("-autopilot");

        /// <summary>This game has loaded and waits for the server to set the start time.</summary>
        public bool WaitingForPlayers => Online != null && Phase == RacePhase.Intro && !Online.HasGo;

        bool abandoned;
        IKartDriver pausedDriver;

        /// <summary>Lets the kart roll on without input while the online pause menu is open.</summary>
        sealed class IdleDriver : IKartDriver
        {
            public static readonly IdleDriver Instance = new();

            public void UpdateInput(Kart kart, ref KartInput input) => input = default;
        }

        void HoldLocalInput(bool paused)
        {
            var kart = LocalPlayer;
            if (kart == null) return;
            if (paused && kart.Driver is Input.PlayerKartDriver)
            {
                pausedDriver = kart.Driver;
                kart.Driver = IdleDriver.Instance;
            }
            else if (!paused && pausedDriver != null)
            {
                if (kart.Driver == IdleDriver.Instance) kart.Driver = pausedDriver;
                pausedDriver = null;
            }
        }

        bool BindOnline()
        {
            if (Session == null || !Session.online) return true;
            Online = OnlineRace.Current;
            return Online != null;
        }

        Kart SpawnRemote(int gridIndex, RacerSetup setup, GameConfig cfg)
        {
            Validation.UnknownContentGuard.Resolve(setup.onlineSlot, setup.characterId, setup.kartId, out var character, out var kartDef);
            var kart = Spawn(gridIndex, setup, character, kartDef, cfg);
            kart.Driver = null;
            RemoteKart.Attach(kart, setup.onlineSlot, Online);
            Online.Register(setup.onlineSlot, kart);
            return kart;
        }

        void AttachOnline()
        {
            if (Online == null) return;
            gameObject.AddComponent<UI.OnlineNotices>();
            var loaded = new RaceLoaded
            {
                trackId = Track.Id.ToLowerInvariant(),
                trackVersion = Variant.ContentVersion,
                variant = Variant.Key,
                laps = IsBattle ? 0 : Mathf.Clamp(Laps, 1, RaceProtocol.MaxLaps),
                effects = OnlineRace.EffectTable(GameRoot.Instance.Content, OnlineLobby.Current != null ? OnlineLobby.Current.settings.packs : null),
            };
            if (!IsBattle && Variant.Key != Online.Setup.variant)
                for (var i = 0; i < Variant.Set.Modifiers.Count; i++)
                    if (Variant.Set.Modifiers[i].IsCourse) loaded.course = Variant.OptionOf(i).Id.ToLowerInvariant();
            Powerups.OnlineItems.Begin(Online);
            Powerups.NetItemContent.Fill(loaded, this);
            Online.SendLoaded(loaded);
        }

        /// <summary>
        /// Runs the countdown on the server's clock. It waits until that clock is synchronised, so the start never depends on
        /// the local one.
        /// </summary>
        IEnumerator RunOnlineStart()
        {
            Phase = RacePhase.Intro;
            var cfg = GameRoot.Instance.Config;
            var countdown = cfg.countdownSeconds;
            var orbit = chaseCamera != null;
            if (orbit) chaseCamera.CurrentMode = ChaseCamera.Mode.Orbit;
            SecondsToGo = IntroSeconds + countdown;
            while (!Online.HasGo || !Online.ClockReady || Online.SecondsToGo > countdown)
            {
                if (Phase != RacePhase.Intro) yield break;
                if (Online.HasGo) SecondsToGo = (float)Online.SecondsToGo;
                yield return null;
            }
            if (orbit)
            {
                chaseCamera.CurrentMode = ChaseCamera.Mode.Chase;
                chaseCamera.SnapToTarget();
            }
            Phase = RacePhase.Countdown;
            powerStart.Clear();
            var difficulty = Difficulty;
            var lastTick = int.MaxValue;
            while (Phase == RacePhase.Countdown)
            {
                var left = (float)Math.Max(0.0, Online.SecondsToGo);
                SecondsToGo = left;
                var tick = Mathf.FloorToInt(left + 1f);
                if (tick != lastTick && tick > 0 && tick <= MaxCountdownTick)
                {
                    lastTick = tick;
                    CountdownTick?.Invoke(tick);
                }
                powerStart.Sample(karts, left, cfg, difficulty);
                yield return null;
            }
        }

        void StepOnlineStart()
        {
            if (Online == null || Phase != RacePhase.Countdown || !Online.HasGo || !Online.ClockReady || Online.SecondsToGo > 0.0) return;
            CountdownTick?.Invoke(0);
            StartRacing();
            Online.OnGo();
        }

        /// <summary>Ticks by which the race may be off the server clock before it is corrected.</summary>
        const int OnlineClockToleranceTicks = 4;
        const float OnlineClockCheckSeconds = 0.5f;
        float nextOnlineClockCheck;

        void CorrectOnlineClock()
        {
            if (Online == null || !ClockRunning || !Online.ClockSynced || Time.fixedTime < nextOnlineClockCheck) return;
            nextOnlineClockCheck = Time.fixedTime + OnlineClockCheckSeconds;
            var sinceGoMs = Online.ServerMsAtGameTime(Time.fixedTimeAsDouble) - Online.GoServerMs;
            var expected = (int)Math.Floor(sinceGoMs * RaceProtocol.TickRate / 1000.0) + 1;
            var error = Math.Max(1, expected) - RaceTicks;
            if (Math.Abs(error) < OnlineClockToleranceTicks) return;
            Debug.Log($"[Race] Race ticks {RaceTicks} corrected by {error} to the server clock.");
            RaceTicks += error;
            foreach (var k in karts) k.Progress.ShiftClock(error);
        }

        /// <summary>Leaves the race and the lobby and goes to the main menu. Does nothing offline.</summary>
        public void LeaveOnline()
        {
            if (!IsOnline) return;
            SetPaused(false);
            if (Online != null) Online.End();
            _ = OnlineLobby.Leave();
            SceneFlow.GoToMenu();
        }

        void ReturnToLobby()
        {
            if (SceneFlow.Busy) return;
            if (Online != null) Online.End();
            if (OnlineRace.Current != null) return;
            OnlineLobby.ReturnToLobby();
        }
    }
}
