using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PlanetCrafter.DedicatedServer.Configuration;
using SpaceCraft;

namespace PlanetCrafter.DedicatedServer.Session;

/// <summary>
/// Starts a world from the main menu without user interaction.
/// </summary>
/// <remarks>
/// <para>
/// This performs the same steps as choosing a save and "Play offline" in the main menu
/// (<c>SaveFileDisplayer.OnPlayOfflineSelected</c> followed by
/// <c>SaveFilesSelector.SelectedSaveFile</c>), minus the UI.
/// </para>
/// <para>
/// "Offline" refers to the platform layer only: with <c>onlineGame = false</c> the session
/// controller uses <see cref="UnityTransportNetworkBackend"/>, i.e. a direct-IP host that
/// does not depend on Steam, GOG Galaxy, PlayFab or PSN. Steam stays initialized if it is
/// available, so platform features such as DLC detection keep working.
/// </para>
/// <para>
/// Which world runs follows the settings: an explicit <c>WorldName</c>, otherwise the most recently
/// saved world that started on <c>Planet</c> with <c>GameMode</c> (see <see cref="WorldFiles"/>).
/// Changing the planet in the configuration therefore switches the server to a world of that planet,
/// which is created on first use; the worlds of other planets are kept.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> a command line argument such as
/// <c>-server -world &lt;name&gt;</c> that the boot scene evaluates to start the session directly.
/// </para>
/// </remarks>
internal static class WorldAutoLoader
{
    /// <summary>
    /// Determines which world to load: the configured one, otherwise the most recently saved world
    /// that started on the configured planet with the configured game mode.
    /// </summary>
    /// <param name="settings">The effective server settings.</param>
    /// <param name="exists">
    /// <c>false</c> if the world still has to be created: the configured world does not exist, or
    /// no world is configured and none matches planet and game mode.
    /// </param>
    /// <returns>The world's file name without extension.</returns>
    public static string ResolveWorld(ServerSettings settings, out bool exists)
    {
        if (settings.WorldName.Length > 0)
        {
            exists = File.Exists(Path.Combine(settings.DataDirectory, settings.WorldName + ".json"));
            return settings.WorldName;
        }

        IReadOnlyList<WorldFile> worlds = WorldFiles.List(settings.DataDirectory);
        WorldFile match = worlds.FirstOrDefault(world =>
            string.Equals(world.StartingPlanet, settings.Planet, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(world.GameMode, settings.GameMode, StringComparison.OrdinalIgnoreCase));

        foreach (WorldFile other in worlds.Where(world => world != match))
        {
            DedicatedServerPlugin.Log.LogInfo(
                $"Not loading world '{other.Name}' (planet {other.StartingPlanet}, {other.GameMode}): it does not match " +
                $"Planet={settings.Planet}, GameMode={settings.GameMode}. Set WorldName to load it.");
        }

        exists = match != null;
        return exists ? match.Name : WorldCreator.GetDefaultWorldName(settings);
    }

    /// <summary>
    /// Loads the given world as direct-IP host.
    /// </summary>
    /// <param name="worldName">The world's file name without extension.</param>
    /// <returns><c>false</c> if the game's save handler is not available yet.</returns>
    public static bool Load(string worldName)
    {
        var savedDataHandler = Managers.GetManager<SavedDataHandler>();
        if (savedDataHandler == null)
        {
            return false;
        }

        DedicatedServerPlugin.Log.LogInfo($"Loading world '{worldName}' as direct-IP host.");
        savedDataHandler.onlineGame = false;
        savedDataHandler.SetSaveFileName(worldName);
        SceneLoader.LoadScene(GameConfig.mainSceneName);
        return true;
    }
}
