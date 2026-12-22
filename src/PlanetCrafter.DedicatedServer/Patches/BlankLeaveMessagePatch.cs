using HarmonyLib;
using SpaceCraft;

namespace PlanetCrafter.DedicatedServer.Patches;

/// <summary>
/// Suppresses the chat message "... left the game" for a player who never finished joining.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> the server announces every player object that despawns
/// (<c>PlayerMainController.OnNetworkDespawn</c> calls <c>ChatHandler.DispatchServicePlayerLeftMessage</c>
/// with the player's name), also the object of a player whose name never arrived. Everybody then reads
/// " left the game" without a name. That happens to every player the server refuses (not on the list of
/// allowed players, or no name within the join time; see <see cref="Security.AdmissionGate"/>), and in the
/// game itself whenever a join breaks off before the player has spawned.
/// </para>
/// <para>
/// <b>How:</b> a prefix on the client RPC that carries the message skips it when the name is empty. The
/// RPC is patched rather than <c>DispatchServicePlayerLeftMessage</c>, which is small enough for the JIT
/// to inline into its caller, where a patch would never run.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> in <c>PlayerMainController.OnNetworkDespawn</c>, announce only
/// players who have joined (whose <c>PlayerReadyServerRpc</c> has run).
/// </para>
/// </remarks>
[HarmonyPatch(typeof(ChatHandler), "ReceiveServicePlayerLeftMessageClientRpc")]
internal static class BlankLeaveMessagePatch
{
    /// <summary>
    /// Skips the message for a player without a name.
    /// </summary>
    /// <param name="playerName">The name of the player who left.</param>
    /// <returns><c>false</c> to skip the message.</returns>
    [HarmonyPrefix]
    private static bool Prefix(string playerName)
    {
        return !string.IsNullOrEmpty(playerName);
    }
}
