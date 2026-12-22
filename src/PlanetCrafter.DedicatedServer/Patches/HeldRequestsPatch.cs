using System;
using System.Collections.Generic;
using HarmonyLib;
using PlanetCrafter.DedicatedServer.Security;
using SpaceCraft;
using Unity.Netcode;

namespace PlanetCrafter.DedicatedServer.Patches;

/// <summary>
/// Holds back the requests of players who have not been admitted yet (see <see cref="AdmissionGate"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> a player who has joined but not logged in yet must not change the world. Everything a
/// player does to the world reaches the server as an RPC to one of the game's network behaviours
/// (<c>InventoriesHandler</c>, <c>WorldObjectsHandler</c>, <c>ConstructibleProxy</c>, ... more than a hundred
/// RPC methods), so the server has to intercept RPCs as a whole, not method by method.
/// </para>
/// <para>
/// <b>How:</b> Netcode keeps the receive handler of every RPC in <c>NetworkBehaviour.__rpc_func_table</c>.
/// Each network behaviour type fills its entries through <c>__registerRpc</c> when its first object is
/// initialized, and <c>RpcMessageHelpers.Handle</c> looks the handler up there for every RPC that arrives. A
/// postfix on <c>__registerRpc</c> replaces the handler of every RPC that clients may call with a wrapper.
/// For a sender who must wait (<see cref="AdmissionGate.MustHold"/>) the wrapper copies the RPC's payload
/// and hands it to the gate instead of running the handler; the gate runs it later. Not held are the chat
/// (<c>ChatHandler.SendChatMessageServerRpc</c>, which carries the password) and the RPCs of the sender's
/// own character that change nothing but the character (the join, gauges and animation state; see
/// <see cref="IsOwnCharacterState"/>). RPCs only the server may call
/// (<see cref="RpcInvokePermission.Server"/>) are left alone: Netcode never runs them for a client.
/// </para>
/// <para>
/// The sender is taken from both parameter sets: Netcode fills <c>Server.Receive</c> for
/// <c>[ServerRpc]</c> methods and <c>Ext.Receive</c> for <c>[Rpc]</c> methods, and leaves the other at 0,
/// which is the server's own id.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> none in the RPC layer. With the admission check in
/// <c>SessionController.ApprovalCheck</c>, a player who may not join never gets to send RPCs.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(NetworkBehaviour), "__registerRpc",
    new[] { typeof(uint), typeof(NetworkBehaviour.RpcReceiveHandler), typeof(string), typeof(RpcInvokePermission) })]
internal static class HeldRequestsPatch
{
    /// <summary>The chat RPC, which must reach the password check.</summary>
    private const string ChatRpcName = "ChatHandler.SendChatMessageServerRpc";

    /// <summary>Netcode's table of RPC receive handlers, per network behaviour type and RPC hash.</summary>
    private static readonly Dictionary<Type, Dictionary<uint, NetworkBehaviour.RpcReceiveHandler>> HandlerTable =
        (Dictionary<Type, Dictionary<uint, NetworkBehaviour.RpcReceiveHandler>>)AccessTools
            .Field(typeof(NetworkBehaviour), "__rpc_func_table").GetValue(null);

    /// <summary>Number of RPC handlers replaced so far, for the log.</summary>
    public static int WrappedCount { get; private set; }

    /// <summary>
    /// Number of network behaviour types whose RPCs are registered. Read right after the patch is
    /// applied, it must be 0: the RPCs of earlier types would not be held.
    /// </summary>
    public static int RegisteredTypeCount => HandlerTable.Count;

    /// <summary>
    /// Replaces a just registered handler of a client-callable RPC with the holding wrapper.
    /// </summary>
    /// <param name="__instance">The network behaviour whose type registers its RPCs.</param>
    /// <param name="hash">The RPC's id.</param>
    /// <param name="handler">The generated receive handler.</param>
    /// <param name="rpcMethodName">The RPC method's name.</param>
    /// <param name="permission">Who may call the RPC.</param>
    [HarmonyPostfix]
    private static void Postfix(NetworkBehaviour __instance, uint hash, NetworkBehaviour.RpcReceiveHandler handler,
        string rpcMethodName, RpcInvokePermission permission)
    {
        if (permission == RpcInvokePermission.Server)
        {
            return;
        }

        Type type = __instance.GetType();
        HandlerTable[type][hash] = Wrap(handler, $"{type.Name}.{rpcMethodName}");
        WrappedCount++;
    }

    /// <summary>
    /// Creates the wrapper for one RPC handler.
    /// </summary>
    /// <param name="handler">The original receive handler.</param>
    /// <param name="name">Type and method name of the RPC.</param>
    /// <returns>The wrapper.</returns>
    private static NetworkBehaviour.RpcReceiveHandler Wrap(NetworkBehaviour.RpcReceiveHandler handler, string name)
    {
        bool isChat = name == ChatRpcName;
        return (behaviour, reader, parameters) =>
        {
            AdmissionGate gate = AdmissionGate.Current;
            if (gate != null && !isChat)
            {
                ulong sender = Math.Max(parameters.Server.Receive.SenderClientId, parameters.Ext.Receive.SenderClientId);
                if (gate.MustHold(sender) && !IsOwnCharacterState(behaviour, sender))
                {
                    gate.Hold(sender, new AdmissionGate.HeldRequest(behaviour, handler, reader, parameters, name));
                    return;
                }
            }

            handler(behaviour, reader, parameters);
        };
    }

    /// <summary>
    /// Returns whether the RPC only concerns the state of the sender's own character: the join
    /// (<see cref="PlayerMainController"/>), the gauges (<see cref="PlayerGaugesHandler"/>: oxygen, water,
    /// food, health) and the animation state others see (<see cref="PlayerShareState"/>: jumping, mining,
    /// building). Other RPCs on the player object are held: <c>PlayerStatus.HandleDyingConsequencesServerRpc</c>,
    /// for example, drops the character's items into the world and can close a portal.
    /// </summary>
    /// <param name="behaviour">The RPC's target.</param>
    /// <param name="sender">Netcode client id of the sender.</param>
    /// <returns><c>true</c> for an RPC on one of these components of the sender's player object.</returns>
    private static bool IsOwnCharacterState(NetworkBehaviour behaviour, ulong sender)
    {
        if (behaviour is not (PlayerMainController or PlayerGaugesHandler or PlayerShareState))
        {
            return false;
        }

        NetworkObject networkObject = behaviour.NetworkObject;
        return networkObject != null && networkObject.IsPlayerObject && networkObject.OwnerClientId == sender;
    }
}
