using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using PlanetCrafter.DedicatedServer.Players;
using PlanetCrafter.DedicatedServer.Security;
using SpaceCraft;
using Unity.Netcode;

namespace PlanetCrafter.DedicatedServer.Patches;

/// <summary>
/// Gives every player a stable identity on the dedicated server and keeps the hidden host away from
/// the players' stored characters.
/// </summary>
/// <remarks>
/// <para>
/// <c>PlayerMainController.PlayerReadyServerRpc</c> runs on the server when a player has spawned. It
/// looks up the player's stored state (inventory, position, gauges) in
/// <see cref="SavedDataHandler.GetLastLoadedPlayerData"/>. Three problems appear on a dedicated server:
/// </para>
/// <list type="number">
/// <item><b>Unstable ids.</b> Players without Steam are identified by their connection's client id,
/// which is reused by other players later. Saving one player then replaces the state of another.
/// The prefix replaces such ids with a name-based id (<see cref="PlayerIds"/>) and re-keys stored states
/// accordingly.</item>
/// <item><b>Steam renames.</b> Without Steam on the server, the game matches stored states only by name,
/// so a Steam player who changed their persona name would get a new character. The prefix renames the
/// stored state with the player's SteamID64 to the current name before the lookup.</item>
/// <item><b>The hidden host takes over a character.</b> When the host spawns and no state matches its
/// name, the game hands it the state marked as host, or the only state, which in a world copied from
/// single player is the player's own character. While the hidden host is joining, the prefix takes all
/// other players' states out of the list and the finalizer puts them back, so the host can only find
/// its own state or gets a new character.</item>
/// </list>
/// <para>
/// The list is modified in place on purpose: <see cref="SavedDataHandler.GetLastLoadedPlayerData"/> only
/// returns a field, the JIT inlines it into the RPC method, and a patch on the getter would never run.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> use a stable account id on every platform (e.g. the GOG Galaxy
/// ID) instead of the client id, match stored states by id first and by name second, and do not give the
/// host of a dedicated server another player's state.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(PlayerMainController), "PlayerReadyServerRpc")]
internal static class PlayerIdentityPatch
{
    /// <summary>
    /// Name of the hidden host player. The patch does nothing while this is <c>null</c>.
    /// </summary>
    public static string HostPlayerName { get; set; }

    /// <summary>The list from which other players' states were taken while the hidden host joins.</summary>
    private static List<JsonablePlayerState> _withheldFrom;

    /// <summary>Other players' states withheld from the hidden host; restored by the finalizer.</summary>
    private static List<JsonablePlayerState> _withheldStates;

    /// <summary>
    /// Nesting depth of the hidden host's player-ready calls. On the host, Netcode runs the RPC's send
    /// stage and, nested inside it, the execute stage; only the outermost call withholds and restores.
    /// </summary>
    private static int _hiddenHostDepth;

    /// <summary>
    /// Fixes the player's id before the game looks up the stored state.
    /// </summary>
    /// <param name="__instance">The player that has spawned.</param>
    /// <param name="id">The id the client reported (SteamID64 or client id).</param>
    /// <param name="playerName">The name the client reported.</param>
    /// <param name="rpcParams">RPC metadata, including the sender's client id.</param>
    /// <param name="__state">Set to <c>true</c> when this call belongs to the hidden host.</param>
    [HarmonyPrefix]
    private static void Prefix(PlayerMainController __instance, ref ulong id, string playerName, RpcParams rpcParams, out bool __state)
    {
        __state = false;
        if (HostPlayerName == null || !__instance.IsServer)
        {
            return;
        }

        // A player refused by PlayerAdmissionPatch gets no character; leave the stored states alone.
        if (AdmissionGate.Current != null && AdmissionGate.Current.IsRefused(rpcParams.Receive.SenderClientId))
        {
            return;
        }

        List<JsonablePlayerState> storedStates = Managers.GetManager<SavedDataHandler>()?.GetLastLoadedPlayerData();

        if (rpcParams.Receive.SenderClientId == NetworkManager.ServerClientId)
        {
            __state = true;
            if (_hiddenHostDepth++ == 0 && storedStates != null)
            {
                RekeyStoredStates(storedStates);
                _withheldFrom = storedStates;
                _withheldStates = storedStates.Where(state => state.name != HostPlayerName).ToList();
                storedStates.RemoveAll(state => state.name != HostPlayerName);

                // From now on the hidden host is the only host. A character that was the host in single
                // player keeps its data but loses the flag; otherwise the game would load the world on
                // that character's planet instead of the server's after the next restart.
                foreach (JsonablePlayerState state in _withheldStates)
                {
                    state.host = false;
                }
            }

            return;
        }

        if (!PlayerIds.IsSteamId(id))
        {
            id = PlayerIds.FromName(playerName);
        }

        ulong playerId = id;
        JsonablePlayerState renamed = storedStates?.FirstOrDefault(state => state.id == playerId && state.name != playerName);
        if (renamed != null)
        {
            DedicatedServerPlugin.Log.LogInfo($"Player '{renamed.name}' now plays as '{playerName}'.");
            renamed.name = playerName;
        }
    }

    /// <summary>
    /// Puts the withheld player states back after the hidden host's join, also when the original
    /// method throws.
    /// </summary>
    /// <param name="__exception">The exception thrown by the original method, if any.</param>
    /// <param name="__state"><c>true</c> when this call belongs to the hidden host.</param>
    /// <returns>The exception, unchanged.</returns>
    [HarmonyFinalizer]
    private static Exception Finalizer(Exception __exception, bool __state)
    {
        if (__state && --_hiddenHostDepth == 0 && _withheldFrom != null)
        {
            _withheldFrom.AddRange(_withheldStates);
            _withheldFrom = null;
            _withheldStates = null;
        }

        return __exception;
    }

    /// <summary>
    /// Gives stored states of players without a SteamID64 their name-based id, so that they no longer
    /// collide with client ids (the hidden host uses client id 0).
    /// </summary>
    /// <param name="storedStates">The stored player states of the world.</param>
    private static void RekeyStoredStates(List<JsonablePlayerState> storedStates)
    {
        if (storedStates == null)
        {
            return;
        }

        foreach (JsonablePlayerState state in storedStates)
        {
            if (state.name != HostPlayerName && !PlayerIds.IsSteamId(state.id) && !PlayerIds.IsNameBased(state.id))
            {
                state.id = PlayerIds.FromName(state.name);
            }
        }
    }
}
