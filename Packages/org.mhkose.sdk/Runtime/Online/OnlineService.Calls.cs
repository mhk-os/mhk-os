using System;
using System.Threading.Tasks;
using UnityEngine;

namespace MHK.Online
{
    public sealed partial class OnlineService
    {
        const string NotLoggedInMessage = "Log in on the Account screen first.";

        /// <summary>
        /// Sends a request and reads the answer, and connects first if needed. Failures come back as a result and are never
        /// thrown.
        /// </summary>
        internal static async Task<OnlineResult<T>> Call<T>(ushort type, Action<WireWriter> body, Func<WireReader, T> read, bool needsLogin,
            TimeSpan? timeout = null)
        {
            var s = Instance;
            if (s == null) return OnlineResult.Failed("The game is shutting down.");
            if (needsLogin && s.state != OnlineState.LoggedIn && Username == null) return new OnlineResult(Status.NotLoggedIn, NotLoggedInMessage);
            var error = await s.EnsureConnectedAsync();
            if (error != null) return OnlineResult.Failed(error);
            if (needsLogin && s.state != OnlineState.LoggedIn) return new OnlineResult(Status.NotLoggedIn, NotLoggedInMessage);
            try
            {
                var r = await RequestAsync(type, body, timeout);
                if (!r.Ok) return new OnlineResult(r.status, Message(r, $"The server refused the request ({r.status})."));
                return new OnlineResult<T>(OnlineResult.Success, read(r.body));
            }
            catch (OnlineException e)
            {
                return OnlineResult.Failed(e.Message);
            }
            catch (WireFormatException)
            {
                return OnlineResult.Failed(MalformedAnswer);
            }
            catch (ArgumentException e)
            {
                Debug.LogException(e);
                return OnlineResult.Failed(e.Message);
            }
        }

        /// <summary>Sends a request whose answer is empty.</summary>
        internal static async Task<OnlineResult> Call(ushort type, Action<WireWriter> body, bool needsLogin)
        {
            var r = await Call(type, body, _ => true, needsLogin);
            return r.result;
        }

        /// <summary>Waits until the stored session is logged in, for callers that need <see cref="Account"/> before their first request.</summary>
        internal static async Task<OnlineResult> EnsureLoggedIn()
        {
            var s = Instance;
            if (s == null) return OnlineResult.Failed("The game is shutting down.");
            if (s.state != OnlineState.LoggedIn && Username == null) return new OnlineResult(Status.NotLoggedIn, NotLoggedInMessage);
            var error = await s.EnsureConnectedAsync();
            if (error != null) return OnlineResult.Failed(error);
            return s.state == OnlineState.LoggedIn ? OnlineResult.Success : new OnlineResult(Status.NotLoggedIn, NotLoggedInMessage);
        }

        /// <summary>Removes the session here after the server ended it. The connection stays open.</summary>
        internal static void ForgetSession()
        {
            var s = Instance;
            if (s != null) s.SessionRevoked(null);
        }

        /// <summary>Updates the logged-in account and its stored name. Ignores other accounts.</summary>
        internal static void ApplyAccount(Account account)
        {
            var s = Instance;
            if (s != null) s.UpdateAccount(account);
        }
    }
}
