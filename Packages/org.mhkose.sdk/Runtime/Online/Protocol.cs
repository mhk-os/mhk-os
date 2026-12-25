using System;

namespace MHK.Online
{
    /// <summary>Constants of the online protocol. They have to match docs/protocol.md in the server repository.</summary>
    public static class Protocol
    {
        /// <summary>Protocol revision of this client. Raise it only for incompatible changes.</summary>
        public const ushort Version = 10;
        /// <summary>First field of Hello, the bytes "MHKO" as a little-endian u32.</summary>
        public const uint Magic = 0x4F4B484D;
        public const int DefaultPort = 7350;

        /// <summary>Size of the frame header after the length prefix. It holds the kind as u8, the type as u16 and the id as u32.</summary>
        public const int HeaderSize = 7;
        /// <summary>Largest frame before login, without the length prefix. A longer one closes the connection.</summary>
        public const int MaxFrameBeforeLogin = 64 * 1024;
        /// <summary>Largest frame after login. A longer one closes the connection.</summary>
        public const int MaxFrame = 16 * 1024 * 1024;

        /// <summary>How often a silent client pings. The server closes a connection that is silent for <see cref="IdleTimeout"/>.</summary>
        public static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(15);
        public static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(45);
    }

    /// <summary>First header byte of a frame.</summary>
    public enum FrameKind : byte
    {
        /// <summary>Client to server. The <see cref="Response"/> has the same id.</summary>
        Request = 0,
        /// <summary>Server to client. A status comes first, followed by the payload if it is Ok and by a message otherwise.</summary>
        Response = 1,
        /// <summary>Server to client without a request. The id is 0.</summary>
        Push = 2,
        /// <summary>Client to server without an answer. The id is 0.</summary>
        Notify = 3,
    }

    /// <summary>Request types, which have to match the server. A response carries the type of its request.</summary>
    public static class MessageType
    {
        /// <summary>First request of every connection.</summary>
        public const ushort Hello = 1;
        public const ushort Ping = 2;
        public const ushort RaceTelemetry = 3;
        public const ushort Register = 16;
        public const ushort Login = 17;
        public const ushort Resume = 18;
        /// <summary>Revokes this connection's session. The connection stays open.</summary>
        public const ushort Logout = 19;
        public const ushort SetCountry = 20;
        /// <summary>Sends one bool and needs a login.</summary>
        public const ushort SetProfileListed = 21;
        public const ushort ListPlayers = 22;
        public const ushort GetProfiles = 23;
        /// <summary>Sends an account id as u64.</summary>
        public const ushort GetProfile = 24;
        /// <summary>Sends a <see cref="PlayerListRequest"/> without a sort.</summary>
        public const ushort ScoreLeaderboard = 25;
        /// <summary>Needs a login. The connection stays open and is logged out.</summary>
        public const ushort DeleteAccount = 26;
        public const ushort SyncAchievements = 27;
        public const ushort AchievementShares = 28;
        public const ushort ChangeUsername = 29;

        /// <summary>Only moderators may send this and the other types up to 127.</summary>
        public const ushort ModHideRun = 64;
        public const ushort ModUnhideRun = 65;
        /// <summary>Also revokes the account's sessions.</summary>
        public const ushort ModDisableAccount = 66;
        public const ushort ModEnableAccount = 67;
        public const ushort ModListFlagged = 68;
        public const ushort ModRunReports = 69;
        public const ushort ModGetAccount = 70;
        /// <summary>Sends an <see cref="IdPageRequest"/> with a board id, or 0 for every board.</summary>
        public const ushort ModListHidden = 71;
        public const ushort AdminTelemetry = 72;

        public const ushort ListBoards = 128;
        public const ushort GetLeaderboard = 129;
        public const ushort UploadRun = 130;
        public const ushort DownloadRun = 131;
        /// <summary>The answer is the run's flag count as u32.</summary>
        public const ushort ReportRun = 132;
        /// <summary>Sends a track id. The answer lists the account's runs on that track.</summary>
        public const ushort MyRuns = 133;
        /// <summary>Sends an <see cref="IdPageRequest"/> with an account id.</summary>
        public const ushort PlayerRuns = 134;
        /// <summary>Only moderators and the run's owner get an answer.</summary>
        public const ushort RunHiddenReason = 135;
    }

    /// <summary>Push types. They are numbered separately from <see cref="MessageType"/>.</summary>
    public static class PushType
    {
        /// <summary>The server is closing the connection.</summary>
        public const ushort Disconnect = 1;
        /// <summary>The logged-in account was changed on another connection. The body is an <see cref="Account"/>.</summary>
        public const ushort AccountUpdated = 16;
    }

    /// <summary>First field of every response. A message for the player follows unless it is <see cref="Ok"/>.</summary>
    public enum Status : ushort
    {
        Ok = 0,
        BadRequest = 1,
        NotLoggedIn = 2,
        InvalidCredentials = 3,
        UsernameTaken = 4,
        InvalidUsername = 5,
        InvalidPassword = 6,
        RateLimited = 7,
        /// <summary>A moderator disabled the account. The message holds the reason.</summary>
        AccountDisabled = 8,
        /// <summary>The protocol revision differs and the game needs an update.</summary>
        VersionMismatch = 9,
        NotFound = 10,
        /// <summary>The account is logged in but lacks the permission.</summary>
        Forbidden = 11,
        TooLarge = 12,
        ServerError = 13,
        /// <summary>The session token is no longer valid and the player has to log in again.</summary>
        SessionInvalid = 14,
        /// <summary>The server does not know the message type.</summary>
        Unsupported = 15,
    }

    /// <summary>Role of an account on the server.</summary>
    public enum AccountRole : byte
    {
        Player = 0,
        Moderator = 1,
        /// <summary>Holds the runs of a deleted account. It can't log in.</summary>
        Anonymous = 2,
    }
}
