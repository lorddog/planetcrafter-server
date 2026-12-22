using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using PlanetCrafter.DedicatedServer.Configuration;
using SpaceCraft;
using Unity.Netcode;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Dlc;

/// <summary>
/// Decides which DLC planets the dedicated server offers and who may join while the world is on one.
/// </summary>
/// <remarks>
/// <para>
/// <b>Background.</b> In regular multiplayer the host's purchase unlocks a DLC planet for the whole
/// session: the host builds the list of available planets (<c>PlanetNetworkLoader._availablePlanets</c>)
/// from its own <see cref="PlanetList.GetIsPlanetPurchased"/> when the world is loaded, and all players
/// always share one planet. A dedicated server has no Steam or GOG account, so every DLC planet looks
/// unpurchased to it and a world on a DLC planet cannot even be loaded.
/// </para>
/// <para>
/// <b>Rules.</b>
/// </para>
/// <list type="number">
/// <item>The operator lists the DLC planets the server offers (<c>[Dlc] EnabledPlanets</c>).</item>
/// <item>A listed planet is <i>confirmed</i> once a player whose own game considers the DLC purchased has
/// joined. Confirmations are stored (<see cref="DlcConfirmationStore"/>) and survive restarts.</item>
/// <item>The server treats a listed planet as purchased if it is confirmed, or if the world was saved or
/// started on it (otherwise the world could not be loaded before the first owner joins).</item>
/// <item>While the world is on a listed planet that is not confirmed yet, only players who own the DLC
/// can join. Their join confirms it, which opens it for everybody, like a host's purchase does today.</item>
/// <item>Unconfirmed planets are not offered for travel.</item>
/// </list>
/// <para>
/// <b>Limits.</b> Ownership is reported by the client plugin from the player's own game; the server
/// cannot verify it, and the confirmation file can be edited. A platform-verified entitlement (for example
/// a Steam auth ticket checked with <c>UserHasLicenseForApp</c>) would be the equivalent in the game.
/// </para>
/// </remarks>
internal static class DlcAccess
{
    private static readonly Dictionary<ulong, IReadOnlyCollection<string>> Reports =
        new Dictionary<ulong, IReadOnlyCollection<string>>();

    private static HashSet<string> _enabledPlanets;
    private static DlcConfirmationStore _store;

    /// <summary>Whether the DLC rules are active (the server plugin is enabled).</summary>
    public static bool IsActive => _enabledPlanets != null;

    private static readonly HashSet<string> WorldPlanetIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Registers a planet the world depends on: the planet it was saved on and the planet it was started
    /// on (the game stores the latter's index for the session). These planets stay loadable even before
    /// they are confirmed.
    /// </summary>
    /// <param name="planetId">The planet id; ignored when empty.</param>
    public static void AddWorldPlanet(string planetId)
    {
        if (!string.IsNullOrEmpty(planetId))
        {
            WorldPlanetIds.Add(planetId);
        }
    }

    /// <summary>
    /// Activates the DLC rules with the configured planets and the stored confirmations.
    /// </summary>
    /// <param name="settings">The effective server settings.</param>
    public static void Initialize(ServerSettings settings)
    {
        _enabledPlanets = new HashSet<string>(settings.EnabledDlcPlanets, StringComparer.OrdinalIgnoreCase);
        _store = DlcConfirmationStore.Load(settings.DataDirectory);
    }

    /// <summary>
    /// Returns whether a planet is sold as DLC on PC (it has a Steam or GOG product id).
    /// </summary>
    /// <param name="planet">The planet.</param>
    /// <returns><c>true</c> for DLC planets.</returns>
    public static bool IsDlcPlanet(PlanetData planet)
    {
        return planet != null && (planet.steamAppId != 0 || planet.gogProductId != 0);
    }

    /// <summary>
    /// Returns whether the operator lists the planet in <c>[Dlc] EnabledPlanets</c>.
    /// </summary>
    /// <param name="planetId">The planet id.</param>
    /// <returns><c>true</c> if the server offers the planet.</returns>
    public static bool IsEnabled(string planetId)
    {
        return IsActive && planetId != null && _enabledPlanets.Contains(planetId);
    }

    /// <summary>
    /// Returns whether a player who owns the DLC has joined the server at some point.
    /// </summary>
    /// <param name="planetId">The planet id.</param>
    /// <returns><c>true</c> if the planet is confirmed.</returns>
    public static bool IsConfirmed(string planetId)
    {
        return IsActive && planetId != null && _store.Find(planetId) != null;
    }

    /// <summary>
    /// Returns whether the server treats a DLC planet as purchased (see the rules in the class remarks).
    /// </summary>
    /// <param name="planet">A DLC planet.</param>
    /// <returns><c>true</c> if the planet can be loaded and, when confirmed, travelled to.</returns>
    public static bool IsPurchasedOnServer(PlanetData planet)
    {
        return IsEnabled(planet.id) && (IsConfirmed(planet.id) || WorldPlanetIds.Contains(planet.id));
    }

