using MHK.Core;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>Updates <see cref="OnlineLobby"/> and <see cref="JoinLinks"/> every frame. It adds itself to the <see cref="GameRoot"/>.</summary>
    sealed class OnlineLobbyHost : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Attach()
        {
            var root = GameRoot.Instance;
            if (root != null && !root.TryGetComponent<OnlineLobbyHost>(out _)) root.gameObject.AddComponent<OnlineLobbyHost>();
        }

        void OnEnable() => OnlineService.PushReceived += OnPush;

        void OnDisable() => OnlineService.PushReceived -= OnPush;

        static void OnPush(ushort type, WireReader body)
        {
            if (type is >= LobbyPushType.LobbyState and <= LobbyPushType.SoloRaceJoinWaiting or LobbyPushType.RaceResults) OnlineLobby.OnPush(type, body);
        }

        void Update()
        {
            OnlineLobby.Tick();
            JoinLinks.Pump();
        }

        void OnDestroy()
        {
            JoinLinks.StopListening();
            OnlineLobby.StopRunningInBackground();
        }

        void OnApplicationQuit() => OnlineLobby.StopRunningInBackground();
    }
}
