using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SpaceCraft;
using UnityEngine;

namespace PlanetCrafter.DirectConnect.Dlc;

/// <summary>
/// Determines which DLC planets the local game considers purchased.
/// </summary>
/// <remarks>
/// <para>
/// The result comes from the game's own check, <see cref="PlanetList.GetIsPlanetPurchased"/>, which
/// asks Steam (<c>SteamApps.BIsDlcInstalled</c>) or GOG Galaxy (<c>IsDlcInstalled</c>) depending on
/// the version the player runs. This plugin does not implement any ownership logic of its own.
/// </para>
/// <para>
/// The planets are read from the private <c>PlanetList._planets</c> field instead of
/// <see cref="PlanetList.GetPlanetList"/>, because that method caches its result on first use and
/// calling it early could freeze an incomplete state.
/// </para>
/// </remarks>
internal static class DlcOwnership
{
    /// <summary>
    /// Returns the ids of all DLC planets and whether the local game considers each purchased.
    /// </summary>
    /// <returns>Planet id mapped to the purchase state; empty if the planet list is not loaded yet.</returns>
    public static IReadOnlyDictionary<string, bool> GetDlcPlanets()
    {
        var result = new Dictionary<string, bool>();
        PlanetList planetList = Resources.FindObjectsOfTypeAll<PlanetList>().FirstOrDefault();
        if (planetList == null)
        {
            return result;
        }

        PlanetData[] planets = Traverse.Create(planetList).Field("_planets").GetValue<PlanetData[]>() ?? new PlanetData[0];
        foreach (PlanetData planet in planets.Where(IsDlcPlanet))
        {
            result[planet.id] = planetList.GetIsPlanetPurchased(planet);
        }

        return result;
    }

    /// <summary>
    /// Returns whether a planet is sold as DLC on PC (it has a Steam or GOG product id).
    /// </summary>
    /// <param name="planet">The planet.</param>
    /// <returns><c>true</c> for DLC planets.</returns>
    private static bool IsDlcPlanet(PlanetData planet)
    {
        return planet.showInBuild && (planet.steamAppId != 0 || planet.gogProductId != 0);
    }
}
