using System;
using System.Text;
using HarmonyLib;
using SpaceCraft;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;
using NetworkEvent = Unity.Netcode.NetworkEvent;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Diagnostics;

/// <summary>
/// Optional, time-stamped trace of the network layer for diagnosing connection problems.
/// </summary>
/// <remarks>
/// Enabled with <c>[Logging] NetworkTrace</c>. It logs the transport's timeouts once, every transport
/// event except data, every connection approval with its decision, and periodically the state of the
/// underlying UDP driver (bound, listening, receive error code). Data events are not logged.
/// </remarks>
internal sealed class NetworkTrace
{
    /// <summary>Seconds between two driver state lines.</summary>
    private const float DriverStateIntervalSeconds = 5f;

    private UnityTransport _transport;
    private float _nextDriverStateTime;
    private string _lastDriverState;

    /// <summary>Whether tracing is enabled; set once at startup.</summary>
    public static bool Enabled { get; set; }

    /// <summary>
    /// Writes a time-stamped trace line.
    /// </summary>
    /// <param name="message">The message.</param>
    public static void Write(string message)
    {
        if (Enabled)
        {
            DedicatedServerPlugin.Log.LogInfo($"[net {DateTime.Now:HH:mm:ss.fff}] {message}");
        }
    }

    /// <summary>
    /// Starts tracing the given network manager's transport. Call when the session is listening.
    /// </summary>
    /// <param name="networkManager">The network manager of the session.</param>
    public void Attach(NetworkManager networkManager)
    {
        if (!Enabled || networkManager == null || !(networkManager.NetworkConfig.NetworkTransport is UnityTransport transport))
        {
            return;
        }

        _transport = transport;
        _transport.OnTransportEvent += OnTransportEvent;
        Write($"transport timeouts: connect={transport.ConnectTimeoutMS} ms x {transport.MaxConnectAttempts} attempts, " +
              $"disconnect={transport.DisconnectTimeoutMS} ms, heartbeat={transport.HeartbeatTimeoutMS} ms");
    }

    /// <summary>
    /// Logs the driver state when it changes, at most every few seconds. Call once per frame.
    /// </summary>
    public void Tick()
    {
        if (_transport == null || Time.unscaledTime < _nextDriverStateTime)
        {
            return;
        }

        _nextDriverStateTime = Time.unscaledTime + DriverStateIntervalSeconds;
        ref NetworkDriver driver = ref _transport.GetNetworkDriver();
        NetworkManager networkManager = NetworkManager.Singleton;
        string state = driver.IsCreated
            ? $"driver created={driver.IsCreated}, bound={driver.Bound}, listening={driver.Listening}, receiveError={driver.ReceiveErrorCode}"
            : "driver not created";
        state += $", netcode listening={networkManager != null && networkManager.IsListening}, " +
                 $"clients={(networkManager != null ? networkManager.ConnectedClientsIds.Count : 0)}";

        if (state != _lastDriverState)
        {
            _lastDriverState = state;
            Write(state);
        }
    }

    /// <summary>
    /// Stops tracing.
    /// </summary>
    public void Detach()
    {
        if (_transport != null)
        {
            _transport.OnTransportEvent -= OnTransportEvent;
            _transport = null;
        }
    }

    /// <summary>
    /// Logs a transport event other than data.
    /// </summary>
    /// <param name="eventType">The event.</param>
    /// <param name="clientId">Transport client id.</param>
    /// <param name="payload">Event payload (unused).</param>
    /// <param name="receiveTime">Time the event was received.</param>
    private static void OnTransportEvent(NetworkEvent eventType, ulong clientId, ArraySegment<byte> payload, float receiveTime)
    {
        if (eventType != NetworkEvent.Data)
        {
            Write($"transport event {eventType}, transport client {clientId}");
        }
    }
}

/// <summary>
/// Traces every connection approval and its decision when <see cref="NetworkTrace"/> is enabled.
/// </summary>
[HarmonyPatch(typeof(SessionController), "ApprovalCheck")]
internal static class ApprovalTracePatch
{
    /// <summary>
    /// Logs the request and the final decision, after all other postfixes.
    /// </summary>
    /// <param name="request">The connection request.</param>
    /// <param name="response">The decision.</param>
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        NetworkTrace.Write(
            $"approval client #{request.ClientNetworkId}: payload='{Encoding.ASCII.GetString(request.Payload ?? new byte[0])}', " +
            $"approved={response.Approved}, reason='{response.Reason}'");
    }
}
