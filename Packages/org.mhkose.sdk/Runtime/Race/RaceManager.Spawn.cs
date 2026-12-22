using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MHK.Core;
using MHK.Input;
using MHK.Karts;
using MHK.Modding;
using UnityEngine;

namespace MHK.Race
{
    public partial class RaceManager
    {
        // One kart per frame: a first race loads their models, so there is no single long frame.
        IEnumerator SpawnKarts()
        {
            var cfg = GameRoot.Instance.Config;
            var order = IsOnline ? Session.racers : StartOrder(cfg);
            var count = order.Count;
            var spawned = new List<Kart>(count);
            Kart player = null;
            for (var i = 0; i < count; i++)
            {
                if (i > 0) yield return null;
                // The online race ended meanwhile (Start leaves), or this racer left while the race loaded.
                if (IsOnline && (Online == null || (!order[i].isHuman && Online.HasLeft(order[i].onlineSlot)))) continue;
                var kart = SpawnKart(i, order[i], cfg);
                if (order[i].isHuman && player == null) player = kart;
                spawned.Add(kart);
                LoadProgress = TrackLoadShare + (KartsLoadedProgress - TrackLoadShare) * (i + 1) / count;
            }
            karts.AddRange(spawned);
            KartPhysics.ConfigureRacerCollisions(karts, Session.racerCollisions);
            LocalPlayer = player != null ? player : karts.Count > 0 ? karts[0] : null;
            if (Session.IsReplay) AttachReplayViewer();
            FocusCameraOnPlayer();
            UpdateRanking();
        }

        // At most maxRacers karts race. Every human races and computer drivers fill the remaining slots. In the first race
        // of a session humans start at the back of the grid like in the original games. Every later race starts in the
        // order of the race before, its winner in front, and a racer that did not race it behind those that did.
        List<RacerSetup> StartOrder(GameConfig cfg)
        {
            var humans = Session.racers.Where(r => r.isHuman).Take(cfg.maxRacers).ToList();
            var field = Session.racers.Where(r => !r.isHuman).Take(cfg.maxRacers - humans.Count).Concat(humans).ToList();
            if (!field.Any(r => r.lastPosition > 0)) return field;
            return field.OrderBy(r => r.lastPosition > 0 ? r.lastPosition : int.MaxValue).ToList();
        }

        Kart SpawnKart(int slot, RacerSetup setup, GameConfig cfg)
        {
            // Other humans are stand-ins. AI karts get their driver everywhere: they run on the AI host and follow its
            // states elsewhere (OnlineRace.Register), keeping the driver for when this client takes over.
            if (Online != null && setup.onlineSlot >= 0 && !setup.isHuman && !Online.IsAi(setup.onlineSlot)) return SpawnRemote(slot, setup, cfg);
            var content = GameRoot.Instance.Content;
            var character = content.Get<CharacterDefinition>(setup.characterId);
            var kartDef = content.ResolveKart(setup.kartId, character);
            var kart = Spawn(slot, setup, character, kartDef, cfg);
            kart.Driver = setup.isHuman ? CreatePlayerDriver(Mathf.Max(0, setup.playerIndex)) : CreateAiDriver(slot);
            if (Online != null && setup.onlineSlot >= 0)
            {
                // The player's keys still pause; the computer drives (and uses items).
                if (setup.isHuman && OnlineAutopilot)
                {
                    kart.Driver = CreateAiDriver(slot);
                    Debug.Log("[Race] -autopilot: the computer drives the local kart in this online race.");
                }
                Online.Register(setup.onlineSlot, kart);
            }
            return kart;
        }

        // A kart on grid position <paramref name="slot"/>, placed, its progress started, parked until GO; no driver yet.
        Kart Spawn(int slot, RacerSetup setup, CharacterDefinition character, KartDefinition kartDef, GameConfig cfg)
        {
            var profile = kartDef != null && kartDef.physics != null ? kartDef.physics : cfg.defaultPhysics;
            // Arena slots are battle spawns spread over the floor, races there start on a grid behind the finish line.
            var pose = Track != null && Track.HostsBattles && !IsBattle ? TrackRuntime.GetRaceGridPose(slot) : TrackRuntime.GetGridPose(slot);
            var kart = Instantiate(cfg.kartRootPrefab, pose.position, pose.rotation, kartsRoot).GetComponent<Kart>();
            kart.Initialize(slot, setup, character, kartDef, profile);
            // Night variants start every kart with its headlights on; computer drivers never switch them.
            kart.SetHeadlights(Variant != null && Variant.Headlights);
            kart.Physics.ClassFactor = Difficulty.engineClassFactor;
            if (TrackRuntime.FindGridGround(pose.position, out var ground))
                kart.Physics.PlaceOnGround(ground.point, ground.normal, pose.forward);
            else kart.Physics.Teleport(pose.position, pose.rotation);
            kart.Progress.Begin(TrackRuntime, Laps);
            kart.Progress.FinishedRace += OnRacerFinished;
            kart.ControlsEnabled = false;
            return kart;
        }

        PlayerKartDriver CreatePlayerDriver(int playerIndex)
        {
            var driver = new PlayerKartDriver(controls, playerIndex, Variant.Mirror);
            humanDrivers.Add(driver);
            return driver;
        }

        // No kart: the viewer still pauses and cycles the camera with the player's keys.
        void AttachReplayViewer()
        {
            var viewer = CreatePlayerDriver(0);
            if (chaseCamera != null) chaseCamera.Viewer = viewer;
        }

        void FocusCameraOnPlayer()
        {
            if (chaseCamera == null) return;
            chaseCamera.Target = LocalPlayer;
            chaseCamera.SnapToTarget();
        }
    }
}
