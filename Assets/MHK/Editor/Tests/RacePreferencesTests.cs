using System.Collections.Generic;
using MHK.Core;
using MHK.Cosmetics;
using MHK.Ghosts;
using MHK.Modding;
using MHK.Online;
using MHK.UI;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class RacePreferencesTests
    {
        readonly List<Object> assets = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var asset in assets) Object.DestroyImmediate(asset);
            assets.Clear();
        }

        [TestCase(6)]
        [TestCase(0)]
        public void SelectMode_ChampionshipKeepsExplicitOpponentCountAcrossOtherModesAndRestart(int count)
        {
            var settings = new UserSettings();
            var content = new ContentRegistry();
            var selection = new MenuSelection();
            selection.SelectMode(GameMode.Championship, settings, content);
            selection.championshipOpponents = count;
            selection.difficulty = Difficulty.VeryHard;
            selection.slipstream = false;
            selection.RememberRace(settings);
            selection.SelectMode(GameMode.Battle, settings, content);
            selection.opponents = 9;
            selection.difficulty = Difficulty.Easy;
            selection.slipstream = true;
            selection.RememberRace(settings);
            settings = Restart(settings);
            selection = new MenuSelection();

            selection.SelectMode(GameMode.Championship, settings, content);

            Assert.AreEqual(count, selection.championshipOpponents);
            Assert.AreEqual(Difficulty.VeryHard, selection.difficulty);
            Assert.IsFalse(selection.slipstream);
            selection.SelectMode(GameMode.Battle, settings, content);
            Assert.AreEqual(9, selection.opponents);
            Assert.AreEqual(Difficulty.Easy, selection.difficulty);
            Assert.IsTrue(selection.slipstream);
        }

        [Test]
        public void SelectMode_OldSaveUsesExistingClassAndRoomWithoutForcingAnEmptyGrid()
        {
            var settings = JsonUtility.FromJson<UserSettings>("{\"lastDifficulty\":3,\"lastRoom\":{\"mode\":1,\"maxAi\":6}}");
            var selection = new MenuSelection();

            selection.SelectMode(GameMode.Championship, settings, new ContentRegistry());

            Assert.Less(selection.championshipOpponents, 0);
            Assert.AreEqual(Difficulty.VeryHard, selection.difficulty);
            Assert.IsFalse(selection.slipstream);
            var room = settings.RoomFor(RoomMode.BattleSet);
            Assert.AreEqual(6, room.maxAi);
            Assert.IsFalse(room.slipstream);
        }

        [Test]
        public void SelectMode_SoloLapsAndTrackVariantsStayWithTheirMode()
        {
            var settings = new UserSettings();
            var content = new ContentRegistry();
            var pack = Make<ContentPack>("memory");
            var coast = Make<TrackDefinition>("memory.coast");
            var hill = Make<TrackDefinition>("memory.hill");
            pack.content.Add(coast);
            pack.content.Add(hill);
            content.RegisterRoot(pack);
            var selection = new MenuSelection();
            selection.SelectMode(GameMode.SingleRace, settings, content);
            selection.track = coast;
            selection.variantKey = "memory.night";
            selection.opponents = 0;
            selection.laps = 7;
            selection.useTrackLaps = false;
            selection.RememberRace(settings);
            selection.track = hill;
            selection.variantKey = "memory.reverse";
            selection.RememberRace(settings);
            selection.SelectMode(GameMode.LastManStanding, settings, content);
            selection.track = hill;
            Assert.AreEqual("", selection.variantKey);
            Assert.GreaterOrEqual(selection.opponents, 1);
            selection.RememberRace(settings);
            selection = new MenuSelection();

            selection.SelectMode(GameMode.SingleRace, Restart(settings), content);

            Assert.AreSame(hill, selection.track);
            Assert.AreEqual("memory.reverse", selection.variantKey);
            Assert.AreEqual(0, selection.opponents);
            Assert.IsFalse(selection.useTrackLaps);
            Assert.AreEqual(7, selection.laps);
            selection.track = coast;
            Assert.AreEqual("memory.night", selection.variantKey);
        }

        [Test]
        public void SelectMode_TrialKeepsExplicitDefaultVariantAndSingleLapWithoutRememberingPickedGhosts()
        {
            var content = new ContentRegistry();
            var pack = Make<ContentPack>("memory");
            var track = Make<TrackDefinition>("memory.coast");
            pack.content.Add(track);
            content.RegisterRoot(pack);
            var settings = new UserSettings();
            settings.RaceFor(GameMode.TimeTrial).RememberTrack(track.Id, "memory.reverse", false);
            var selection = new MenuSelection();
            selection.SelectMode(GameMode.TimeTrial, settings, content);
            selection.variantKey = "";
            selection.timeTrialLaps = 1;
            selection.trackFixed = true;
            selection.ghostIds.Add("previous-run");
            selection.track = track;
            selection.RememberRace(settings);

            selection.SelectMode(GameMode.TimeTrial, Restart(settings), content);

            Assert.IsFalse(selection.slipstream);
            Assert.AreEqual("", selection.variantKey);
            Assert.AreEqual(1, selection.TimeTrialLapsOn(track));
            Assert.IsFalse(selection.trackFixed);
            Assert.IsEmpty(selection.ghostIds);
        }

        [Test]
        public void ReplaySession_NeverEnablesSlipstream()
        {
            var entry = new GhostEntry { header = new GhostHeader { id = "record", trackId = "memory.coast", laps = 1 } };
            var session = TimeTrialRun.ReplaySession(entry);
            Assert.IsTrue(session.IsReplay);
            Assert.IsFalse(session.slipstream);
        }

        [Test]
        public void RememberRoom_RestoresEachModeWithoutSharingMutableListsWithLiveRooms()
        {
            var settings = new UserSettings();
            var host = new RoomSettings { mode = RoomMode.Championship, maxAi = 6, slipstream = false };
            host.packs.Add("memory");
            host.trackIds.AddRange(new[] { "memory.coast", "memory.hill", "memory.coast" });
            settings.RememberRoom(host);
            host.trackIds.Clear();
            settings.RememberRoom(new RoomSettings { mode = RoomMode.RaceSet, maxAi = 2, laps = 8, slipstream = true });
            settings = Restart(settings);

            var cup = settings.RoomFor(RoomMode.Championship);

            Assert.AreEqual(6, cup.maxAi);
            Assert.IsFalse(cup.slipstream);
            CollectionAssert.AreEqual(new[] { "memory.coast", "memory.hill", "memory.coast" }, cup.trackIds);
            cup.packs.Clear();
            CollectionAssert.AreEqual(new[] { "memory" }, settings.RoomFor(RoomMode.Championship).packs);
            Assert.AreEqual(RoomMode.RaceSet, settings.lastRoom.mode);
            Assert.AreEqual(8, settings.lastRoom.laps);
            Assert.IsTrue(settings.lastRoom.slipstream);
        }

        [Test]
        public void RandomOutfit_CanPickAnAchievementLockedHat()
        {
            var content = new ContentRegistry();
            var pack = Make<ContentPack>("memory");
            var hat = Make<CosmeticDefinition>("memory.hat");
            hat.unlockAchievement = "memory.locked";
            hat.prefab = new GameObject("Hat");
            assets.Add(hat.prefab);
            pack.content.Add(hat);
            content.RegisterRoot(pack);

            var outfit = CosmeticWardrobe.RandomOutfit(content, new System.Random(1));

            Assert.AreEqual(hat.Id, outfit[0].id);
            Assert.IsFalse(hat.UnlockedByDefault);
        }

        static UserSettings Restart(UserSettings settings) => JsonUtility.FromJson<UserSettings>(JsonUtility.ToJson(settings));

        T Make<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = name;
            assets.Add(asset);
            return asset;
        }
    }
}
