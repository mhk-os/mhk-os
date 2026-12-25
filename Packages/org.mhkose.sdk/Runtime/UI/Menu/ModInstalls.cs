using System;
using MHK.Core;
using MHK.Modding;
using UnityEngine;

namespace MHK.UI
{
    /// <summary>Starts mod and asset pack downloads from the menu. They keep running when their screen closes.</summary>
    public static class ModInstalls
    {
        /// <summary>Adds the repository to the list if needed. Returns false if the install failed or was paused.</summary>
        public static async Awaitable<bool> InstallAsync(string repo)
        {
            try
            {
                return await ModSources.AddAndInstallAsync(repo, GameRoot.Instance.destroyCancellationToken);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            return false;
        }

        /// <summary>Also saves the settings. A player in an online lobby returns to the lobby page.</summary>
        public static void ReloadContent()
        {
            GameRoot.Instance.SaveSettings();
            if (MHK.Online.OnlineLobby.InLobby) MenuFlow.OpenOnStart = typeof(LobbyScreen);
            SceneFlow.ReloadContent();
        }
    }
}
