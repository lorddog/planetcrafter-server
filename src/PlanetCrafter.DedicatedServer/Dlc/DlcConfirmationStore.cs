using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace PlanetCrafter.DedicatedServer.Dlc;

/// <summary>
/// Persists which DLC planets have been confirmed by a player who owns them.
/// </summary>
/// <remarks>
/// <para>
/// The file (<c>State/dlc-confirmations.json</c> in the data directory) lets the server open confirmed DLC
/// planets right after a restart, before any player has joined. It is plain JSON; deleting an entry
/// makes the server wait for an owner again.
/// </para>
/// <para>
/// The file is written with Newtonsoft.Json, which ships with the game. Unity's <c>JsonUtility</c> cannot
/// be used here: it only serializes types that were known when the game was built and silently writes
/// <c>{}</c> for types from a plugin.
/// </para>
/// </remarks>
internal sealed class DlcConfirmationStore
{
    /// <summary>
    /// Folder for the server's own state inside the data directory. It keeps server files apart from the
    /// worlds, because the server treats every <c>*.json</c> in the data directory as a world.
    /// </summary>
    public const string StateFolderName = "State";

    /// <summary>File name inside <see cref="StateFolderName"/>.</summary>
    public const string FileName = "dlc-confirmations.json";

    private readonly string _path;
    private readonly DlcConfirmationFile _file;

    /// <summary>
    /// Creates a store backed by the given file contents.
    /// </summary>
    /// <param name="path">Path of the confirmation file.</param>
    /// <param name="file">The file contents.</param>
    private DlcConfirmationStore(string path, DlcConfirmationFile file)
    {
        _path = path;
        _file = file;
    }

    /// <summary>All confirmations, in the order they were first made.</summary>
    public IReadOnlyList<DlcConfirmation> Confirmations => _file.planets;

    /// <summary>
    /// Loads the confirmations from the data directory, or starts empty if there are none.
    /// </summary>
    /// <param name="dataDirectory">The server's data directory.</param>
    /// <returns>The store.</returns>
    public static DlcConfirmationStore Load(string dataDirectory)
    {
        string stateDirectory = Path.Combine(dataDirectory, StateFolderName);
        Directory.CreateDirectory(stateDirectory);
        string path = Path.Combine(stateDirectory, FileName);
        var file = new DlcConfirmationFile();

        if (File.Exists(path))
        {
            try
            {
                file = JsonConvert.DeserializeObject<DlcConfirmationFile>(File.ReadAllText(path)) ?? new DlcConfirmationFile();
                file.planets ??= new List<DlcConfirmation>();
            }
            catch (Exception ex)
            {
                DedicatedServerPlugin.Log.LogError($"Cannot read {path}: {ex.Message}. DLC confirmations start empty.");
                file = new DlcConfirmationFile();
            }
        }

        return new DlcConfirmationStore(path, file);
    }

    /// <summary>
    /// Returns the confirmation of a DLC planet.
    /// </summary>
    /// <param name="planetId">The planet id (case-insensitive).</param>
    /// <returns>The confirmation, or <c>null</c> if the planet has not been confirmed.</returns>
    public DlcConfirmation Find(string planetId)
    {
        return _file.planets.Find(entry => string.Equals(entry.planetId, planetId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Records that a player who owns the DLC has joined, and saves the file.
    /// </summary>
    /// <param name="planetId">The DLC planet's id.</param>
    /// <param name="playerName">Name of the player who owns the DLC.</param>
    /// <returns><c>true</c> if the planet was not confirmed before.</returns>
    public bool Confirm(string planetId, string playerName)
    {
        DlcConfirmation entry = Find(planetId);
        bool isNew = entry == null;
        if (isNew)
        {
            entry = new DlcConfirmation { planetId = planetId };
            _file.planets.Add(entry);
        }

        entry.confirmedBy = playerName;
        entry.confirmedAtUtc = DateTime.UtcNow.ToString("u");
        Save();
        return isNew;
    }

    /// <summary>
    /// Writes the confirmations to disk.
    /// </summary>
    private void Save()
    {
        try
        {
            File.WriteAllText(_path, JsonConvert.SerializeObject(_file, Formatting.Indented));
        }
        catch (Exception ex)
        {
            DedicatedServerPlugin.Log.LogError($"Cannot write {_path}: {ex.Message}");
        }
    }
}

/// <summary>
/// Contents of <c>dlc-confirmations.json</c>.
/// </summary>
[Serializable]
public sealed class DlcConfirmationFile
{
    /// <summary>One entry per confirmed DLC planet.</summary>
    public List<DlcConfirmation> planets = new List<DlcConfirmation>();
}

/// <summary>
/// Confirmation of one DLC planet.
/// </summary>
[Serializable]
public sealed class DlcConfirmation
{
    /// <summary>Id of the DLC planet (e.g. <c>Humble</c>).</summary>
    public string planetId;

    /// <summary>Name of the player who owns the DLC and joined most recently.</summary>
    public string confirmedBy;

    /// <summary>Time of that join (UTC, <c>yyyy-MM-dd HH:mm:ssZ</c>).</summary>
    public string confirmedAtUtc;
}
