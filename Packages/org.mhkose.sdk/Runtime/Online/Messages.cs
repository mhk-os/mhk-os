using System;

namespace MHK.Online
{
    /// <summary>Tells the server which game build and protocol this client has.</summary>
    public sealed class HelloRequest
    {
        public const int MaxCommit = 40, MaxPlatform = 32;

        public ushort protocol = Protocol.Version;
        public string gameCommit = "";
        public int gameBuild;
        public int rulesVersion;
        public int modApi;
        public string platform = "";

        public void Write(WireWriter w)
        {
            w.U32(Protocol.Magic);
            w.U16(protocol);
            w.String(Clip(gameCommit, MaxCommit), MaxCommit);
            w.I32(gameBuild);
            w.I32(rulesVersion);
            w.I32(modApi);
            w.String(Clip(platform, MaxPlatform), MaxPlatform);
        }

        static string Clip(string s, int max) => s == null ? "" : s.Length > max ? s.Substring(0, max) : s;
    }

    /// <summary>Answer to <see cref="HelloRequest"/>.</summary>
    public sealed class HelloOk
    {
        public const int MaxServerVersion = 64;

        public ushort protocol;
        public string serverVersion = "";
        /// <summary>Port for realtime UDP, 0 if there is none.</summary>
        public ushort udpPort;
        public DateTimeOffset serverTime;

        public static HelloOk Read(WireReader r) => new()
        {
            protocol = r.U16(), serverVersion = r.String(MaxServerVersion), udpPort = r.U16(), serverTime = r.Time(),
        };
    }

    /// <summary>Keeps the connection alive and measures the server clock.</summary>
    public sealed class PingRequest
    {
        public DateTimeOffset clientTime;

        public void Write(WireWriter w) => w.Time(clientTime);
    }

    /// <summary>Answer to <see cref="PingRequest"/> with the client's own time and the server's.</summary>
    public sealed class PingResponse
    {
        public DateTimeOffset clientTime, serverTime;

        public static PingResponse Read(WireReader r) => new() { clientTime = r.Time(), serverTime = r.Time() };
    }

    /// <summary>Body of the Register and Login requests.</summary>
    public sealed class CredentialsRequest
    {
        public const int MaxUsername = 64, MaxPassword = 512;

        public string username = "";
        public string password = "";

        public void Write(WireWriter w)
        {
            w.String(username, MaxUsername);
            w.String(password, MaxPassword);
        }
    }

    /// <summary>Logs in again with a stored session token.</summary>
    public sealed class ResumeRequest
    {
        public string token = "";

        public void Write(WireWriter w) => w.String(token, Session.MaxToken);
    }

    /// <summary>Sets the account's country. An empty one returns to the country detected from the IP address.</summary>
    public sealed class SetCountryRequest
    {
        public string country = "";

        public void Write(WireWriter w) => w.String(country, Account.MaxCountry);
    }

    /// <summary>Deletes the account. Its runs become anonymous and can also be hidden.</summary>
    public sealed class DeleteAccountRequest
    {
        public string password = "";
        public bool deleteRuns;

        public void Write(WireWriter w)
        {
            w.String(password, CredentialsRequest.MaxPassword);
            w.Bool(deleteRuns);
        }

        public static DeleteAccountRequest Read(WireReader r) => new() { password = r.String(CredentialsRequest.MaxPassword), deleteRuns = r.Bool() };
    }

    /// <summary>Renames the account. Changing only the case of its own name is allowed.</summary>
    public sealed class ChangeUsernameRequest
    {
        public string username = "";

        public void Write(WireWriter w) => w.String(username, CredentialsRequest.MaxUsername);

        public static ChangeUsernameRequest Read(WireReader r) => new() { username = r.String(CredentialsRequest.MaxUsername) };
    }

    /// <summary>An account as the server describes it.</summary>
    public sealed class Account
    {
        public const int MaxUsername = 20, MaxCountry = 2;

        public ulong id;
        public string username = "";
        /// <summary>ISO 3166-1 alpha-2 code, empty if unknown.</summary>
        public string country = "";
        /// <summary>Whether the country was detected from the registration IP address.</summary>
        public bool countryFromIp;
        public AccountRole role;
        public DateTimeOffset created;

        public bool IsModerator => role == AccountRole.Moderator;

        public static Account Read(WireReader r) => new()
        {
            id = r.U64(), username = r.String(MaxUsername), country = r.String(MaxCountry), countryFromIp = r.Bool(),
            role = (AccountRole)r.U8(), created = r.Time(),
        };
    }

    /// <summary>A login session, sent as the answer to Register, Login and Resume.</summary>
    public sealed class Session
    {
        public const int MaxToken = 128;

        /// <summary>The client stores this and sends it with Resume.</summary>
        public string token = "";
        /// <summary>Every Resume extends this.</summary>
        public DateTimeOffset expires;
        public Account account = new();

        public static Session Read(WireReader r) => new() { token = r.String(MaxToken), expires = r.Time(), account = Account.Read(r) };
    }

    /// <summary>Says why the server is closing the connection.</summary>
    public sealed class DisconnectPush
    {
        public Status status;
        public string message = "";

        public static DisconnectPush Read(WireReader r) => new() { status = (Status)r.U16(), message = r.String() };
    }
}
