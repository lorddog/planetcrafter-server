using HarmonyLib;
using PlanetCrafter.DirectConnect.Session;
using SpaceCraft;

namespace PlanetCrafter.DirectConnect.Patches;

/// <summary>
/// Marks a join from the game's own direct-IP menu as direct-IP join.
/// </summary>
/// <remarks>
/// <see cref="MultiplayerMenu.Join"/> reads the player name and server address and starts the
/// client session. This prefix applies the same validity check as the game (both fields filled)
/// and sets <see cref="DirectConnectRequest"/>, so that <see cref="DirectIpBackendPatch"/> picks
/// the direct-IP backend for the session.
/// </remarks>
[HarmonyPatch(typeof(MultiplayerMenu), nameof(MultiplayerMenu.Join))]
internal static class MultiplayerMenuJoinPatch
{
    /// <summary>
    /// Flags the join before the game starts the session.
    /// </summary>
    /// <param name="__instance">The multiplayer menu.</param>
    [HarmonyPrefix]
    private static void Prefix(MultiplayerMenu __instance)
    {
        if (!string.IsNullOrEmpty(__instance.playerName.text) && !string.IsNullOrEmpty(__instance.server.text.Trim()))
        {
            DirectConnectRequest.Set();
        }
    }
}
