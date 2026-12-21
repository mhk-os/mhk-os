using MHK.Core;
using MHK.Online;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class RaceTelemetryTests
    {
        const string Custom = "tls://races.example.org:7350";

        [Test]
        public void ExistingInstallNeverOptsInWhenSettingsAreUpgraded()
        {
            var settings = JsonUtility.FromJson<UserSettings>("{\"autoUploadBests\":true}");
            Assert.IsFalse(RaceTelemetry.Consented(settings, OnlineEndpoint.ReleaseServer));
            settings.telemetryConsent = Custom;
            Assert.IsFalse(RaceTelemetry.Consented(settings, Custom), "Consent for 24 hours must not extend to seven days.");
            settings.telemetryConsent = "1|tls://old.example.org:7350|" + Custom;
            Assert.IsFalse(RaceTelemetry.Consented(settings, Custom));
            Assert.IsFalse(RaceTelemetry.Consented(settings, null));
        }

        [Test]
        public void SharingOnlyAppliesToTheSelectedGameServer()
        {
            var settings = new UserSettings { onlineServer = Custom };
            RaceTelemetry.Enable(settings, Custom);
            var restored = JsonUtility.FromJson<UserSettings>(JsonUtility.ToJson(settings));
            Assert.IsTrue(RaceTelemetry.Consented(restored, Custom));
            Assert.IsFalse(RaceTelemetry.Consented(restored, OnlineEndpoint.DevServer));
            Assert.IsFalse(RaceTelemetry.Consented(restored, OnlineEndpoint.ReleaseServer));
            restored.telemetryConsent = "";
            Assert.IsFalse(RaceTelemetry.Consented(restored, Custom));
        }
    }
}
