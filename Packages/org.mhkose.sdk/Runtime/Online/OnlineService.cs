using System;
using System.Threading.Tasks;
using MHK.Core;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>State of the connection to the server.</summary>
    public enum OnlineState
    {
        /// <summary>Not connected. A retry can be scheduled.</summary>
        Offline,
        Connecting,
        /// <summary>Connected, but no account is logged in.</summary>
        Connected,
        LoggedIn,
    }

    /// <summary>Outcome of an online operation.</summary>
    public readonly struct OnlineResult
    {
        /// <summary>The server's status, null if it did not answer.</summary>
        public readonly Status? status;
        /// <summary>Error message for the player, empty on success.</summary>
        public readonly string message;

        public OnlineResult(Status? status, string message)
        {
            this.status = status;
            this.message = message ?? "";
        }

        public bool Ok => status == Status.Ok;

        public static readonly OnlineResult Success = new(Status.Ok, "");
        public static OnlineResult Failed(string message) => new(null, message);
    }

    /// <summary>Outcome of an online operation that returns a value. The value is only set on success.</summary>
    public readonly struct OnlineResult<T>
    {
        public readonly OnlineResult result;
        public readonly T value;

        public OnlineResult(OnlineResult result, T value = default)
        {
            this.result = result;
            this.value = value;
        }

        public bool Ok => result.Ok;

        public static implicit operator OnlineResult<T>(OnlineResult failure) => new(failure);
    }

    /// <summary>
    /// The game's connection to the online server. It logs in again with the stored session and reconnects by itself. Use it
    /// only on the main thread.
    /// </summary>
    public sealed partial class OnlineService : MonoBehaviour
    {
        static readonly int[] BackoffSeconds = { 1, 2, 4, 8, 15, 30 };
        static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
        /// <summary>How long requests wait for a response by default.</summary>
        public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

        [AutoStaticsCleanup] static OnlineService instance;

        /// <summary>Raised when the state, the account or the last error changed.</summary>
        public static event Action Changed;

        /// <summary>Raised with the type and body of a push. All handlers share the reader, so read only the types you handle.</summary>
        public static event Action<ushort, WireReader> PushReceived;

        OnlineConnection connection;
        TaskCompletionSource<bool> attempt;
        int generation;
        OnlineState state;
        string lastError;
        Account account;
        string ipCountry;
        string serverVersion;
        ushort udpPort;
        OnlineEndpoint endpoint;
        string endpointError;
        StoredSessions store;
        int buildNumber;
        bool wanted;
        int failures;
        float retryAt = -1f;
        DisconnectPush closing;

        static OnlineService Instance
        {
            get
            {
                if (instance == null)
                {
                    var root = GameRoot.Instance;
                    if (root == null) return null;
                    instance = root.GetComponent<OnlineService>();
                    if (instance == null) instance = root.gameObject.AddComponent<OnlineService>();
                }
                return instance;
            }
        }

        public static OnlineState State => Instance != null ? instance.state : OnlineState.Offline;

        /// <summary>Message for the player about the last failed connection or login, null if nothing failed.</summary>
        public static string LastError => Instance != null ? instance.lastError : null;

        /// <summary>The logged-in account, null when logged out.</summary>
        public static Account Account => Instance != null && instance.state == OnlineState.LoggedIn ? instance.account : null;

        public static bool IsLoggedIn => Account != null;
        public static bool IsModerator => Account?.IsModerator ?? false;

        /// <summary>Name of the logged-in account or of the stored session, null if there is neither.</summary>
        public static string Username
        {
            get
            {
                var s = Instance;
                if (s == null) return null;
                if (s.state == OnlineState.LoggedIn) return s.account.username;
                return s.endpoint != null ? s.store.Find(s.endpoint.Text)?.username : null;
            }
        }

        /// <summary>Country the server detected from the registration IP address, null if it is not known here.</summary>
        public static string IpCountry => Instance != null ? instance.ipCountry : null;

        /// <summary>Address of the server in use, or the text as entered if it is not valid.</summary>
        public static string EndpointText => Instance == null ? "" : instance.endpoint != null ? instance.endpoint.Text : instance.ConfiguredText;
        internal static OnlineEndpoint Endpoint => Instance != null ? instance.endpoint : null;

        /// <summary>Why the server address is not valid, null if it is.</summary>
        public static string EndpointError => Instance != null ? instance.endpointError : null;

        public static bool Encrypted => Instance != null && instance.connection != null && instance.connection.Tls;

        /// <summary>Seconds until the next attempt to reconnect, 0 if none is scheduled.</summary>
        public static float RetryIn => Instance != null && instance.retryAt >= 0f ? Mathf.Max(0f, instance.retryAt - Time.realtimeSinceStartup) : 0f;

        /// <summary>Connects if there is no connection, and reconnects from now on when it is lost.</summary>
        public static void Connect()
        {
            var s = Instance;
            if (s == null) return;
            s.wanted = true;
            if (s.state == OnlineState.Offline) s.StartAttempt();
        }

        /// <summary>Saves another server address and connects to it. An empty one returns to the default server.</summary>
        public static void SetServer(string text)
        {
            var s = Instance;
            if (s == null) return;
            var root = GameRoot.Instance;
            root.Settings.onlineServer = (text ?? "").Trim();
            s.UseConfiguredEndpoint(false);
            if (!RaceTelemetry.Enabled) RaceTelemetry.Disable(root.Settings);
            root.SaveSettings();
        }

        /// <summary>Creates an account, logs in and stores the session.</summary>
        public static Awaitable<OnlineResult> Register(string username, string password) =>
            SessionRequest(MessageType.Register, new CredentialsRequest { username = username, password = password }.Write);

        /// <summary>Logs in and stores the session.</summary>
        public static Awaitable<OnlineResult> Login(string username, string password) =>
            SessionRequest(MessageType.Login, new CredentialsRequest { username = username, password = password }.Write);

        /// <summary>Logs out and removes the stored session, even while offline. The connection stays open.</summary>
        public static async Awaitable<OnlineResult> Logout()
        {
            var s = Instance;
            if (s == null) return OnlineResult.Failed("The game is shutting down.");
            if (s.endpoint != null) s.store.Remove(s.endpoint.Text);
            var wasLoggedIn = s.state == OnlineState.LoggedIn;
            s.account = null;
            s.ipCountry = null;
            if (wasLoggedIn) s.SetState(OnlineState.Connected);
            if (s.connection != null) s.connection.LoggedIn = false;
            s.lastError = null;
            Changed?.Invoke();
            if (!wasLoggedIn) return OnlineResult.Success;
            try
            {
                var r = await RequestAsync(MessageType.Logout, null);
                return new OnlineResult(r.status, r.message);
            }
            catch (OnlineException e)
            {
                return OnlineResult.Failed(e.Message);
            }
        }

        /// <summary>Sets the account's country. An empty code returns to the one detected from the IP address.</summary>
        public static async Awaitable<OnlineResult> SetCountry(string country)
        {
            var s = Instance;
            if (s == null || s.state != OnlineState.LoggedIn) return OnlineResult.Failed("Log in first.");
            try
            {
                var r = await RequestAsync(MessageType.SetCountry, new SetCountryRequest { country = (country ?? "").ToUpperInvariant() }.Write);
                if (!r.Ok) return new OnlineResult(r.status, r.message);
                s.UpdateAccount(Account.Read(r.body));
                return OnlineResult.Success;
            }
            catch (OnlineException e)
            {
                return OnlineResult.Failed(e.Message);
            }
            catch (WireFormatException)
            {
                return OnlineResult.Failed(MalformedAnswer);
            }
        }

        /// <summary>Sends a request and waits for the response. Throws an <see cref="OnlineException"/> without a connection or an answer.</summary>
        public static Task<OnlineConnection.Response> RequestAsync(ushort type, Action<WireWriter> body, TimeSpan? timeout = null)
        {
            var s = Instance;
            var c = s != null && s.state >= OnlineState.Connected ? s.connection : null;
            if (c == null || !c.IsOpen) return Task.FromException<OnlineConnection.Response>(new OnlineException("Not connected to the server."));
            return c.RequestAsync(type, body, timeout ?? RequestTimeout);
        }

        const string MalformedAnswer = "The server sent a malformed answer.";

        static async Awaitable<OnlineResult> SessionRequest(ushort type, Action<WireWriter> body)
        {
            var s = Instance;
            if (s == null) return OnlineResult.Failed("The game is shutting down.");
            var error = await s.EnsureConnectedAsync();
            if (error != null) return OnlineResult.Failed(error);
            try
            {
                var r = await RequestAsync(type, body);
                if (!r.Ok) return new OnlineResult(r.status, r.message);
                s.ApplySession(Session.Read(r.body));
                return OnlineResult.Success;
            }
            catch (OnlineException e)
            {
                return OnlineResult.Failed(e.Message);
            }
            catch (WireFormatException)
            {
                return OnlineResult.Failed(MalformedAnswer);
            }
        }

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }
            instance = this;
            buildNumber = BuildInfo.Number;
            store = StoredSessions.Load();
            UseConfiguredEndpoint(true);
        }

        void Update()
        {
            Pump();
            if (wanted && state == OnlineState.Offline && retryAt >= 0f && Time.realtimeSinceStartup >= retryAt) StartAttempt();
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
            Shutdown();
        }

        void OnApplicationQuit() => Shutdown();

        void Shutdown()
        {
            generation++;
            wanted = false;
            retryAt = -1f;
            DropConnection();
            attempt?.TrySetResult(false);
            attempt = null;
        }

        string ConfiguredText => OnlineEndpoint.ConfiguredText(GameRoot.Instance != null ? GameRoot.Instance.Settings.onlineServer : "", buildNumber);

        void UseConfiguredEndpoint(bool startup)
        {
            OnlineEndpoint.TryParse(ConfiguredText, out var next, out endpointError);
            if (!startup && Equals(next, endpoint))
            {
                Changed?.Invoke();
                return;
            }
            generation++;
            DropConnection();
            attempt?.TrySetResult(false);
            attempt = null;
            endpoint = next;
            account = null;
            ipCountry = null;
            failures = 0;
            retryAt = -1f;
            lastError = endpointError;
            state = OnlineState.Offline;
            if (endpoint != null && store.Find(endpoint.Text) != null) wanted = true;
            if (wanted && endpoint != null) StartAttempt();
            else Changed?.Invoke();
        }

        void SetState(OnlineState next)
        {
            state = next;
            Changed?.Invoke();
        }

        void DropConnection()
        {
            connection?.Dispose();
            connection = null;
            closing = null;
        }

        async Awaitable<string> EnsureConnectedAsync()
        {
            wanted = true;
            if (state >= OnlineState.Connected && connection != null && connection.IsOpen) return null;
            if (endpoint == null) return endpointError;
            if (attempt == null) StartAttempt();
            var current = attempt;
            if (current != null) await current.Task;
            return state >= OnlineState.Connected ? null : lastError ?? "Not connected to the server.";
        }

        void StartAttempt()
        {
            if (attempt != null) return;
            retryAt = -1f;
            if (endpoint == null)
            {
                lastError = endpointError;
                Changed?.Invoke();
                return;
            }
            attempt = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            RunAttemptAsync(++generation, attempt).LogExceptionsAndForget();
        }

        async Awaitable RunAttemptAsync(int gen, TaskCompletionSource<bool> done)
        {
            try
            {
                await ConnectAndGreetAsync(gen);
            }
            finally
            {
                if (attempt == done) attempt = null;
                done.TrySetResult(state >= OnlineState.Connected);
            }
        }

        internal static HelloRequest Greeting() => new()
        {
            gameCommit = BuildInfo.Commit, gameBuild = BuildInfo.Number, rulesVersion = RulesVersion.Current,
            modApi = ModSdk.ApiLevel, platform = Application.platform.ToString(),
        };

        async Awaitable ConnectAndGreetAsync(int gen)
        {
            lastError = null;
            SetState(OnlineState.Connecting);
            OnlineConnection c;
            try
            {
                c = await OnlineConnection.ConnectAsync(endpoint, ConnectTimeout, destroyCancellationToken);
            }
            catch (OnlineException e)
            {
                if (gen == generation) Fail(e.Message, !e.Permanent);
                return;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            if (gen != generation)
            {
                c.Dispose();
                return;
            }
            connection = c;
            closing = null;
            try
            {
                var r = await c.RequestAsync(MessageType.Hello, Greeting().Write, RequestTimeout);
                if (gen != generation) return;
                if (!r.Ok)
                {
                    Fail(Message(r, "The server refused the connection."), r.status != Status.VersionMismatch);
                    return;
                }
                var ok = HelloOk.Read(r.body);
                serverVersion = ok.serverVersion;
                udpPort = ok.udpPort;
                failures = 0;
                Debug.Log($"[Online] Connected to {endpoint.Text} ({(c.Tls ? "TLS" : "plaintext")}), server {serverVersion}.");
                SetState(OnlineState.Connected);
                await ResumeAsync(gen, c);
            }
            catch (OnlineException e)
            {
                if (gen == generation) Fail(e.Message, true);
            }
            catch (WireFormatException)
            {
                if (gen == generation) Fail(MalformedAnswer, true);
            }
        }

        async Awaitable ResumeAsync(int gen, OnlineConnection c)
        {
            var stored = store.Find(endpoint.Text);
            if (stored == null) return;
            var r = await c.RequestAsync(MessageType.Resume, new ResumeRequest { token = stored.token }.Write, RequestTimeout);
            if (gen != generation) return;
            if (r.Ok)
            {
                ApplySession(Session.Read(r.body));
                return;
            }
            if (r.status == Status.SessionInvalid || r.status == Status.AccountDisabled)
            {
                SessionRevoked(Message(r, "Your session ended. Log in again."));
                return;
            }
            lastError = Message(r, "Could not resume the session.");
            Changed?.Invoke();
        }

        void SessionRevoked(string message)
        {
            if (endpoint != null) store.Remove(endpoint.Text);
            wanted = false;
            retryAt = -1f;
            account = null;
            ipCountry = null;
            if (connection != null) connection.LoggedIn = false;
            lastError = message;
            if (state == OnlineState.LoggedIn) state = OnlineState.Connected;
            Changed?.Invoke();
        }

        void ApplySession(Session session)
        {
            if (endpoint != null) store.Put(endpoint.Text, session);
            if (connection != null) connection.LoggedIn = true;
            lastError = null;
            account = null;
            SetAccount(session.account);
            if (state != OnlineState.LoggedIn) SetState(OnlineState.LoggedIn);
        }

        void SetAccount(Account next)
        {
            account = next;
            if (next.countryFromIp) ipCountry = next.country;
            Changed?.Invoke();
        }

        void UpdateAccount(Account next)
        {
            if (state != OnlineState.LoggedIn || account == null || account.id != next.id) return;
            if (endpoint != null) store.SetUsername(endpoint.Text, next.username);
            SetAccount(next);
        }

        void Fail(string reason, bool retry)
        {
            DropConnection();
            account = null;
            lastError = reason;
            if (retry && wanted)
            {
                retryAt = Time.realtimeSinceStartup + BackoffSeconds[Mathf.Min(failures, BackoffSeconds.Length - 1)];
                failures++;
            }
            else
            {
                retryAt = -1f;
                if (!retry) wanted = false;
            }
            Debug.Log($"[Online] {reason}{(retryAt >= 0f ? $" Retrying in {RetryIn:0} s." : "")}");
            SetState(OnlineState.Offline);
        }

        void Pump()
        {
            while (connection != null && connection.TryDequeue(out var item))
            {
                if (item.closed)
                {
                    Closed(item.reason);
                    return;
                }
                if (item.type == PushType.Disconnect)
                {
                    try
                    {
                        closing = DisconnectPush.Read(item.body);
                    }
                    catch (WireFormatException)
                    {
                        Debug.LogWarning("[Online] Malformed Disconnect push.");
                    }
                    continue;
                }
                if (item.type == PushType.AccountUpdated)
                {
                    try
                    {
                        UpdateAccount(Account.Read(item.body));
                    }
                    catch (WireFormatException)
                    {
                        Debug.LogWarning("[Online] Malformed AccountUpdated push.");
                    }
                    continue;
                }
                PushReceived?.Invoke(item.type, item.body);
            }
        }

        void Closed(string reason)
        {
            var notice = closing;
            if (notice != null && (notice.status == Status.SessionInvalid || notice.status == Status.AccountDisabled))
            {
                SessionRevoked(string.IsNullOrEmpty(notice.message) ? "Your session ended. Log in again." : notice.message);
                Fail(lastError, false);
                return;
            }
            Fail(notice != null && !string.IsNullOrEmpty(notice.message) ? notice.message : reason, true);
        }

        static string Message(OnlineConnection.Response r, string fallback) => string.IsNullOrEmpty(r.message) ? fallback : r.message;
    }
}
