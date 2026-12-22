using System.Linq;
using System.Text;
using HarmonyLib;
using PlanetCrafter.DirectConnect.Dlc;
using PlanetCrafter.Shared;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

namespace PlanetCrafter.DirectConnect.Patches;

/// <summary>
/// Tells the server which DLC planets the player's own game considers purchased.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> a dedicated server has no Steam or GOG account, so it cannot check DLC ownership itself.
/// In regular multiplayer the host's purchase unlocks a DLC planet for everybody; on a dedicated server
/// a player who owns the DLC has to vouch for it instead.
/// </para>
/// <para>
/// <b>How:</b> right before a direct-IP client connects, this prefix appends the DLC field
/// (<see cref="ConnectionPayload"/>) to the connection data that
/// <c>UnityTransportNetworkBackend.StartClientAsync</c> has prepared. The list comes from the game's own
/// purchase check (<see cref="DlcOwnership"/>). Hosts without the server plugin ignore the field.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> a platform-verified entitlement (for example a Steam auth ticket
/// that the server checks with <c>UserHasLicenseForApp</c>) sent during connection approval.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(NetworkManager), nameof(NetworkManager.StartClient))]
internal static class DlcReportPatch
{
    /// <summary>
    /// Appends the DLC field to the connection data of direct-IP sessions.
    /// </summary>
    /// <param name="__instance">The network manager that is about to connect.</param>
    [HarmonyPrefix]
    private static void Prefix(NetworkManager __instance)
    {
        if (!(__instance.NetworkConfig?.NetworkTransport is UnityTransport))
        {
            return;
        }

        string[] ownedPlanets = DlcOwnership.GetDlcPlanets()
            .Where(dlc => dlc.Value)
            .Select(dlc => dlc.Key)
            .ToArray();

        byte[] data = __instance.NetworkConfig.ConnectionData ?? new byte[0];
        string payload = ConnectionPayload.AppendDlc(Encoding.ASCII.GetString(data), ownedPlanets);
        __instance.NetworkConfig.ConnectionData = Encoding.ASCII.GetBytes(payload);

        DirectConnectPlugin.Log.LogInfo(
            $"Reporting purchased DLC planets to the server: {(ownedPlanets.Length == 0 ? "none" : string.Join(", ", ownedPlanets))}.");
    }
}
