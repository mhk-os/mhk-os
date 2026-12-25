using System;
using System.Collections.Concurrent;
using MHK.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Application = UnityEngine.Application;

namespace MHK.Online
{
    /// <summary>
    /// Handles <c>mhkos://join/CODE</c> links, which join a room. They come from the operating system, the command line or
    /// a second instance of the game.
    /// </summary>
    public static partial class JoinLinks
    {
        public const string Scheme = "mhkos";
        const string Prefix = Scheme + "://join/";
        /// <summary>Characters in room codes, without the ones that look alike.</summary>
        public const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        public const int CodeLength = 6;
        /// <summary>Local port where a running desktop game receives links from other instances.</summary>
        public const int ForwardPort = 47350;

        [AutoStaticsCleanup] static readonly ConcurrentQueue<string> arrived = new();
        [AutoStaticsCleanup] static JoinLinkForwarder.Listener listener = null;

        /// <summary>Raised with the room code after a link was accepted.</summary>
        public static event Action<string> Opened;

        public static string Link(string code) => Prefix + code;

        /// <summary>Returns the code in upper case without spaces and hyphens, null if it is not a room code.</summary>
        public static string NormalizeCode(string code)
        {
            if (code == null) return null;
            var chars = new System.Text.StringBuilder(CodeLength);
            foreach (var c in code)
            {
                if (c == ' ' || c == '-') continue;
                var upper = char.ToUpperInvariant(c);
                if (CodeAlphabet.IndexOf(upper) < 0 || chars.Length == CodeLength) return null;
                chars.Append(upper);
            }
            return chars.Length == CodeLength ? chars.ToString() : null;
        }

        public static bool TryParse(string url, out string code)
        {
            code = null;
            if (string.IsNullOrEmpty(url)) return false;
            url = url.Trim();
            if (!url.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return false;
            var rest = url.Substring(Prefix.Length).TrimEnd('/');
            var query = rest.IndexOfAny(new[] { '?', '#' });
            if (query >= 0) rest = rest.Substring(0, query);
            code = NormalizeCode(rest);
            return code != null;
        }

        /// <summary>Opens the Online screen to join the link's room, right away or when the menu opens next. Returns false for other links.</summary>
        public static bool Handle(string url)
        {
            if (!TryParse(url, out var code))
            {
                if (!string.IsNullOrEmpty(url)) Debug.LogWarning($"[Online] Ignored link '{url}': not a room link.");
                return false;
            }
            Debug.Log($"[Online] Room link {code}.");
            OnlineLobby.PendingJoinCode = code;
            OnlineService.Connect();
            UI.OnlineScreen.OpenForLink();
            Opened?.Invoke(code);
            return true;
        }

        /// <summary>Returns the first link on the command line, null if there is none.</summary>
        public static string CommandLineLink()
        {
            foreach (var arg in Environment.GetCommandLineArgs())
                if (arg.StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase)) return arg;
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Startup()
        {
            Application.deepLinkActivated -= OnDeepLink;
            Application.deepLinkActivated += OnDeepLink;
            var link = CommandLineLink();
            if (string.IsNullOrEmpty(link)) link = Application.absoluteURL;
            if (Desktop)
            {
                if (!string.IsNullOrEmpty(link) && TryParse(link, out _) && JoinLinkForwarder.TryForward(link, ForwardPort))
                {
                    Debug.Log("[Online] The running game took the room link: quitting.");
                    Application.Quit();
                    return;
                }
                listener = JoinLinkForwarder.Listen(ForwardPort, arrived.Enqueue);
            }
            if (!string.IsNullOrEmpty(link)) arrived.Enqueue(link);
        }

        static bool Desktop => Application.platform is RuntimePlatform.WindowsPlayer or RuntimePlatform.LinuxPlayer or RuntimePlatform.OSXPlayer;

        static void OnDeepLink(string url) => arrived.Enqueue(url);

        /// <summary>Handles links that arrived on other threads. Called every frame.</summary>
        internal static void Pump()
        {
            if (arrived.IsEmpty || GameRoot.Instance == null || SceneFlow.Busy) return;
            while (arrived.TryDequeue(out var url)) Handle(url);
        }

        internal static void StopListening()
        {
            listener?.Dispose();
            listener = null;
        }
    }
}
