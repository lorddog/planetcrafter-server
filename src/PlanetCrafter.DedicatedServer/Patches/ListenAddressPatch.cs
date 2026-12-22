using HarmonyLib;
using SpaceCraft;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

namespace PlanetCrafter.DedicatedServer.Patches;

/// <summary>
/// Makes the direct-IP host listen on a configurable address instead of the loopback interface.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> <see cref="UnityTransportNetworkBackend.StartHostAsync"/> only sets
/// <c>ConnectionData.Port</c>. When <c>ConnectionData.ServerListenAddress</c> is empty,
/// <see cref="UnityTransport"/> listens on <c>127.0.0.1</c>, so a dedicated server would
/// not be reachable from other machines.
/// </para>
/// <para>
/// <b>How:</b> the session controller calls
/// <see cref="UnityTransportNetworkBackend.ConfigureNetworkManager"/> before starting the host.
/// This postfix sets the listen address on the transport at that point.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> add a <c>listenAddress</c> field to
/// <c>ServerConfiguration</c> (Server.conf) and apply it in <c>StartHostAsync</c> together
/// with the port, e.g. via <c>UnityTransport.SetConnectionData(address, port, listenAddress)</c>.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(UnityTransportNetworkBackend), nameof(UnityTransportNetworkBackend.ConfigureNetworkManager))]
internal static class ListenAddressPatch
{
    /// <summary>
    /// Address the server should listen on. The patch does nothing while this is <c>null</c>.
    /// </summary>
    public static string ListenAddress { get; set; }

    /// <summary>
    /// Applies <see cref="ListenAddress"/> to the network manager's <see cref="UnityTransport"/>.
    /// </summary>
    /// <param name="networkManager">The network manager that is about to start.</param>
    [HarmonyPostfix]
    private static void Postfix(NetworkManager networkManager)
    {
        if (string.IsNullOrEmpty(ListenAddress) || networkManager == null)
        {
            return;
        }

        var transport = networkManager.GetComponent<UnityTransport>();
        if (transport == null)
        {
            DedicatedServerPlugin.Log.LogWarning("UnityTransport not found; listen address not applied.");
            return;
        }

        transport.ConnectionData.ServerListenAddress = ListenAddress;
        DedicatedServerPlugin.Log.LogInfo($"UnityTransport listen address set to {ListenAddress}.");
    }
}
