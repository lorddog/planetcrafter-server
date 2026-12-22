using HarmonyLib;
using PlanetCrafter.DedicatedServer.Security;
using SpaceCraft;
using Unity.Netcode;

namespace PlanetCrafter.DedicatedServer.Patches;

/// <summary>
/// Takes chat messages of players who have not given the server password yet as password attempts
/// and keeps them out of the chat.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> the game sends a chat message to the server (<c>ChatHandler.SendChatMessageServerRpc</c>),
/// which passes it to every player (<c>ReceiveChatMessageClientRpc</c>), the sender included. A password
/// typed into the chat must reach the server only.
/// </para>
/// <para>
/// <b>How:</b> this prefix runs when the RPC executes on the server. If the sender has not been admitted
/// yet (<see cref="AdmissionGate"/>), the original method, which would pass the message on, is skipped: a
/// player who is asked for the password (<see cref="PasswordGate"/>) has the message checked as password
/// attempt; the message of a player whose game has not reported the player name yet is dropped. Messages
/// of admitted players are untouched.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> a password in the connection payload (see
/// <see cref="PasswordGate"/>); no chat handling would be needed.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(ChatHandler), "SendChatMessageServerRpc")]
internal static class ChatPasswordPatch
{
    /// <summary>
    /// Hands the message of a player who has not logged in to the password gate.
    /// </summary>
    /// <param name="__instance">The chat handler.</param>
    /// <param name="message">The chat message.</param>
    /// <param name="rpcParams">RPC parameters with the sender.</param>
    /// <returns><c>false</c> to keep the message of a player who has not logged in out of the chat.</returns>
    [HarmonyPrefix]
    private static bool Prefix(ChatHandler __instance, string message, RpcParams rpcParams)
    {
        AdmissionGate admission = AdmissionGate.Current;
        ulong sender = rpcParams.Receive.SenderClientId;
        if (admission == null || !__instance.IsServer || !IsExecuting(__instance) || admission.IsAdmitted(sender))
        {
            return true;
        }

        PasswordGate.Current?.HandleChatMessage(sender, message);
        return false;
    }

    /// <summary>
    /// Returns whether the RPC is executing on this machine (as opposed to being sent from it).
    /// </summary>
    /// <param name="behaviour">The network behaviour.</param>
    /// <returns><c>true</c> in the execute stage.</returns>
    private static bool IsExecuting(NetworkBehaviour behaviour)
    {
        return Traverse.Create(behaviour).Field("__rpc_exec_stage").GetValue()?.ToString() == "Execute";
    }
}
