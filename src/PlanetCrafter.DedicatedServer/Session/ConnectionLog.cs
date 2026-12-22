using System.Collections;
using System.Collections.Generic;
using PlanetCrafter.DedicatedServer.Dlc;
using PlanetCrafter.DedicatedServer.Security;
using SpaceCraft;
using Unity.Netcode;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Session;

/// <summary>
/// Writes player connections and disconnections to the server log.
/// </summary>
/// <remarks>
/// The game logs joins with <c>Debug.Log</c>, which its log filter hides. The server listens to
/// <see cref="NetworkManager"/> connection events instead. The player's name is only known after the
/// client has sent it (<c>PlayerMainController.PlayerReadyServerRpc</c>), so the join message waits
/// for the player object to report a name.
/// </remarks>
internal sealed class ConnectionLog
{
    /// <summary>Maximum time to wait for a connected client to report its player name.</summary>
    private const float NameTimeoutSeconds = AdmissionGate.JoinTimeoutSeconds;

    private readonly Dictionary<ulong, string> _names = new Dictionary<ulong, string>();
    private MonoBehaviour _runner;
    private NetworkManager _networkManager;

    /// <summary>
    /// Starts listening to the connection events of the running session.
    /// </summary>
    /// <param name="runner">Component used to run coroutines.</param>
    /// <param name="networkManager">The network manager of the session.</param>
    public void Attach(MonoBehaviour runner, NetworkManager networkManager)
    {
        Detach();
        _runner = runner;
        _networkManager = networkManager;
        _networkManager.OnClientConnectedCallback += OnClientConnected;
        _networkManager.OnClientDisconnectCallback += OnClientDisconnected;
    }

    /// <summary>
    /// Stops listening to connection events.
    /// </summary>
    public void Detach()
    {
        if (_networkManager != null)
        {
            _networkManager.OnClientConnectedCallback -= OnClientConnected;
            _networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }

        _networkManager = null;
        _names.Clear();
    }

    /// <summary>
    /// Logs a new connection and waits for the player's name.
    /// </summary>
    /// <param name="clientId">Netcode client id of the new connection.</param>
    private void OnClientConnected(ulong clientId)
    {
        if (clientId == NetworkManager.ServerClientId)
        {
            return;
        }

        DedicatedServerPlugin.Log.LogInfo($"Client #{clientId} connected.");
        AdmissionGate.Current?.OnClientConnected(clientId);
        _runner.StartCoroutine(LogJoinWhenNamed(clientId));
    }

    /// <summary>
    /// Logs a disconnection.
    /// </summary>
    /// <param name="clientId">Netcode client id of the closed connection.</param>
    private void OnClientDisconnected(ulong clientId)
    {
        if (clientId == NetworkManager.ServerClientId)
        {
            return;
        }

        string name = _names.TryGetValue(clientId, out string known) ? known
            : AdmissionGate.Current != null && AdmissionGate.Current.TryGetRefusedName(clientId, out string refused) && refused.Length > 0 ? refused
            : "<unknown>";
        _names.Remove(clientId);
        DlcAccess.ForgetClient(clientId);
        PasswordGate.Current?.OnClientDisconnected(clientId);
        AdmissionGate.Current?.OnClientDisconnected(clientId);
        DedicatedServerPlugin.Log.LogMessage($"Player '{name}' left (client #{clientId}).");
    }

    /// <summary>
    /// Waits until the client's player object reports a name and logs the join.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    /// <returns>The coroutine.</returns>
    private IEnumerator LogJoinWhenNamed(ulong clientId)
    {
        float deadline = Time.realtimeSinceStartup + NameTimeoutSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (_networkManager == null || !_networkManager.ConnectedClients.ContainsKey(clientId))
            {
                yield break;
            }

            PlayerMainController player = Managers.GetManager<PlayersManager>()?.GetOwnedPlayerController(clientId);
            if (player != null && !string.IsNullOrEmpty(player.playerName))
            {
                string playerName = player.playerName;
                _names[clientId] = playerName;
                DedicatedServerPlugin.Log.LogMessage(
                    $"Player '{playerName}' joined (client #{clientId}, {_networkManager.ConnectedClientsIds.Count - 1} connected).");

                // With a server password, the player is admitted (AdmissionGate) and may confirm a DLC
                // planet only after logging in. Without one, PlayerAdmissionPatch has already admitted them.
                if (PasswordGate.Current != null)
                {
                    AdmissionGate.Current?.OnPasswordRequested(clientId);
                    PasswordGate.Current.OnPlayerJoined(clientId, playerName, () =>
                    {
                        AdmissionGate.Current?.Admit(clientId);
                        DlcAccess.ConfirmFromPlayer(clientId, playerName);
                    });
                }
                else
                {
                    DlcAccess.ConfirmFromPlayer(clientId, playerName);
                }

                yield break;
            }

            yield return new WaitForSecondsRealtime(0.5f);
        }

        // With an admission gate, the gate removes the client (AdmissionGate.JoinTimeoutSeconds).
        if (AdmissionGate.Current == null)
        {
            DedicatedServerPlugin.Log.LogWarning($"Client #{clientId} did not finish joining within {NameTimeoutSeconds} s.");
        }
    }
}