    /// <summary>
    /// Returns whether a joining player may enter the session on the given planet.
    /// </summary>
    /// <param name="currentPlanet">The planet the session is on.</param>
    /// <param name="reportedPlanets">The DLC planets the player reported as purchased.</param>
    /// <returns><c>true</c> if the planet is not a DLC planet, is confirmed, or the player owns it.</returns>
    public static bool MayJoin(PlanetData currentPlanet, IReadOnlyCollection<string> reportedPlanets)
    {
        return !IsActive || !IsDlcPlanet(currentPlanet) || IsConfirmed(currentPlanet.id) ||
               reportedPlanets.Contains(currentPlanet.id, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Remembers the DLC planets a connecting client reported, until it has joined.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    /// <param name="reportedPlanets">The reported DLC planets.</param>
    public static void RecordReport(ulong clientId, IReadOnlyCollection<string> reportedPlanets)
    {
        Reports[clientId] = reportedPlanets;
    }

    /// <summary>
    /// Forgets the report of a client that has left.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    public static void ForgetClient(ulong clientId)
    {
        Reports.Remove(clientId);
    }

    /// <summary>
    /// Confirms the enabled DLC planets that a player who has just joined owns, and opens newly confirmed
    /// planets for travel in the running session.
    /// </summary>
    /// <param name="clientId">Netcode client id of the player.</param>
    /// <param name="playerName">Name of the player.</param>
    public static void ConfirmFromPlayer(ulong clientId, string playerName)
    {
        if (!IsActive || !Reports.TryGetValue(clientId, out IReadOnlyCollection<string> reported))
        {
            return;
        }

        DedicatedServerPlugin.Log.LogInfo(
            $"Player '{playerName}' reports DLC planets: {(reported.Count == 0 ? "none" : string.Join(", ", reported))}.");

        foreach (PlanetData planet in GetPlanets().Where(planet => IsDlcPlanet(planet) && IsEnabled(planet.id)))
        {
            if (!reported.Contains(planet.id, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (_store.Confirm(planet.id, playerName))
            {
                DedicatedServerPlugin.Log.LogMessage($"DLC planet '{planet.id}' confirmed by '{playerName}' and opened for all players.");
                OpenForTravel(planet);
            }
        }
    }

    /// <summary>
    /// Returns one human-readable line per DLC planet with its state on this server.
    /// </summary>
    /// <returns>The lines.</returns>
    public static IEnumerable<string> Describe()
    {
        foreach (PlanetData planet in GetPlanets().Where(IsDlcPlanet))
        {
            DlcConfirmation confirmation = IsActive ? _store.Find(planet.id) : null;
            string state = !IsEnabled(planet.id)
                ? "not offered"
                : confirmation != null
                    ? $"open (confirmed by '{confirmation.confirmedBy}', {confirmation.confirmedAtUtc})"
                    : "offered, waiting for a player who owns it";
            yield return $"DLC {planet.id}: {state}";
        }
    }

    /// <summary>
    /// Returns the configured planet ids that do not name a DLC planet of the game.
    /// </summary>
    /// <returns>The unknown ids.</returns>
    public static IEnumerable<string> GetUnknownConfiguredPlanets()
    {
        HashSet<string> dlcIds = new HashSet<string>(GetPlanets().Where(IsDlcPlanet).Select(planet => planet.id), StringComparer.OrdinalIgnoreCase);
        return IsActive && dlcIds.Count > 0 ? _enabledPlanets.Where(id => !dlcIds.Contains(id)) : Enumerable.Empty<string>();
    }

    /// <summary>
    /// Adds a planet to the session's list of available planets, so that players can travel there.
    /// </summary>
    /// <param name="planet">The planet to open.</param>
    private static void OpenForTravel(PlanetData planet)
    {
        PlanetNetworkLoader loader = PlanetNetworkLoader.Instance;
        PlanetList planetList = Managers.GetManager<PlanetLoader>()?.planetList;
        if (loader == null || planetList == null || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
        {
            return;
        }

        int index = Array.IndexOf(planetList.GetPlanetList(allPlanets: true), planet);
        var availablePlanets = Traverse.Create(loader).Field("_availablePlanets").GetValue<NetworkList<short>>();
        if (index >= 0 && availablePlanets != null && !availablePlanets.Contains((short)index))
        {
            availablePlanets.Add((short)index);
        }
    }

    /// <summary>
    /// Returns all planets of the game, read from the private <c>PlanetList._planets</c> field so that
    /// the game's purchase cache is not filled prematurely.
    /// </summary>
    /// <remarks>
    /// <c>PlanetList.GetPlanetList()</c> fills <c>_purchasedPlanets</c> once and never again. Called
    /// in the main menu, it would cache the purchase state before the world's own DLC planet is
    /// registered (see <see cref="AddWorldPlanet"/>).
    /// </remarks>
    /// <returns>The planets; empty if the planet list is not loaded yet.</returns>
    public static IEnumerable<PlanetData> GetPlanets()
    {
        PlanetList planetList = Resources.FindObjectsOfTypeAll<PlanetList>().FirstOrDefault();
        return planetList == null
            ? Enumerable.Empty<PlanetData>()
            : Traverse.Create(planetList).Field("_planets").GetValue<PlanetData[]>() ?? Enumerable.Empty<PlanetData>();
    }
}
