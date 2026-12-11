using System;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>
    /// First scene: initialises <see cref="GameRoot"/>, then opens the menu or a command-line quick race (<c>-race</c>,
    /// <c>-variant</c> (a variant key such as core.reverse+core.night), <c>-mode</c>, <c>-opponents</c>, <c>-difficulty</c>
    /// (the engine class, Easy for 50cc up to Extreme for 250cc)).
    /// </summary>
    public class BootLoader : MonoBehaviour
    {
        [Tooltip("Scene opened after booting (unless the command line starts a race).")]
        [SerializeField] string nextScene = SceneFlow.MainMenu;
        [Tooltip("Shortest time (s, real time) the boot scene stays up.")]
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
