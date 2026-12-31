using System;
using System.Collections.Generic;
using MHK.Core;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>The player's login sessions, one per server. They are stored as JSON, so the fields must keep their names.</summary>
    [Serializable]
    public sealed class StoredSessions
    {
        public const string File = "account.json";

        [Serializable]
        public sealed class Entry
        {
            [Tooltip("Address of the server this session belongs to.")]
            public string endpoint = "";
            [Tooltip("Token that logs the account in again.")]
            public string token = "";
            [Tooltip("When the session expires, in Unix milliseconds. Every login extends it.")]
            public long expires;
            [Tooltip("Username to show while the game logs in again.")]
            public string username = "";
        }

        public List<Entry> sessions = new();

        public static StoredSessions Load()
        {
            var store = JsonStore.Load<StoredSessions>(File);
            store.sessions ??= new List<Entry>();
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            store.sessions.RemoveAll(e => e == null || string.IsNullOrEmpty(e.token) || e.expires <= now);
            store.MoveFormerServer();
            return store;
        }

        /// <summary>
        /// Moves the session from the former address of the release server to the current one, unless that has its own. The
        /// former one is dropped then, so it can't come back after a logout.
        /// </summary>
        void MoveFormerServer()
        {
            foreach (var e in sessions)
                if (OnlineEndpoint.IsFormerServer(e.endpoint) && Find(OnlineEndpoint.ReleaseServer) == null) e.endpoint = OnlineEndpoint.ReleaseServer;
            sessions.RemoveAll(e => OnlineEndpoint.IsFormerServer(e.endpoint));
        }

        public void Save() => JsonStore.Save(File, this);

        /// <summary>Returns the session for a server, null if there is none or it expired.</summary>
        public Entry Find(string endpoint)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            foreach (var e in sessions)
                if (e.endpoint == endpoint && e.expires > now) return e;
            return null;
        }

        /// <summary>Replaces the session for a server and saves.</summary>
        public void Put(string endpoint, Session session)
        {
            var entry = Find(endpoint);
            if (entry == null)
            {
                sessions.RemoveAll(e => e.endpoint == endpoint);
                entry = new Entry { endpoint = endpoint };
                sessions.Add(entry);
            }
            entry.token = session.token;
            entry.expires = session.expires.ToUnixTimeMilliseconds();
            entry.username = session.account.username;
            Save();
        }

        /// <summary>Updates the stored name after the account was renamed, and saves.</summary>
        public void SetUsername(string endpoint, string username)
        {
            var entry = Find(endpoint);
            if (entry == null || entry.username == username) return;
            entry.username = username;
            Save();
        }

        /// <summary>Removes the session for a server and saves.</summary>
        public void Remove(string endpoint)
        {
            if (sessions.RemoveAll(e => e.endpoint == endpoint) > 0) Save();
        }
    }
}
