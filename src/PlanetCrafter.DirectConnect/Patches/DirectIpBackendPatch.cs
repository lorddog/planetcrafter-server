using HarmonyLib;
using PlanetCrafter.DirectConnect.Session;
using SpaceCraft;

namespace PlanetCrafter.DirectConnect.Patches;

/// <summary>
/// Uses the direct-IP network backend for direct-IP joins, also in the Steam version.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> <see cref="NetworkBackendProvider.PrepareBackend"/> picks the platform backend for
/// every online session. In the Steam version that is <see cref="SteamNetworkBackend"/>, which
/// connects to a Steam ID (<c>SavedDataHandler.hostId</c>) and ignores the IP address entered in the
/// multiplayer menu. A Steam player therefore cannot join a server by IP address, while a GOG player
/// can (GOG uses <see cref="UnityTransportNetworkBackend"/>).
/// </para>
/// <para>
/// <b>How:</b> when the player requested a direct-IP join (<see cref="DirectConnectRequest"/>), this
/// prefix returns the game's <see cref="UnityTransportNetworkBackend"/> instead of the platform
/// backend. Steam itself stays initialized, so achievements and DLC detection keep working.
/// </para>
/// <para>
/// Marking the join as offline (<c>SavedDataHandler.onlineGame = false</c>) would also select this
/// backend, but it hides the player list in the pause menu (<c>PlayersPanel</c>) and skips the player
/// profiles (<c>PlayersProfileDataManager</c>). With this patch a Steam player's session looks exactly
/// like a GOG player's: online, with the direct-IP backend.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> let <c>MultiplayerMenu.Join</c> mark the session as a
/// direct-IP join and let <c>PrepareBackend</c> return <see cref="UnityTransportNetworkBackend"/> for it,
/// independent of the platform.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(NetworkBackendProvider), nameof(NetworkBackendProvider.PrepareBackend))]
internal static class DirectIpBackendPatch
{
    private static readonly AccessTools.FieldRef<INetworkBackend> ActiveBackendRef =
        AccessTools.StaticFieldRefAccess<INetworkBackend>(AccessTools.Field(typeof(NetworkBackendProvider), "_activeBackend"));

    /// <summary>
    /// Returns the direct-IP backend for a pending direct-IP join.
    /// </summary>
    /// <param name="__result">The backend the session controller will use.</param>
    /// <returns><c>false</c> to skip the original method when the direct-IP backend was chosen.</returns>
    [HarmonyPrefix]
    private static bool Prefix(ref INetworkBackend __result)
    {
        if (!DirectConnectRequest.Consume())
        {
            return true;
        }

        INetworkBackend backend = NetworkBackendProvider.GetOfflineBackend();
        ActiveBackendRef() = backend;
        __result = backend;
        DirectConnectPlugin.Log.LogInfo($"Direct-IP join: using {backend.GetType().Name}.");
        return false;
    }
}
