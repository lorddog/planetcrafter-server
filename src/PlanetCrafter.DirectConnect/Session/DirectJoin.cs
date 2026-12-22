using SpaceCraft;
using UnityEngine;

namespace PlanetCrafter.DirectConnect.Session;

/// <summary>
/// Joins a server by address without user interaction (launch option <c>-connect</c>).
/// </summary>
/// <remarks>
/// <para>
/// Fills in the game's own direct-IP dialog (<see cref="MultiplayerMenu"/>) and calls its
/// <see cref="MultiplayerMenu.Join"/>, exactly as if the player had typed the values and pressed
/// "Join". The automatic join therefore takes the same path as a manual one, including
/// <see cref="Patches.MultiplayerMenuJoinPatch"/>.
/// </para>
/// <para>
/// If the dialog is not found, the same steps are done directly: set the local player name, the
/// server address and session id 0 (direct-IP hosts always use 0), then start the main scene without
/// a save file, which makes the session controller start a client.
/// </para>
/// </remarks>
internal static class DirectJoin
{
    /// <summary>
    /// Starts a direct-IP client session.
    /// </summary>
    /// <param name="address">Server address, optionally with <c>:port</c>.</param>
    /// <param name="playerName">Name of the local player on the server (GOG version; the Steam version uses the persona name).</param>
    /// <returns><c>false</c> if the game's save handler is not available yet.</returns>
    public static bool Start(string address, string playerName)
    {
        var savedDataHandler = Managers.GetManager<SavedDataHandler>();
        if (savedDataHandler == null)
        {
            return false;
        }

        var menu = Object.FindAnyObjectByType<MultiplayerMenu>(FindObjectsInactive.Include);
        if (menu != null && menu.playerName != null && menu.server != null)
        {
            DirectConnectPlugin.Log.LogInfo($"Joining {address} as '{playerName}' through the direct-IP dialog.");
            menu.playerName.text = playerName;
            menu.server.text = address;
            menu.Join();
            return true;
        }

        DirectConnectPlugin.Log.LogInfo($"Joining {address} as '{playerName}' (direct-IP dialog not found).");
        savedDataHandler.localPlayerName = playerName;
        savedDataHandler.serverJoinAddress = address;
        savedDataHandler.sessionId = 0;
        DirectConnectRequest.Set();

        var saveFilesSelector = Object.FindAnyObjectByType<SaveFilesSelector>(FindObjectsInactive.Include);
        if (saveFilesSelector != null)
        {
            saveFilesSelector.SelectedSaveFile(string.Empty);
        }
        else
        {
            savedDataHandler.SetSaveFileName(string.Empty);
            SceneLoader.LoadScene(GameConfig.mainSceneName);
        }

        return true;
    }
}
