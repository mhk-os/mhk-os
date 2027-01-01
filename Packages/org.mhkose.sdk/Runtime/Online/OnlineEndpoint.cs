using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using MHK.Core;

namespace MHK.Online
{
    /// <summary>
    /// Address of the game server, such as <c>tls://host:port</c>. Unencrypted <c>tcp://</c> only works on the local
    /// network, and an address without a scheme uses TLS for every other host.
    /// </summary>
    public sealed class OnlineEndpoint : IEquatable<OnlineEndpoint>
    {
        public enum Scheme { Tls, Tcp, Auto }

        /// <summary>Server for release builds.</summary>
        public const string ReleaseServer = "tls://play.moorhuhn.online:7350";
        /// <summary>
        /// Addresses of the release server up to build 39 and in build 42. Players still have them in their settings and
        /// sessions, which <see cref="IsFormerServer"/> finds to move them to <see cref="ReleaseServer"/>.
        /// </summary>
        public static readonly string[] FormerServers = { "tls://mhk-os.svit.ac:7350", "tls://mhk-os.moorhuhn.online:7350" };
        /// <summary>Server for the editor and for builds without a build number.</summary>
        public const string DevServer = "tcp://localhost:7350";
        /// <summary>Command line option that sets the server and overrides the player's setting.</summary>
        public const string CommandLineOption = "-server";

        public Scheme Kind { get; }
        /// <summary>Host name or IP address. An IPv6 address has no brackets.</summary>
        public string Host { get; }
        public int Port { get; }

        /// <summary>The address in its standard form. Stored sessions use it as their key.</summary>
        public string Text { get; }

        OnlineEndpoint(Scheme kind, string host, int port)
        {
            Kind = kind;
            Host = host;
            Port = port;
            var authority = (host.IndexOf(':') >= 0 ? "[" + host + "]" : host) + ":" + port.ToString(CultureInfo.InvariantCulture);
            Text = kind switch { Scheme.Tls => "tls://" + authority, Scheme.Tcp => "tcp://" + authority, _ => authority };
        }

        public override string ToString() => Text;
        public bool Equals(OnlineEndpoint other) => other != null && other.Text == Text;
        public override bool Equals(object obj) => Equals(obj as OnlineEndpoint);
        public override int GetHashCode() => Text.GetHashCode();

        public static string DefaultText(int buildNumber) => buildNumber == 0 ? DevServer : ReleaseServer;

        /// <summary>Returns the server from the command line, then from the setting, then the default one.</summary>
        public static string ConfiguredText(string setting, int buildNumber)
        {
            var option = CommandLine.Value(CommandLineOption);
            if (!string.IsNullOrWhiteSpace(option)) return option.Trim();
            if (!string.IsNullOrWhiteSpace(setting)) return setting.Trim();
            return DefaultText(buildNumber);
        }

        /// <summary>Whether the command line sets the server, so the setting has no effect.</summary>
        public static bool FromCommandLine => !string.IsNullOrWhiteSpace(CommandLine.Value(CommandLineOption));

        /// <summary>On failure <paramref name="error"/> holds a message for the player.</summary>
        public static bool TryParse(string text, out OnlineEndpoint endpoint, out string error)
        {
            endpoint = null;
            error = null;
            var s = (text ?? "").Trim();
            var kind = Scheme.Auto;
            if (s.StartsWith("tls://", StringComparison.OrdinalIgnoreCase)) kind = Scheme.Tls;
            else if (s.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase)) kind = Scheme.Tcp;
            else if (s.Contains("://"))
            {
                error = "The server address must start with tls:// or tcp://, or be a plain host name.";
                return false;
            }
            if (kind != Scheme.Auto) s = s.Substring(6);
            if (s.EndsWith("/")) s = s.Substring(0, s.Length - 1);
            if (!SplitAuthority(s, out var host, out var portText))
            {
                error = $"\"{text}\" is not a server address (host or host:port).";
                return false;
            }
            var port = Protocol.DefaultPort;
            if (portText != null && (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port < 1 || port > 65535))
            {
                error = $"\"{portText}\" is not a port number (1 to 65535).";
                return false;
            }
            if (!ValidHost(host))
            {
                error = $"\"{host}\" is not a host name or IP address.";
                return false;
            }
            endpoint = new OnlineEndpoint(kind, host.ToLowerInvariant(), port);
            return true;
        }

