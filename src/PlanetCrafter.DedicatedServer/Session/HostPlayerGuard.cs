using SpaceCraft;
using Unity.Netcode;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Session;

/// <summary>
/// Keeps the hidden host player alive while nobody controls it.
/// </summary>
/// <remarks>
/// <para>
/// The game requires a local player on the host (<see cref="PlayersManager.GetActivePlayerController"/>
/// is used throughout the code), so the server keeps one. Without input this player would run
/// out of oxygen, water and food, die, respawn and repeat that forever, dropping items each time.
/// </para>
/// <para>
/// The guard uses the game's own API for this, <see cref="PlayerGaugesHandler.SetPauseConsumption"/>,
/// which is also used during interplanetary travel. Because the travel code resets the flag on
/// arrival, the guard checks it periodically and re-applies it.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> a real server-only mode (<c>NetworkManager.StartServer</c>)
/// without a local player would make this unnecessary; until then a server flag on the local
/// player that disables gauges would serve the same purpose.
/// </para>
/// </remarks>
internal sealed class HostPlayerGuard
{
    /// <summary>Seconds between two checks.</summary>
    private const float CheckIntervalSeconds = 2f;

    private float _nextCheckTime;

    /// <summary>
    /// Checks the host player and pauses its gauge consumption if necessary. Call once per frame.
    /// </summary>
    public void Tick()
    {
        if (Time.unscaledTime < _nextCheckTime)
        {
            return;
        }

        _nextCheckTime = Time.unscaledTime + CheckIntervalSeconds;

        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || !networkManager.IsHost)
        {
            return;
        }

        PlayerMainController hostPlayer = Managers.GetManager<PlayersManager>()?.GetActivePlayerController();
        PlayerGaugesHandler gauges = hostPlayer != null ? hostPlayer.GetPlayerGaugesHandler() : null;
        if (gauges == null || !gauges.IsSpawned || gauges.GetPauseConsumption())
        {
            return;
        }

        gauges.SetPauseConsumption(true);
        DedicatedServerPlugin.Log.LogInfo("Paused gauge consumption of the hidden host player.");
    }
}
