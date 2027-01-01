using System;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>Starts the game and opens the main menu. With -race and a track id on the command line it starts a race.</summary>
    public class BootLoader : MonoBehaviour
    {
        [Tooltip("Scene to open after the start.")]
        [SerializeField] string nextScene = SceneFlow.MainMenu;
        [Tooltip("Shortest time in seconds the boot scene stays visible.")]
        [SerializeField] float minimumSeconds = 0.5f;

        async Awaitable Start()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            var t = Time.realtimeSinceStartup;
            var root = GameRoot.Instance;
            while (Time.realtimeSinceStartup - t < minimumSeconds) await Awaitable.NextFrameAsync(destroyCancellationToken);
            if (!TryStartQuickRace(root)) SceneFlow.Load(nextScene);
        }

        static bool TryStartQuickRace(GameRoot root)
        {
            var trackId = CommandLine.Value("-race");
            if (trackId == null) return false;
            var opponents = CommandLine.TryInt("-opponents", out var n) ? n : GameSession.DefaultOpponents;
            var session = GameSession.CreateQuickRace(root.Content, trackId, opponents);
            session.variants.Add(CommandLine.Value("-variant") ?? "");
            if (Enum.TryParse<GameMode>(CommandLine.Value("-mode"), true, out var mode)) session.mode = mode;
            if (Enum.TryParse<Difficulty>(CommandLine.Value("-difficulty"), true, out var difficulty)) session.difficulty = difficulty;
            SceneFlow.StartSession(session);
            return true;
        }
    }
}
