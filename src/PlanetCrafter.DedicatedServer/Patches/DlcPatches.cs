using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using PlanetCrafter.DedicatedServer.Dlc;
using PlanetCrafter.Shared;
using SpaceCraft;
using Unity.Netcode;

namespace PlanetCrafter.DedicatedServer.Patches;

/// <summary>
/// Applies the dedicated server's DLC rules to the game's purchase check.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> <see cref="PlanetList.GetIsPlanetPurchased"/> asks Steam or GOG Galaxy, which a dedicated
/// server does not have. The server would therefore treat every DLC planet as unpurchased, refuse to load
/// worlds on DLC planets and never offer them for travel.
/// </para>
/// <para>
/// <b>How:</b> for DLC planets the postfix applies <see cref="DlcAccess.IsPurchasedOnServer"/>. The
/// game's own answer is kept when it is already <c>true</c> (e.g. a server running with Steam).
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> let the dedicated server's purchase check come from an
/// entitlement source (the server owner's account, or players' verified entitlements) instead of the
/// local platform client.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(PlanetList), nameof(PlanetList.GetIsPlanetPurchased))]
internal static class DlcPurchasePatch
{
    /// <summary>
    /// Treats enabled and confirmed DLC planets as purchased on the server.
    /// </summary>
    /// <param name="planet">The planet being checked.</param>
    /// <param name="__result">The game's answer.</param>
    [HarmonyPostfix]
    private static void Postfix(PlanetData planet, ref bool __result)
    {
        if (!__result && DlcAccess.IsActive && DlcAccess.IsDlcPlanet(planet) && DlcAccess.IsPurchasedOnServer(planet))
        {
            __result = true;
        }
    }
}

/// <summary>
/// Remembers the planets the loaded world depends on and explains DLC problems before the game fails.
/// </summary>
/// <remarks>
/// <see cref="PlanetNetworkLoader.LoadPlanetFromSave"/> builds the session's list of available planets,
/// stores the index of the planet the world was started on and loads the planet it was saved on. If one
/// of them counts as unpurchased, the game silently ends the session or stores an invalid index. The prefix
/// registers both planets with <see cref="DlcAccess.AddWorldPlanet"/>, so they stay loadable before their
/// first owner joins, and logs a clear message if one is a DLC planet the server does not offer.
/// </remarks>
[HarmonyPatch(typeof(PlanetNetworkLoader), nameof(PlanetNetworkLoader.LoadPlanetFromSave))]
internal static class DlcWorldPlanetPatch
{
    /// <summary>
    /// Registers the world's planets before the game evaluates them.
    /// </summary>
    /// <param name="planetId">Id of the planet the world was saved on.</param>
    [HarmonyPrefix]
    private static void Prefix(string planetId)
    {
        if (!DlcAccess.IsActive)
        {
            return;
        }

        string startingPlanetId = Managers.GetManager<SavedDataHandler>()?.GetSavedDataJsonableGameState()?.planetId;
        Check(planetId, "is on");
        if (!string.Equals(startingPlanetId, planetId, System.StringComparison.OrdinalIgnoreCase))
        {
            Check(startingPlanetId, "was started on");
        }
    }

    /// <summary>
    /// Registers one planet of the world and logs a DLC problem with it.
    /// </summary>
    /// <param name="planetId">The planet id.</param>
    /// <param name="relation">How the world relates to the planet, for the message (e.g. "is on").</param>
    private static void Check(string planetId, string relation)
    {
        DlcAccess.AddWorldPlanet(planetId);

        PlanetData planet = string.IsNullOrEmpty(planetId) ? null : Managers.GetManager<PlanetLoader>()?.planetList?.GetPlanetFromId(planetId);
        if (!DlcAccess.IsDlcPlanet(planet))
        {
            return;
        }

        if (!DlcAccess.IsEnabled(planet.id))
        {
            DedicatedServerPlugin.Log.LogError(
                $"The world {relation} the DLC planet '{planet.id}', which the server does not offer. " +
                $"Add it to [Dlc] EnabledPlanets to load this world.");
        }
        else if (!DlcAccess.IsConfirmed(planet.id))
        {
            DedicatedServerPlugin.Log.LogWarning(
                $"The world {relation} the DLC planet '{planet.id}', which no player who owns it has confirmed yet. " +
                $"While the session is there, only players who own '{planet.id}' can join until one of them has joined once.");
        }
    }
}

/// <summary>
/// Reads the DLC report of joining clients and turns away players who may not enter the current planet.
/// </summary>
/// <remarks>
/// <para>
/// <c>SessionController.ApprovalCheck</c> approves a connection when game version and session id match.
/// The postfix reads the DLC field the client plugin appends to the payload (<see cref="ConnectionPayload"/>)
/// and, while the session is on a DLC planet that is not confirmed yet, only approves players who own it.
/// </para>
/// <para>
/// The rejection reason is shown by the game as a generic connection error; the server log names the cause.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(SessionController), "ApprovalCheck")]
internal static class DlcJoinApprovalPatch
{
    /// <summary>
    /// Records the client's DLC report and applies the join rule.
    /// </summary>
    /// <param name="request">The connection request, including the client's payload.</param>
    /// <param name="response">The game's decision, which the postfix may revoke.</param>
    [HarmonyPostfix]
    private static void Postfix(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        if (!DlcAccess.IsActive || request.ClientNetworkId == NetworkManager.ServerClientId)
        {
            return;
        }

        IReadOnlyCollection<string> reported = ConnectionPayload.ReadDlc(Encoding.ASCII.GetString(request.Payload ?? new byte[0]));
        DlcAccess.RecordReport(request.ClientNetworkId, reported);

        PlanetData currentPlanet = Managers.GetManager<PlanetLoader>()?.GetCurrentPlanetData();
        if (!response.Approved || DlcAccess.MayJoin(currentPlanet, reported))
        {
            return;
        }

        response.Approved = false;
        response.CreatePlayerObject = false;
        response.Reason = $"The server is on the DLC planet {currentPlanet.id}. A player who owns this DLC has to join first.";
        DedicatedServerPlugin.Log.LogWarning(
            $"Client #{request.ClientNetworkId} rejected: the world is on the unconfirmed DLC planet '{currentPlanet.id}' " +
            $"and the client does not own it{(reported.Count == 0 ? " (it reported no DLC planets, or it has no client plugin)" : string.Empty)}.");
    }
}