        /// <summary>Whether the text is one of <see cref="FormerServers"/>, also when the player typed it without the scheme or port.</summary>
        public static bool IsFormerServer(string text) =>
            TryParse(text, out var endpoint, out _) && endpoint.Kind != Scheme.Tcp &&
            Array.Exists(FormerServers, address => TryParse(address, out var former, out _) &&
                                                   endpoint.Host == former.Host && endpoint.Port == former.Port);

        static bool SplitAuthority(string s, out string host, out string port)
        {
            host = port = null;
            if (s.Length == 0 || s.IndexOfAny(new[] { '/', '?', '#', '@', ' ' }) >= 0) return false;
            if (s[0] == '[')
            {
                var close = s.IndexOf(']');
                if (close < 0) return false;
                host = s.Substring(1, close - 1);
                var rest = s.Substring(close + 1);
                if (rest.Length == 0) return host.Length > 0;
                if (rest[0] != ':' || rest.Length == 1) return false;
                port = rest.Substring(1);
                return host.Length > 0;
            }
            var colon = s.IndexOf(':');
            if (colon < 0)
            {
                host = s;
                return true;
            }
            if (s.IndexOf(':', colon + 1) >= 0)
            {
                host = s;
                return true;
            }
            host = s.Substring(0, colon);
            port = s.Substring(colon + 1);
            return host.Length > 0 && port.Length > 0;
        }

        static bool ValidHost(string host)
        {
            if (host.Contains(":")) return IPAddress.TryParse(host, out var v6) && v6.AddressFamily == AddressFamily.InterNetworkV6;
            if (host.Trim('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '.').Length == 0)
                return host.Split('.').Length == 4 && IPAddress.TryParse(host, out _);
            if (host.Length > 253) return false;
            foreach (var label in host.Split('.'))
            {
                if (label.Length == 0 || label.Length > 63 || label[0] == '-' || label[label.Length - 1] == '-') return false;
                foreach (var c in label)
                    if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-')) return false;
            }
            return true;
        }

        /// <summary>Whether the address is this computer or on a private network, where unencrypted connections are allowed.</summary>
        public static bool IsLocal(IPAddress address)
        {
            if (IPAddress.IsLoopback(address)) return true;
            if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                if (address.IsIPv4MappedToIPv6) return IsLocal(address.MapToIPv4());
                var b6 = address.GetAddressBytes();
                return (b6[0] & 0xFE) == 0xFC || b6[0] == 0xFE && (b6[1] & 0xC0) == 0x80;
            }
            if (address.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = address.GetAddressBytes();
            return b[0] == 10 || b[0] == 172 && (b[1] & 0xF0) == 16 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254;
        }

        /// <summary>The IP addresses to connect to and whether to use TLS.</summary>
        public readonly struct Resolved
        {
            public readonly IPAddress[] addresses;
            public readonly bool tls;

            public Resolved(IPAddress[] addresses, bool tls)
            {
                this.addresses = addresses;
                this.tls = tls;
            }
        }

        /// <summary>
        /// Looks up the host. Throws an <see cref="OnlineException"/> if it is not found, or if <c>tcp://</c> is used for a
        /// host that is not local.
        /// </summary>
        public async Task<Resolved> ResolveAsync()
        {
            IPAddress[] addresses;
            try
            {
                addresses = IPAddress.TryParse(Host, out var literal) ? new[] { literal } : await Dns.GetHostAddressesAsync(Host).ConfigureAwait(false);
            }
            catch (SocketException)
            {
                throw new OnlineException($"The server {Host} was not found. Check the internet connection.");
            }
            if (addresses == null || addresses.Length == 0) throw new OnlineException($"The server {Host} was not found.");
            var local = Host == "localhost" || Array.TrueForAll(addresses, IsLocal);
            if (Kind == Scheme.Tcp && !local)
                throw new OnlineException("Unencrypted connections (tcp://) are only allowed to this computer or the local network. " +
                                          $"Use tls://{Text.Substring(6)}.", true);
            return new Resolved(addresses, Kind == Scheme.Tls || Kind == Scheme.Auto && !local);
        }
    }

    /// <summary>Thrown when the server can't be reached or does not answer. The message is for the player.</summary>
    public sealed class OnlineException : Exception
    {
        /// <summary>Whether trying again is useless, so the game does not reconnect by itself.</summary>
        public bool Permanent { get; }

        public OnlineException(string message, bool permanent = false) : base(message) => Permanent = permanent;
    }
}
