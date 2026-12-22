using System;
using BepInEx.Logging;
using Galaxy.Api;
using HarmonyLib;
using SpaceCraft;
using Steamworks;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Diagnostics;

/// <summary>
/// Writes a one-time report about the runtime environment to the log.
/// </summary>
/// <remarks>
/// <para>
/// The report covers the engine and game version, whether the process runs headless, which
/// platform layer is active (Steam or GOG Galaxy) and, for every planet, the DLC identifiers
/// and the ownership state the game currently sees.
/// </para>
/// <para>
/// The report does not change any game state. The Steam state is read from the existing
/// <see cref="SteamManager"/> instance instead of <see cref="SteamManager.Initialized"/>,
/// because that property creates the manager (and initializes the Steam API) on first access.
/// The planets are read from the private <c>PlanetList._planets</c> field instead of
/// <see cref="PlanetList.GetPlanetList"/>, because that method caches the purchased planets
/// on first use.
/// </para>
/// </remarks>
internal static class PlatformReport
{
    /// <summary>
    /// Writes the report to the given log.
    /// </summary>
    /// <param name="log">Destination of the report.</param>
    public static void Write(ManualLogSource log)
    {
        log.LogInfo("===== Platform report =====");
        log.LogInfo($"Game version: {Application.version}, Unity: {Application.unityVersion}");
        log.LogInfo($"Batch mode: {Application.isBatchMode}, graphics device: {SystemInfo.graphicsDeviceType}");
        log.LogInfo($"Persistent data path: {Application.persistentDataPath}");
        log.LogInfo($"Command line: {Environment.CommandLine}");

        bool steamInitialized = IsSteamInitialized(out string steamState);
        log.LogInfo($"Steam: {steamState}");

        bool galaxyInitialized = GogGalaxyManager.IsInitialized();
        log.LogInfo($"GOG Galaxy: {DescribeGalaxy(galaxyInitialized)}");

        PlanetList[] planetLists = Resources.FindObjectsOfTypeAll<PlanetList>();
        if (planetLists.Length == 0)
        {
            log.LogWarning("No PlanetList asset is loaded; planet ownership cannot be reported yet.");
        }

        foreach (PlanetList planetList in planetLists)
        {
            WritePlanets(log, planetList, steamInitialized, galaxyInitialized);
        }

        log.LogInfo("===== End of platform report =====");
    }

    /// <summary>
    /// Reads whether the Steam API has been initialized, without creating the <see cref="SteamManager"/>.
    /// </summary>
    /// <param name="description">Human-readable description of the Steam state.</param>
    /// <returns><c>true</c> if the Steam API is initialized.</returns>
    private static bool IsSteamInitialized(out string description)
    {
        var instance = Traverse.Create(typeof(SteamManager)).Field("s_instance").GetValue<SteamManager>();
        if (instance == null)
        {
            description = "SteamManager not created yet";
            return false;
        }

        bool initialized = Traverse.Create(instance).Field("m_bInitialized").GetValue<bool>();
        description = initialized ? $"initialized (app id {SteamUtils.GetAppID()})" : "SteamManager exists, Steam API not initialized";
        return initialized;
    }

    /// <summary>
    /// Describes the GOG Galaxy SDK state.
    /// </summary>
    /// <param name="initialized">Whether <see cref="GogGalaxyManager"/> reports the SDK as initialized.</param>
    /// <returns>Human-readable description of the Galaxy state.</returns>
    private static string DescribeGalaxy(bool initialized)
    {
        if (!initialized)
        {
            return "SDK not initialized";
        }

        try
        {
            IUser user = GalaxyInstance.User();
            return $"SDK initialized, signed in: {user.SignedIn()}, logged on: {user.IsLoggedOn()}";
        }
        catch (Exception ex)
        {
            return $"SDK initialized, user state unavailable ({ex.GetType().Name}: {ex.Message})";
        }
    }

    /// <summary>
    /// Writes one line per planet with its DLC identifiers and ownership state.
    /// </summary>
    /// <param name="log">Destination of the report.</param>
    /// <param name="planetList">The planet list asset to report.</param>
    /// <param name="steamInitialized">Whether Steam DLC ownership can be queried.</param>
    /// <param name="galaxyInitialized">Whether GOG Galaxy DLC ownership can be queried.</param>
    private static void WritePlanets(ManualLogSource log, PlanetList planetList, bool steamInitialized, bool galaxyInitialized)
    {
        var planets = Traverse.Create(planetList).Field("_planets").GetValue<PlanetData[]>();
        if (planets == null)
        {
            log.LogWarning($"PlanetList '{planetList.name}' has no planets.");
            return;
        }

        log.LogInfo($"PlanetList '{planetList.name}': {planets.Length} planet(s)");
        foreach (PlanetData planet in planets)
        {
            string steamDlc = planet.steamAppId == 0
                ? "base game"
                : steamInitialized ? SteamApps.BIsDlcInstalled(new AppId_t(planet.steamAppId)).ToString() : "n/a";
            string galaxyDlc = planet.gogProductId == 0
                ? "base game"
                : galaxyInitialized ? QueryGalaxyDlc(planet.gogProductId) : "n/a";

            log.LogInfo(
                $"  planet '{planet.id}': showInBuild={planet.showInBuild}, steamAppId={planet.steamAppId}, " +
                $"gogProductId={planet.gogProductId}, purchased={planetList.GetIsPlanetPurchased(planet)}, " +
                $"steamDlcInstalled={steamDlc}, galaxyDlcInstalled={galaxyDlc}");
        }
    }

    /// <summary>
    /// Asks GOG Galaxy whether the DLC with the given product id is installed.
    /// </summary>
    /// <param name="productId">GOG product id of the DLC.</param>
    /// <returns>The result as text, or the error that occurred.</returns>
    private static string QueryGalaxyDlc(ulong productId)
    {
        try
        {
            return GalaxyInstance.Apps().IsDlcInstalled(productId).ToString();
        }
        catch (Exception ex)
        {
            return $"error ({ex.GetType().Name})";
        }
    }
}
