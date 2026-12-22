using System.Collections.Generic;

namespace PlanetCrafter.DedicatedServer.Commands;

/// <summary>
/// Operations that server commands can perform on the running server.
/// </summary>
internal interface IServerControl
{
    /// <summary>Saves the world as soon as possible.</summary>
    void RequestSave();

    /// <summary>Saves the world and stops the server.</summary>
    /// <param name="reason">Why the server stops, for the log.</param>
    void RequestShutdown(string reason);

    /// <summary>Returns human-readable lines describing the server state.</summary>
    /// <returns>The status lines.</returns>
    IEnumerable<string> GetStatus();

    /// <summary>Returns one human-readable line per player in the session.</summary>
    /// <returns>The player lines.</returns>
    IEnumerable<string> GetPlayers();
}
