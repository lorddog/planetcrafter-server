using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SpaceCraft;

namespace PlanetCrafter.DedicatedServer.Session;

/// <summary>
/// A world (save file) in the server's data directory, with the settings it was created with.
/// </summary>
internal sealed class WorldFile
{
    /// <summary>
    /// Creates the description of a world.
    /// </summary>
    /// <param name="name">File name without extension.</param>
    /// <param name="startingPlanet">Planet the world was started on.</param>
    /// <param name="gameMode">Game mode preset of the world.</param>
    /// <param name="lastWriteTimeUtc">When the world was last saved.</param>
    public WorldFile(string name, string startingPlanet, string gameMode, DateTime lastWriteTimeUtc)
    {
        Name = name;
        StartingPlanet = startingPlanet;
        GameMode = gameMode;
        LastWriteTimeUtc = lastWriteTimeUtc;
    }

    /// <summary>File name without extension.</summary>
    public string Name { get; }

    /// <summary>Planet the world was started on (<c>JsonableGameState.planetId</c>).</summary>
    public string StartingPlanet { get; }

    /// <summary>Game mode preset of the world (<c>JsonableGameState.mode</c>).</summary>
    public string GameMode { get; }

    /// <summary>When the world was last saved.</summary>
    public DateTime LastWriteTimeUtc { get; }
}

/// <summary>
/// Lists the worlds in the data directory and reads their starting planet and game mode without
/// loading them.
/// </summary>
/// <remarks>
/// <para>
/// A save file consists of chunks separated by <c>@</c>; chunk 8 is the serialized
/// <see cref="JsonableGameState"/>. This mirrors <c>JSONExport.LoadFromJson</c>, including its
/// defaults: a world without a game state chunk or without <c>planetId</c> started on Prime, one
/// without <c>mode</c> uses the Standard preset.
/// </para>
/// <para>
/// The game's hidden auto-save (<c>Backup.json</c>) and files in sub folders (rotating backups,
/// archived worlds) are not worlds of the server.
/// </para>
/// </remarks>
internal static class WorldFiles
{
    /// <summary>Separator of the chunks of a save file (<c>JSONExport.chunckDelimiter</c>, private in the game).</summary>
    private const char ChunkDelimiter = '@';

    /// <summary>Index of the game state chunk in a save file.</summary>
    private const int GameStateChunkIndex = 8;

    /// <summary>Starting planet of a world whose save does not name one (as in the game).</summary>
    private const string DefaultPlanet = "Prime";

    /// <summary>Game mode of a world whose save does not name one.</summary>
    private const string DefaultGameMode = "Standard";

    private static readonly Regex PlanetIdPattern = new Regex("\"planetId\":\"([^\"]*)\"", RegexOptions.CultureInvariant);
    private static readonly Regex ModePattern = new Regex("\"mode\":\"([^\"]*)\"", RegexOptions.CultureInvariant);

    /// <summary>
    /// Lists the worlds in a data directory, most recently saved first. Unreadable files are skipped
    /// with a warning.
    /// </summary>
    /// <param name="dataDirectory">The server's data directory.</param>
    /// <returns>The worlds.</returns>
    public static IReadOnlyList<WorldFile> List(string dataDirectory)
    {
        var worlds = new List<WorldFile>();
        foreach (FileInfo file in new DirectoryInfo(dataDirectory).EnumerateFiles("*.json"))
        {
            if (file.Name.IndexOf(GameConfig.saveHiddenIdentifier, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                continue;
            }

            try
            {
                worlds.Add(Read(file));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                DedicatedServerPlugin.Log.LogWarning($"Cannot read {file.Name}: {ex.Message}");
            }
        }

        return worlds.OrderByDescending(world => world.LastWriteTimeUtc).ToArray();
    }

    /// <summary>
    /// Reads the starting planet and game mode of a save file.
    /// </summary>
    /// <param name="file">The save file.</param>
    /// <returns>The world.</returns>
    private static WorldFile Read(FileInfo file)
    {
        string text = File.ReadAllText(file.FullName).Replace("\r", string.Empty).Replace("\n", string.Empty);
        string[] chunks = text.Split(ChunkDelimiter);
        string gameState = chunks.Length > GameStateChunkIndex ? chunks[GameStateChunkIndex] : string.Empty;

        string planet = Capture(PlanetIdPattern, gameState) ?? DefaultPlanet;
        string mode = Capture(ModePattern, gameState) ?? DefaultGameMode;
        return new WorldFile(Path.GetFileNameWithoutExtension(file.Name), planet, mode, file.LastWriteTimeUtc);
    }

    /// <summary>
    /// Returns the first group of the first match, or <c>null</c> if there is none or it is empty.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="text">The text to search.</param>
    /// <returns>The captured value.</returns>
    private static string Capture(Regex pattern, string text)
    {
        Match match = pattern.Match(text);
        return match.Success && match.Groups[1].Value.Length > 0 ? match.Groups[1].Value : null;
    }
}
