using System;
using System.Collections;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using MHK.Modding;
using MHK.Online;
using NUnit.Framework;
using UnityEngine.Networking;
using UnityEngine.TestTools;

namespace MHK.Tests
{
    public class PinnedServerTests
    {
        const string OtherHost = "races.example.org";
        const string OwnName = "mhk-os.moorhuhn.online";
        static readonly string[] TestKeys = { "66abe904f9db1eae44efa2a2ed593bb83abf793ce485586fbf19886961eaea2a" };

        X509Certificate2 certificate;

        [SetUp]
        public void SetUp() => certificate = new X509Certificate2(Convert.FromBase64String(Pfx), "test");

        [TearDown]
        public void TearDown() => certificate.Dispose();

        [Test]
        public void OnlyTheReleaseHostIsPinned() => Assert.AreEqual(OwnName, PinnedServer.Host);

        [TestCase(OwnName)]
        [TestCase(OtherHost)]
        public void ACertificateTheSystemTrustsNeedsNoPin(string host) =>
            Assert.IsTrue(PinnedServer.Accepts(host, certificate, SslPolicyErrors.None, PinnedServer.Keys));

        [TestCase(OwnName, SslPolicyErrors.RemoteCertificateChainErrors, true)]
        [TestCase(OtherHost, SslPolicyErrors.RemoteCertificateChainErrors, false)]
        [TestCase("mhk-os.moorhuhn.online." + OtherHost, SslPolicyErrors.RemoteCertificateChainErrors, false)]
        [TestCase(OwnName, SslPolicyErrors.RemoteCertificateNameMismatch, false)]
        [TestCase(OwnName, SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateChainErrors, false)]
        public void APinnedKeyOnlyMakesUpForTheIssuerOfTheReleaseHost(string host, SslPolicyErrors errors, bool accepted) =>
            Assert.AreEqual(accepted, PinnedServer.Accepts(host, certificate, errors, TestKeys));

        [Test]
        public void AnotherKeyAndAMissingCertificateAreRefused()
        {
            Assert.IsFalse(PinnedServer.Accepts(OwnName, certificate, SslPolicyErrors.RemoteCertificateChainErrors, PinnedServer.Keys));
            Assert.IsFalse(PinnedServer.Accepts(OwnName, null, SslPolicyErrors.RemoteCertificateNotAvailable, TestKeys));
        }

        [Test]
        public void HandshakeWithAPinnedKeySucceeds() => Assert.AreEqual(42, Handshake(OwnName, OwnName, TestKeys));

        [TestCase(OwnName, OwnName, false, TestName = "HandshakeWithAnotherKeyFails")]
        [TestCase(OtherHost, OwnName, true, TestName = "HandshakeWithAnotherHostFails")]
        [TestCase(OwnName, OtherHost, true, TestName = "HandshakeWithAnotherNameOnTheCertificateFails")]
        public void HandshakeFails(string host, string expectedName, bool pinned) =>
            Assert.Throws<AuthenticationException>(() => Handshake(host, expectedName, pinned ? TestKeys : PinnedServer.Keys));

