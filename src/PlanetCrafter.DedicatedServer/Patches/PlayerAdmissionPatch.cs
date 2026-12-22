using HarmonyLib;
using PlanetCrafter.DedicatedServer.Security;
using SpaceCraft;
using Unity.Netcode;

namespace PlanetCrafter.DedicatedServer.Patches;

/// <summary>
/// Refuses players whose name is not on the server's list of allowed players, as soon as their game
/// reports the name.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> the game lets in everybody who connects. The player's name arrives only after the player
/// object has spawned, with <c>PlayerMainController.PlayerReadyServerRpc</c>; in that RPC the server looks
/// up or creates the player's character and sends it to the player.
/// </para>
/// <para>
/// <b>How:</b> this prefix runs before every other patch of the RPC (<see cref="PlayerIdentityPatch"/>). It
/// hands the name to the <see cref="AdmissionGate"/>. For a name that is not listed it skips the original
/// method, so the game creates no character, inventory or stored state for the player, and the gate removes
/// the player in the next frame. The hidden host (sender <see cref="NetworkManager.ServerClientId"/>) is not
/// checked.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> check the player in <c>SessionController.ApprovalCheck</c>, by a
/// platform account the server can verify (for example a Steam auth ticket) instead of a name the player
/// chooses.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(PlayerMainController), "PlayerReadyServerRpc")]
internal static class PlayerAdmissionPatch
{
    /// <summary>
    /// Checks the reported name before the game sets up the player.
    /// </summary>
    /// <param name="__instance">The player object.</param>
    /// <param name="playerName">The name the client reported.</param>
    /// <param name="rpcParams">RPC metadata, including the sender's client id.</param>
    /// <returns><c>false</c> to skip the game's player setup for a refused player.</returns>
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(PlayerMainController __instance, string playerName, RpcParams rpcParams)
    {
        AdmissionGate gate = AdmissionGate.Current;
        ulong sender = rpcParams.Receive.SenderClientId;
        if (gate == null || !__instance.IsServer || sender == NetworkManager.ServerClientId)
        {
            return true;
        }

        return gate.OnPlayerReady(sender, playerName);
    }
}
