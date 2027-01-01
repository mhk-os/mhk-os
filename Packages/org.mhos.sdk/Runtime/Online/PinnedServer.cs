using System;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using UnityEngine.Networking;

namespace MHK.Online
{
    /// <summary>
    /// Recognises the release server by the key of its certificate, because no system trusts the authority that issued it.
    /// Every other server needs a certificate the system trusts.
    /// </summary>
    public static class PinnedServer
    {
        /// <summary>
        /// SHA-256 of the public keys the server may use, in lower-case hex. The second key is a spare, so the certificate can
        /// be replaced without a new release. docs/protocol.md in the server repository says how to compute them.
        /// </summary>
        public static readonly string[] Keys =
        {
            "b327a4cc2b9ad7121fc89b09550133b2d0fbb36cde139e1f4f6d28f136aeff45",
            "283ec8e2d72632e5bdcec8d4dd07a7b373c518df169429a7f4326ab018d54f32",
        };

        public static readonly string Host = new Uri(OnlineEndpoint.ReleaseServer).Host;

        /// <summary>The certificate check for a TLS connection to a host.</summary>
        public static RemoteCertificateValidationCallback Validator(string host, string[] keys) =>
            (_, certificate, _, errors) => Accepts(host, certificate, errors, keys);

        /// <summary>
        /// Whether a certificate with these errors is good enough for a host. A pinned key only makes up for an unknown issuer,
        /// not for a wrong name.
        /// </summary>
        public static bool Accepts(string host, X509Certificate certificate, SslPolicyErrors errors, string[] keys) =>
            errors == SslPolicyErrors.None ||
            errors == SslPolicyErrors.RemoteCertificateChainErrors && host == Host && HasKey(certificate, keys);

        public static bool HasKey(X509Certificate certificate, string[] keys)
        {
            using var sha = SHA256.Create();
            var hash = BitConverter.ToString(sha.ComputeHash(certificate.GetPublicKey())).Replace("-", "").ToLowerInvariant();
            return Array.IndexOf(keys, hash) >= 0;
        }
    }

    /// <summary>
    /// Accepts only pinned keys for a web request. It replaces the check of the system, so use it only for requests to
    /// <see cref="PinnedServer.Host"/>.
    /// </summary>
    public sealed class PinnedCertificateHandler : CertificateHandler
    {
        readonly string[] keys;

        public PinnedCertificateHandler(string[] keys) => this.keys = keys;

        protected override bool ValidateCertificate(byte[] certificateData)
        {
            using var certificate = new X509Certificate2(certificateData);
            return PinnedServer.HasKey(certificate, keys);
        }
    }
}
