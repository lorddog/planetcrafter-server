using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PlanetCrafter.DedicatedServer.Configuration;
using PlanetCrafter.DedicatedServer.Dlc;
using SpaceCraft;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Session;

/// <summary>
/// Creates a new world when the server has none, so that a fresh installation runs without
/// copying a save first.
/// </summary>
/// <remarks>
/// <para>
/// This performs the same steps as "New game" in the main menu (<c>SaveFilesCreateNew.Init</c>,
/// the game mode and planet selection, and <c>SaveFilesCreateNew.CreateNewFile</c>), minus the UI:
/// it copies the game mode preset, selects the starting planet and its first spawn position,
/// randomizes the world seed and lets <see cref="JSONExport.CreateNewSaveFile"/> write the file.
/// </para>
/// <para>
/// The game mode presets are taken from the main menu's <see cref="SaveFilesCreateNew"/> component,
/// which exists (inactive) as soon as the intro scene is loaded. The planets come from the game's
/// planet list without its purchase filter, so that a DLC planet listed in <c>[Dlc] EnabledPlanets</c>
/// can be the starting planet before any player has confirmed it.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> a command line option such as
/// <c>-server -new-world &lt;planet&gt; -mode &lt;mode&gt;</c> that calls the same code path as the
/// "New game" dialog.
/// </para>
/// </remarks>
internal static class WorldCreator
{
    /// <summary>
    /// Creates a world with the configured planet and game mode.
    /// </summary>
    /// <param name="settings">The effective server settings.</param>
    /// <param name="worldName">File name of the new world without extension.</param>
    /// <param name="error">Why the world could not be created.</param>
    /// <returns><c>true</c> if the save file was written.</returns>
    public static bool TryCreate(ServerSettings settings, string worldName, out string error)
    {
        error = null;

        SaveFilesCreateNew newGameDialog = Resources.FindObjectsOfTypeAll<SaveFilesCreateNew>().FirstOrDefault();
        if (newGameDialog == null || newGameDialog.gameSettingsUi == null)
        {
            error = "The main menu's new game dialog was not found; cannot create a world.";
            return false;
        }

        if (!Enum.TryParse(settings.GameMode, ignoreCase: true, out DataConfig.GameSettingMode mode) ||
            mode == DataConfig.GameSettingMode.Custom)
        {
            error = $"Unknown game mode '{settings.GameMode}' in [World] GameMode. " +
                    "Use Chill, Standard, Intense, Hardcore or Creative.";
            return false;
        }

        // The new game dialog lists the presets in the order of the enum and picks them by index.
        List<JsonableGameState> presets = newGameDialog.gameSettingsUi.GetAllAvailableGameSettings();
        JsonableGameState preset = presets != null && (int)mode < presets.Count ? presets[(int)mode] : null;
        if (preset == null)
        {
            error = $"The game has no preset for game mode '{mode}'.";
            return false;
        }

        PlanetData[] startingPlanets = GetStartingPlanets();
        PlanetData planet = startingPlanets.FirstOrDefault(candidate =>
            string.Equals(candidate.id, settings.Planet, StringComparison.OrdinalIgnoreCase));
        if (planet == null)
        {
            error = $"'{settings.Planet}' in [World] Planet is not a starting planet of this game version. " +
                    $"Starting planets: {string.Join(", ", startingPlanets.Select(candidate => candidate.id))}.";
            return false;
        }

        if (DlcAccess.IsDlcPlanet(planet) && !DlcAccess.IsEnabled(planet.id))
        {
            error = $"'{planet.id}' is a DLC planet. List it in [Dlc] EnabledPlanets to start a world on it.";
            return false;
        }

        // Work on a copy: the preset is a shared asset of the main menu.
        JsonableGameState gameSettings = UnityEngine.Object.Instantiate(preset);
        newGameDialog.gameSettingsUi.ChangeSelectionPlanet(planet, gameSettings);
        gameSettings.saveDisplayName = settings.ServerName;
        gameSettings.RandomizeWorldSeed();

        // The intro video is for a host who plays: IntroVideoPlayer stops time (Time.timeScale = 0)
        // until the video ends, which never happens on a server without graphics. Joining players
        // never see it anyway (GetSavedDataPlayedIntro is true without a save file).
        gameSettings.hasPlayedIntro = true;

        Managers.GetManager<StaticDataHandler>().LoadStaticData();
        JSONExport.CreateNewSaveFile(worldName, gameSettings, planet);

        string path = Path.Combine(settings.DataDirectory, worldName + ".json");
        if (!File.Exists(path))
        {
            error = $"The game did not write the new world to {path}.";
            return false;
        }

        DedicatedServerPlugin.Log.LogMessage(
            $"Created new world '{worldName}': planet {planet.id}, game mode {mode}, seed {gameSettings.worldSeed}.");
        return true;
    }

    /// <summary>
    /// Returns a free file name for a new world, named after its planet (<c>Humble-1</c>,
    /// <c>Humble-2</c>, ...), so that the worlds of different planets are easy to tell apart.
    /// </summary>
    /// <param name="settings">The effective server settings.</param>
    /// <returns>A free world name.</returns>
    public static string GetDefaultWorldName(ServerSettings settings)
    {
        // Use the planet id as the game spells it, whatever the case in the configuration.
        string prefix = GetStartingPlanets()
            .FirstOrDefault(candidate => string.Equals(candidate.id, settings.Planet, StringComparison.OrdinalIgnoreCase))?.id
            ?? settings.Planet;

        for (int number = 1; ; number++)
        {
            string candidate = $"{prefix}-{number}";
            if (!File.Exists(Path.Combine(settings.DataDirectory, candidate + ".json")))
            {
                return candidate;
            }
        }
    }

    /// <summary>
    /// Returns the planets the "New game" dialog offers as starting planets.
    /// </summary>
    /// <remarks>
    /// Not <c>PlanetList.GetPlanetList()</c>: it lists purchased planets only and caches them for the
    /// rest of the session (see <see cref="DlcAccess.GetPlanets"/>).
    /// </remarks>
    /// <returns>The starting planets in the game's order.</returns>
    private static PlanetData[] GetStartingPlanets()
    {
        return DlcAccess.GetPlanets()
            .Where(candidate => candidate != null && candidate.startingPlanet && candidate.showInBuild)
            .ToArray();
    }
}
