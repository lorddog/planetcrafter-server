using System.Collections;
using BepInEx.Logging;
using SpaceCraft;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Diagnostics;

/// <summary>
/// Logs the state of a starting session: network backend, transport endpoint and world readiness.
/// </summary>
internal static class SessionReport
{
    /// <summary>Maximum time to wait for the network manager to start listening.</summary>
    private const float ListeningTimeoutSeconds = 120f;

    /// <summary>Maximum time to wait for the planet and the host player to be ready.</summary>
    private const float WorldReadyTimeoutSeconds = 600f;

    /// <summary>
    /// Waits for the session to start and logs its state. Run as a coroutine after the main scene has loaded.
    /// </summary>
    /// <param name="log">Destination of the report.</param>
    /// <returns>The coroutine.</returns>
    public static IEnumerator Run(ManualLogSource log)
    {
        float startTime = Time.realtimeSinceStartup;
        while (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            if (Time.realtimeSinceStartup - startTime > ListeningTimeoutSeconds)
            {
                log.LogError($"The network session did not start within {ListeningTimeoutSeconds} s.");
                yield break;
            }

            yield return new WaitForSecondsRealtime(0.5f);
        }

        NetworkManager networkManager = NetworkManager.Singleton;
        log.LogInfo($"Session listening after {Time.realtimeSinceStartup - startTime:0.0} s: " +
                    $"backend={NetworkBackendProvider.GetActiveBackend()?.GetType().Name}, " +
                    $"transport={networkManager.NetworkConfig.NetworkTransport?.GetType().Name}, " +
                    $"isServer={networkManager.IsServer}, isHost={networkManager.IsHost}");

        if (networkManager.NetworkConfig.NetworkTransport is UnityTransport unityTransport)
        {
            UnityTransport.ConnectionAddressData data = unityTransport.ConnectionData;
            log.LogInfo($"UnityTransport endpoint: listen={data.ListenEndPoint}, address={data.Address}, port={data.Port}");
        }

        startTime = Time.realtimeSinceStartup;
        while (Managers.GetManager<PlayersManager>()?.GetActivePlayerController() == null)
        {
            if (Time.realtimeSinceStartup - startTime > WorldReadyTimeoutSeconds)
            {
                log.LogError($"The world was not ready within {WorldReadyTimeoutSeconds} s (no host player spawned).");
                yield break;
            }

            yield return new WaitForSecondsRealtime(0.5f);
        }

        PlanetData planet = Managers.GetManager<PlanetLoader>()?.GetCurrentPlanetData();
        log.LogInfo($"World ready after {Time.realtimeSinceStartup - startTime:0.0} s: planet='{planet?.id}', " +
                    $"save='{Managers.GetManager<SavedDataHandler>()?.GetCurrentSaveFileName()}', " +
                    $"frameRateLimit={Application.targetFrameRate}");
    }
}
