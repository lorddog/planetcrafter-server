using System.IO;
using PlanetCrafter.DedicatedServer.Configuration;
using SpaceCraft;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Session;

/// <summary>
/// Writes the game's own <c>Server.conf</c> from the server settings.
/// </summary>
/// <remarks>
/// <para>
/// The game already supports a <c>Server.conf</c> file (<see cref="ServerConfiguration"/>) in the
/// save directory: when a direct-IP host starts, <c>UnityTransportNetworkBackend.StartHostAsync</c>
/// reads the port and the host player's name from it. The server reuses this mechanism instead
/// of patching the host start, and keeps the file in sync with its own settings, so there is a
/// single place to configure the server.
/// </para>
/// <para>
/// The file is written into the server's data directory (see
/// <see cref="Patches.SaveDirectoryPatch"/>), never into the player's own save folder.
/// </para>
/// </remarks>
internal static class ServerConfFile
{
    /// <summary>File name the game expects, relative to the save directory.</summary>
    public const string FileName = "Server.conf";

    /// <summary>
    /// Writes <c>Server.conf</c> into the data directory.
    /// </summary>
    /// <param name="settings">The effective server settings.</param>
    public static void Write(ServerSettings settings)
    {
        var configuration = new ServerConfiguration
        {
            hostPort = settings.Port,
            hostPlayerName = settings.ServerName,
        };

        string path = Path.Combine(settings.DataDirectory, FileName);
        File.WriteAllText(path, JsonUtility.ToJson(configuration, prettyPrint: true));
        DedicatedServerPlugin.Log.LogInfo($"Wrote {path} (port {configuration.hostPort}, host player '{configuration.hostPlayerName}').");
    }
}
