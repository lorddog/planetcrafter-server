using HarmonyLib;
using SpaceCraft;
using Unity.Netcode;

namespace PlanetCrafter.DedicatedServer.Patches;

/// <summary>
/// Hides the hidden host player's character from all players.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> the server keeps a host player in the world (see <c>docs/technical.md</c>, "The hidden host player").
/// Without this patch players see it standing at the starting point, where every new player arrives,
/// and bump into it.
/// </para>
/// <para>
/// <b>Why not move it away:</b> the game places a joining player at the host player's respawn point,
/// or at the host player's position if it has none (<c>PlayerMainController.PlayerReadyServerRpc</c>).
/// Moving the host player would move the arrival point of new players with it.
/// </para>
/// <para>
/// <b>How:</b> the game already hides players from each other through Netcode visibility when they are
/// far apart (<c>PlayersManager.Update</c> calls <see cref="NetworkObject.NetworkHide(ulong)"/> and
/// <see cref="NetworkObject.NetworkShow(ulong)"/>). This postfix makes that state permanent for the host
/// player: when it spawns, its <see cref="NetworkObject.CheckObjectVisibility"/> admits only the server.
/// </para>
/// <list type="bullet">
/// <item>Netcode does not send the object to joining players (connection approval asks the check), so
/// clients never create the character, its name tag or its map marker, and nothing collides with it.</item>
/// <item><c>PlayersManager.Update</c> keeps trying to show it to every player near it, once per frame;
/// <see cref="NetworkObject.NetworkShow(ulong)"/> refuses because of the check. Netcode would log that
/// as a warning at a verbose log level; with game 2.210 the log stays empty (tested).</item>
/// </list>
/// <para>
/// The host player stays where it is on the server, so the arrival point, the chat (server messages
/// name the server) and everything else that uses the host player keep working. On a player's machine
/// the game behaves as it does when the host is far away.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> a server-only mode (<c>NetworkManager.StartServer</c>) without a
/// player object; until then, the same visibility check on the dedicated host's player object and
/// <c>PlayersManager.Update</c> leaving that object alone.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(PlayerMainController), nameof(PlayerMainController.OnNetworkSpawn))]
internal static class HostPlayerVisibilityPatch
{
    /// <summary>Whether the host player is hidden from players. Set before the world loads.</summary>
    public static bool Enabled { get; set; }

    /// <summary>
    /// Restricts the visibility of the host player's character to the server when it spawns.
    /// </summary>
    /// <param name="__instance">The player that has spawned.</param>
    [HarmonyPostfix]
    private static void Postfix(PlayerMainController __instance)
    {
        if (!Enabled || !__instance.IsServer || !__instance.IsOwner)
        {
            return;
        }

        NetworkObject networkObject = __instance.NetworkObject;
        networkObject.CheckObjectVisibility = IsVisibleTo;

        // Players only join after the host player exists, but hide it from anyone who already sees it.
        foreach (ulong clientId in __instance.NetworkManager.ConnectedClientsIds)
        {
            if (clientId != NetworkManager.ServerClientId && networkObject.IsNetworkVisibleTo(clientId))
            {
                networkObject.NetworkHide(clientId);
            }
        }

        DedicatedServerPlugin.Log.LogInfo("The host player is hidden from players ([Server] HideHostPlayer).");
    }

    /// <summary>
    /// Visibility check of the host player's network object: only the server sees it.
    /// </summary>
    /// <param name="clientId">The client Netcode asks about.</param>
    /// <returns><c>true</c> for the server itself.</returns>
    private static bool IsVisibleTo(ulong clientId)
    {
        return clientId == NetworkManager.ServerClientId;
    }
}
