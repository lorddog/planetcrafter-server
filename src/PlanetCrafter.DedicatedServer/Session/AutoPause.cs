using System;
using Unity.Netcode;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Session;

/// <summary>
/// Pauses the world while no player is connected (<c>[World] AutoPause</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> in regular multiplayer the world only runs while its host plays. A dedicated server runs
/// all the time, so without players machines keep producing, plants keep growing and the planet keeps
/// terraforming. With this option the world only moves on while somebody plays, as in the game itself.
/// </para>
/// <para>
/// <b>How:</b> while only the hidden host is connected, the server sets <see cref="Time.timeScale"/> to 0,
/// the means the game uses for its own pause (<c>UiWindow.CheckTimeScale</c> stops time while the host of
/// a session is alone and a window is open). Everything that runs on game time stops: machines, growth,
/// terraformation, day and night, weather, gauges. Netcode runs on real time
/// (<c>NetworkTimeSystem</c> advances with <c>RealTimeProvider.UnscaledDeltaTime</c>), and so do the
/// server's own tasks, so players can still connect and commands still work. The pause ends in the frame a
/// client connects, before its game has loaded the world, and starts again once the last client has left.
/// <see cref="SimulationClockGuard"/> keeps the time scale at the value chosen here.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> a server option that stops the simulation while no client is
/// connected.
/// </para>
/// </remarks>
internal sealed class AutoPause
{
    private readonly bool _enabled;
    private bool _playersSincePause;

    /// <summary>
    /// Creates the automatic pause.
    /// </summary>
    /// <param name="enabled">Whether the world is paused while no player is connected.</param>
    public AutoPause(bool enabled)
    {
        _enabled = enabled;
    }

    /// <summary>A change of the pause state, reported by <see cref="Tick"/>.</summary>
    public enum Change
    {
        /// <summary>Nothing changed.</summary>
        None,

        /// <summary>The world has just been paused after players were connected; it should be saved.</summary>
        PausedAfterPlayers,

        /// <summary>The world has just been paused at startup, without players since.</summary>
        Paused,

        /// <summary>A player has connected and the world continues.</summary>
        Resumed,
    }

    /// <summary>Whether the option is on.</summary>
    public bool Enabled => _enabled;

    /// <summary>Whether the world is paused right now.</summary>
    public bool IsPaused { get; private set; }

    /// <summary>Local time when the current pause began.</summary>
    public DateTime PausedSince { get; private set; }

    /// <summary>The time scale the world should run at: 0 while paused, otherwise 1.</summary>
    public float TimeScale => IsPaused ? 0f : 1f;

    /// <summary>
    /// Pauses or resumes the world depending on the connected players. Call once per frame while a world
    /// is running.
    /// </summary>
    /// <returns>What changed.</returns>
    public Change Tick()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (!_enabled || networkManager == null || !networkManager.IsServer)
        {
            return Change.None;
        }

        int players = 0;
        foreach (ulong clientId in networkManager.ConnectedClientsIds)
        {
            if (clientId != NetworkManager.ServerClientId)
            {
                players++;
            }
        }

        if (players > 0)
        {
            _playersSincePause = true;
            if (!IsPaused)
            {
                return Change.None;
            }

            IsPaused = false;
            Time.timeScale = 1f;
            DedicatedServerPlugin.Log.LogMessage(
                $"A player is connecting: the world continues (it was paused for {DateTime.Now - PausedSince:d\\.hh\\:mm\\:ss}).");
            return Change.Resumed;
        }

        if (IsPaused)
        {
            return Change.None;
        }

        IsPaused = true;
        PausedSince = DateTime.Now;
        Time.timeScale = 0f;
        DedicatedServerPlugin.Log.LogMessage("No players connected: the world is paused until a player connects ([World] AutoPause).");
        bool afterPlayers = _playersSincePause;
        _playersSincePause = false;
        return afterPlayers ? Change.PausedAfterPlayers : Change.Paused;
    }

    /// <summary>
    /// Describes the pause state for the <c>status</c> command.
    /// </summary>
    /// <returns>One line.</returns>
    public string Describe()
    {
        if (!_enabled)
        {
            return "off (the world also runs without players)";
        }

        return IsPaused
            ? $"paused since {PausedSince:yyyy-MM-dd HH:mm:ss} (no players connected)"
            : "running (players connected); pauses when the last one leaves";
    }
}
