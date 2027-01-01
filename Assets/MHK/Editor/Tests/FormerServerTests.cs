using System;
using System.IO;
using MHK.Core;
using MHK.Online;
using NUnit.Framework;

namespace MHK.Tests
{
    [TestFixtureSource(typeof(OnlineEndpoint), nameof(OnlineEndpoint.FormerServers))]
    public class FormerServerTests
    {
        const string Custom = "tls://races.example.org:7350";
        readonly string former;
        string folder;

        public FormerServerTests(string former) => this.former = former;

        [SetUp]
        public void SetUp() => JsonStore.Folder = folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;

        [TearDown]
        public void TearDown()
        {
            JsonStore.Folder = null;
            Directory.Delete(folder, true);
        }

        [Test]
        public void TheSessionMovesToTheNewAddress()
        {
            Save((former, "former"), (Custom, "custom"));

            var store = StoredSessions.Load();

            Assert.AreEqual("former", store.Find(OnlineEndpoint.ReleaseServer)?.token);
            Assert.AreEqual("custom", store.Find(Custom)?.token);
            Assert.IsNull(store.Find(former));
        }

        [Test]
        public void ASessionOfTheNewAddressStaysAndTheFormerOneCannotReturnAfterLogout()
        {
            Save((former, "former"), (OnlineEndpoint.ReleaseServer, "current"));

            var store = StoredSessions.Load();
            Assert.AreEqual("current", store.Find(OnlineEndpoint.ReleaseServer)?.token);
            store.Remove(OnlineEndpoint.ReleaseServer);

            Assert.IsNull(StoredSessions.Load().Find(OnlineEndpoint.ReleaseServer));
        }

        [Test]
        public void SettingsAndConsentMoveFromTheFormerAddress()
        {
            var settings = new UserSettings { onlineServer = former };
            RaceTelemetry.Enable(settings, former);

            settings.MoveFormerServer();

            Assert.AreEqual("", settings.onlineServer);
            Assert.IsTrue(RaceTelemetry.Consented(settings, OnlineEndpoint.ReleaseServer));
        }

        [Test]
        public void SettingsAndConsentOfAnotherServerStay()
        {
            var settings = new UserSettings { onlineServer = Custom };
            RaceTelemetry.Enable(settings, Custom);

            settings.MoveFormerServer();

            Assert.AreEqual(Custom, settings.onlineServer);
            Assert.IsTrue(RaceTelemetry.Consented(settings, Custom));
            Assert.IsFalse(RaceTelemetry.Consented(settings, OnlineEndpoint.ReleaseServer));
        }

        [Test]
        public void MovingNeverCreatesAConsent()
        {
            var settings = new UserSettings { telemetryConsent = former };

            settings.MoveFormerServer();

            Assert.IsFalse(RaceTelemetry.Consented(settings, OnlineEndpoint.ReleaseServer), "Consent for 24 hours must not extend to seven days.");
        }

        [Test]
        public void TheFormerAddressIsRecognisedHoweverItWasTyped()
        {
            var authority = former.Substring("tls://".Length);
            foreach (var text in new[] { former, authority, authority.Split(':')[0], " " + former.ToUpperInvariant() + "/ " })
                Assert.IsTrue(OnlineEndpoint.IsFormerServer(text), text);
            foreach (var text in new[] { null, "", OnlineEndpoint.ReleaseServer, OnlineEndpoint.DevServer, Custom, "tcp://" + authority, authority + "1" })
                Assert.IsFalse(OnlineEndpoint.IsFormerServer(text), text);
        }

        static void Save(params (string endpoint, string token)[] entries)
        {
            var store = new StoredSessions();
            foreach (var (endpoint, token) in entries)
                store.sessions.Add(new StoredSessions.Entry { endpoint = endpoint, token = token, expires = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeMilliseconds() });
            store.Save();
        }
    }
}