        /// <summary>
        /// Connects to a TLS server with the test certificate and returns the byte it sends. The system compares the name in the
        /// certificate with <paramref name="expectedName"/>.
        /// </summary>
        int Handshake(string host, string expectedName, string[] keys) => Task.Run(async () =>
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var server = ServeAsync(listener, new byte[] { 42 });
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
                using var tls = new SslStream(client.GetStream(), false, PinnedServer.Validator(host, keys));
                await tls.AuthenticateAsClientAsync(expectedName, null, SslProtocols.Tls12, false);
                var received = tls.ReadByte();
                await server;
                return received;
            }
            finally
            {
                listener.Stop();
            }
        }).GetAwaiter().GetResult();

        async Task ServeAsync(TcpListener listener, byte[] answer)
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var tls = new SslStream(client.GetStream(), false);
            await tls.AuthenticateAsServerAsync(certificate, false, SslProtocols.Tls12, false);
            await tls.WriteAsync(answer, 0, answer.Length);
        }

        [UnityTest]
        public IEnumerator AWebRequestAcceptsOnlyPinnedKeys([Values] bool pinned)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var server = Task.Run(() => ServeAsync(listener, Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok")));
                using var r = UnityWebRequest.Get($"https://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/");
                r.certificateHandler = new PinnedCertificateHandler(pinned ? TestKeys : PinnedServer.Keys);
                r.timeout = 10;
                r.SendWebRequest();
                while (!r.isDone) yield return null;
                Assert.AreEqual(pinned ? UnityWebRequest.Result.Success : UnityWebRequest.Result.ConnectionError, r.result, r.error);
                if (pinned) Assert.AreEqual("ok", r.downloadHandler.text);
            }
            finally
            {
                listener.Stop();
            }
        }

        [TestCase(ModSources.DefaultLists + "/featured.txt", true)]
        [TestCase("https://api.github.com/repos/mhk-os/mhk-os/releases", false)]
        [TestCase("https://github.com/mhk-os/mhk2-mod/releases/latest/download/mod.json", false)]
        [TestCase("https://" + OtherHost + "/mods/featured.txt", false)]
        public void OnlyRequestsToTheReleaseHostSkipTheCheckOfTheSystem(string url, bool pinned)
        {
            var request = typeof(ModSources).GetMethod("Request", BindingFlags.Static | BindingFlags.NonPublic);
            using var r = (UnityWebRequest)request.Invoke(null, new object[] { url, false });
            Assert.AreEqual(pinned, r.certificateHandler is PinnedCertificateHandler);
        }

        /// <summary>Self-signed certificate for moorhuhn.online and *.moorhuhn.online with its key, valid until 2126.</summary>
        const string Pfx =
            "MIIJeQIBAzCCCTcGCSqGSIb3DQEHAaCCCSgEggkkMIIJIDCCA9cGCSqGSIb3DQEHBqCCA8gwggPE" +
            "AgEAMIIDvQYJKoZIhvcNAQcBMBwGCiqGSIb3DQEMAQMwDgQIFu83bJZEUGICAggAgIIDkPgseT02" +
            "+l1GqacqFGDtCrT/D5X/kDLhCV/xYqJm8Efg+mx8n2AmEd4YVut3/+udj7Oe+9EsJe1SLsVXVdS7" +
            "XSNyQZ8lwcHkXKBut1/f2gFBJACIpyb9QoweeXsK2E4V1t6NXxUj0mfMKFKYuMShfkq92zytz3Xt" +
            "mRapqVdy5pEVLFsOkTAFDHd2lLIvFjusnLEnbpJwcevk3gy/MWggMA/iH2+tcR64xMQQX/mpevMP" +
            "4tf2gF7OOQUkxIb/xj2z9wEwtglTakd9b7inlYGla9wimnkmZiBPTjzPaf0LycVThXOG+xCQsJbp" +
            "P3ne2YxeBPsijSsNaFn8VrN8bE4Shq+37klY6P7wMJNVqV7YLVWNcSKWDOqCMQOPMECcEizoBiOj" +
            "geStQUlFm1JbCpT4/hQ2UYvfqzA5syJDYbsplzQ6n7nWwemeQofE/b4TmNbYGqLx5q5f7wNKBekI" +
            "UhZXmY1262jIXjMFoeVOlk9OD3PlVfL9j5x6zob1GCYg0JFyuoOKjm1vPbnkeiiiWPqBNhn0jsQl" +
            "CwYoce3FXrqf2/oRr+md94X1gEfcd1BUIbUvBDquix8K86oreYzowBaLqDyUkvvYFMX12yfHwMK9" +
            "wOqv3UWqJ0EGUUTDptTNzRHHWssrmfJ3PWIj3wO/vBJBHhOxBLHZYMyrcRqjJMBw5HIgTO81ORjl" +
            "Tf2TmWy8d1ctDqxui7ZpO6cAKPEZKiv60yh07Gpp5PvMh73KTR7MMbZ7Mox072F+6byuDUDWIwHP" +
            "7sSO7kja591W5eSugjgnNBSt5JtjmSyqd6BQqaFwxcjpEoMgygbjr9Bb5R2Ssbvf6ziiRBiChp1N" +
            "0sPlbVIMYhH67zFDBxHcmxH2G3w/J5ufsrwDN/uiXngr/lK4VewYPQkFrbj/rS2WkQkXEHOZEreG" +
            "s5J2oHuYGUQEm2psQh43ta2sGTBlufsbaD8M2DdPix6Coo6U3yj3qKWolAxJlrwlkcNn7Ue8K2SJ" +
            "eUK3InQFK5c3MrAdUQ0n8WsxK4UZksqtub3bgaZl0Cgc0PEwUg+o3bD5OtPk1N46E1pHTVFkSF7H" +
            "2D0YVt8DHcXbrFsOTyYgGd1CQotnJU/gP6k0lyCoFynMhQFfUhVV5kgeoK+kbt2R64LAFTUPFHzm" +
            "Oni4QaD2nFuNSw+OaSjnuaecoO2NlEzBsq8aDirD17tLvkibAcE3/hhh3I15yGX/MKa37jCCBUEG" +
            "CSqGSIb3DQEHAaCCBTIEggUuMIIFKjCCBSYGCyqGSIb3DQEMCgECoIIE7jCCBOowHAYKKoZIhvcN" +
            "AQwBAzAOBAhSn/g/kyOw2wICCAAEggTIcp41ORBTxK8QBhyLACh1pbRCV89gtFwpVgzQlTxYpjHc" +
            "nw8t5ahHkcMZ9ewEDoe2DdoEmy7AQ9SXmG/KKCVG/nLDvTpqTgLA4pXn7IEQzqm8xU1Zq65YrxhA" +
            "dBD38Mw2lLMKDj43oixzK5XxSDc+xLhHDbG55HMedCxy259w6xrnsVhMb7aQXvkMjuq5SqFXUKcq" +
            "CTv7tJ8GhkqUy60hg7U9sUCLm3Qgqzz+M9iIgYBikBWbt5efqyG+lFxQqZr0c7yOsYNZ3HtSflSH" +
            "XS6q0iBiGIbQ9c/5pf062zts52LZ53nZuSrg5pgulqcgM65E/R89AQIvQNnL8jYsaQQzZLiCVXkt" +
            "lQNxhFagIwU4mpjigP5bMpDKwuiS8TL5eYZgjeXNrRk9J8bnG1+dFleKuppWjYcHBzlx0ui4iH2o" +
            "sPtHOS/7WmaxQqPHrWQEk8KH22Dt8OtonqQjFBRRMmwI6VmI7A00Y/jM2FGGSp5H+wyaEOcV3wA9" +
            "aSaIEYQ6RYYWg19khavJguartK0immx6Yrf+318V0hkInKbShocgzWn8u/+LAIfKTlm+ak2APTgd" +
            "ihJjUxwbasSLzSg6ru0PpAf3izV+/5n1hWB0vAw2wWc6T3ecDnCF0DUu9Aj6R0fhQLtXUa/EhsTy" +
            "R6fkaTGb9c5Jb/c4WMcNJWpU88qbNx87bQAAuSZkRLKKIxvJfdIOOlTru3pM9r4MGh/kLIl4ncTY" +
            "NTeNK9kemwtc+o0e9FAS4zgY3xflEHJzaSlOtq3vB7XNDU+WTgpekNmtpLTbomapLwvB6cqknOxN" +
            "6Npu4k7RnsspA7O+GP4502pXVv4s2WOvOfjLau/v86GcbynZUN9Q3wB1ntG/N+48GcDFXA69oCSN" +
            "z80t//tYaVr530M6nnNPFn1BDcRz4wRC3Bub7vH2vrVlUou3B3DvtLQR8ReRrMlPdH8+Q0j8Zgjy" +
            "BKDLSh7Sf7XS7AcCHb45cmEKO36FOU3W5a1bII13K6juhjNBI4qruybUCunkiEjEcJ/GJul3HzaK" +
            "fxXgRhevYVhLioJURRQe0L991jdflzkoMA7jdidmGpIFdd60wsmT4JYR4wQxUY8uIiM77Lu1tNd0" +
            "UcUaA+7YAX4r2KT+w8RN8ciLXx3QCZ6Q62foNW2Fww6RVbhGzXf1a7ya4XTO8WhOxgSx6qspGRjm" +
            "5DR0qr+ZwHrJYpJucNiOzwpYFUNcmIW9N4GP6HiTeJXC/35JnoFDUZQ+M4sO1XbSlI0SCLueF1b3" +
            "PXhIl4I8jjnwRGmBsGGZy0YddotpmOJUMsnfgVn7Gu1jXWgVG1CBYunVQN0C/4bi+23eU13OuI2t" +
            "WZ15izCQgP+T1sJwUwd0sp7cerpb56bLrGVP1PPrWuTHMI7JjtaMqqzQkrKGLnM5rK/jTBu6fvi/" +
            "qeUPII2t89e5LyElmRYSFxw+AwEIs0GmCAl3H7LKb0KIm3w8IF//7RL+Nai8lkJVjkzR3wZb2mB7" +
            "xDi4qd/zlRMekoodxfmiwll+8f5dUcVmwLe4GLG9xHt04HOXpZuXOGnyrfhZlTKF4V+lE/E92Tbf" +
            "/Xiss74l/wrf4bUrjNQszD4OADvUfF1S28qIVP9WX0VOlRjyOmWiSfXdsyayBws5KCAXMSUwIwYJ" +
            "KoZIhvcNAQkVMRYEFKV5iFyxrrlOwUlNA+83zE39Y2FyMDkwITAJBgUrDgMCGgUABBS95lT6xqv7" +
            "KiPfs2qVTKKF/ul9IgQQDvdxPULcvG5PMYAnCDhfogICCAA=";
    }
}
