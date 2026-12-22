using System;
using System.Collections.Generic;
using System.Linq;
using PlanetCrafter.DedicatedServer.Configuration;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Security;

/// <summary>
/// Decides when a connected player is let into the world and holds back the player's requests until
/// then.
/// </summary>
/// <remarks>
/// <para>
/// The gate exists while the server has a password or a list of allowed players. A connected client is
/// <i>admitted</i> once
/// </para>
/// <list type="number">
/// <item>its game has reported a player name (<c>PlayerMainController.PlayerReadyServerRpc</c>) within
/// <see cref="JoinTimeoutSeconds"/> of connecting, the name is not empty and it is on the list of allowed
/// players, if there is one (<see cref="Patches.PlayerAdmissionPatch"/>), and</item>
/// <item>the player has typed the server password, if there is one (<see cref="PasswordGate"/>).</item>
/// </list>
/// <para>
/// Until then the player is in the world but cannot change it. The server holds back every request the
/// player's game sends (building, picking up, moving items, opening containers, ...) and carries the
/// requests out in their original order once the player is admitted; it discards them when the player
/// is removed (<see cref="Patches.HeldRequestsPatch"/>). Requests are held instead of dropped because
/// the game pairs each answer with its oldest open request (for example
/// <c>InventoriesHandler._callbackAddOrRemoveQueue</c>): after a dropped request every later answer would
/// reach the wrong request, for the rest of the session.
/// </para>
/// <para>
/// Not held: requests that change nothing but the player's own character (the join itself, the
/// character's gauges and animation state; see <see cref="Patches.HeldRequestsPatch"/>) and chat
/// messages, which carry the password (<see cref="Patches.ChatPasswordPatch"/>). The player can also walk around: the game moves every
/// character on its owner's machine (<c>ClientNetworkTransform</c>), so the server cannot stop that.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> check the password and the player in
/// <c>SessionController.ApprovalCheck</c> (the password in the connection payload, the player by a platform
/// account the server can verify), so that a player who may not join never enters the world.
/// </para>
/// </remarks>
internal sealed class AdmissionGate
{
    /// <summary>
    /// Seconds a connected client has to report its player name, i.e. to finish loading the world.
    /// </summary>
    public const float JoinTimeoutSeconds = 120f;

    /// <summary>
    /// Most requests held for one player; a player who sends more is removed. Loading the world alone
    /// sends one request per object of the planet's scene (about 1,400 on a new Prime world:
    /// <c>WorldObjectsHandler.IsWorldObjectFromSceneActiveServerRpc</c>), hence the wide margin.
    /// </summary>
    public const int MaxHeldRequests = 100_000;

    /// <summary>Most payload bytes held for one player; a player who sends more is removed.</summary>
    public const int MaxHeldBytes = 4 * 1024 * 1024;

    private readonly HashSet<string> _allowedPlayers;
    private readonly bool _passwordRequired;
    private readonly HashSet<ulong> _connected = new HashSet<ulong>();
    private readonly HashSet<ulong> _admitted = new HashSet<ulong>();
    private readonly Dictionary<ulong, float> _joinDeadlines = new Dictionary<ulong, float>();
    private readonly Dictionary<ulong, string> _refusedNames = new Dictionary<ulong, string>();
    private readonly Dictionary<ulong, HeldRequests> _held = new Dictionary<ulong, HeldRequests>();
    private readonly Dictionary<ulong, string> _removals = new Dictionary<ulong, string>();

    /// <summary>
    /// Creates the gate for the given settings.
    /// </summary>
    /// <param name="settings">The effective server settings.</param>
    public AdmissionGate(ServerSettings settings)
    {
        _allowedPlayers = new HashSet<string>(settings.AllowedPlayers, StringComparer.Ordinal);
        _passwordRequired = settings.Password.Length > 0;
    }

    /// <summary>
    /// The gate of the running server; <c>null</c> while the server has neither a password nor a list of
    /// allowed players.
    /// </summary>
    public static AdmissionGate Current { get; set; }

    /// <summary>Whether request details are written to the log (<c>[Logging] NetworkTrace</c>).</summary>
    public static bool TraceRequests { get; set; }

    /// <summary>Number of connected players who have not been admitted yet.</summary>
    public int WaitingCount => _connected.Count(clientId => !_admitted.Contains(clientId));

    /// <summary>
    /// Returns whether a client has been admitted. The server's own client always is.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    /// <returns><c>true</c> if the client may change the world.</returns>
    public bool IsAdmitted(ulong clientId)
    {
        return clientId == NetworkManager.ServerClientId || _admitted.Contains(clientId);
    }

    /// <summary>
    /// Returns whether a request of the client must be held: the client has not been admitted, or
    /// requests of it are still waiting to be carried out (later ones must not overtake them).
    /// </summary>
    /// <param name="clientId">Netcode client id of the sender.</param>
    /// <returns><c>true</c> to hold the request.</returns>
    public bool MustHold(ulong clientId)
    {
        return !IsAdmitted(clientId) || _held.ContainsKey(clientId);
    }

    /// <summary>
    /// Returns whether the client was refused because its player name is not on the list.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    /// <returns><c>true</c> for a refused client.</returns>
    public bool IsRefused(ulong clientId)
    {
        return _refusedNames.ContainsKey(clientId);
    }

    /// <summary>
    /// Returns the name a refused client reported.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    /// <param name="playerName">The reported name.</param>
    /// <returns><c>true</c> if the client was refused.</returns>
    public bool TryGetRefusedName(ulong clientId, out string playerName)
    {
        return _refusedNames.TryGetValue(clientId, out playerName);
    }

    /// <summary>
    /// Starts the join of a client that has just connected.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    public void OnClientConnected(ulong clientId)
    {
        if (clientId == NetworkManager.ServerClientId)
        {
            return;
        }

        _connected.Add(clientId);
        _joinDeadlines[clientId] = Time.realtimeSinceStartup + JoinTimeoutSeconds;
    }

    /// <summary>
    /// Checks the player name a client has reported. Called when <c>PlayerReadyServerRpc</c> executes.
    /// </summary>
    /// <param name="clientId">Netcode client id of the sender.</param>
    /// <param name="playerName">The reported name.</param>
    /// <returns><c>false</c> if the name is not on the list; the client is then removed in the next frame.</returns>
    public bool OnPlayerReady(ulong clientId, string playerName)
    {
        string name = (playerName ?? string.Empty).Trim();
        if (_refusedNames.ContainsKey(clientId))
        {
            return false;
        }

        if (name.Length == 0)
        {
            // The game's own clients always send a name; without one, the password prompt would never start.
            _refusedNames[clientId] = name;
            DedicatedServerPlugin.Log.LogWarning($"Refusing client #{clientId}: its game reported an empty player name.");
            _removals[clientId] = "No player name.";
            return false;
        }

        if (_allowedPlayers.Count > 0 && !_allowedPlayers.Contains(name))
        {
            _refusedNames[clientId] = name;
            DedicatedServerPlugin.Log.LogWarning(
                $"Refusing player '{name}' (client #{clientId}): the name is not on the list of allowed players ([Security] AllowedPlayers).");
            _removals[clientId] = "This server only lets in the players on its list.";
            return false;
        }

        // With a password, the join deadline stays until the password prompt has started
        // (OnPasswordRequested), which has its own deadline.
        if (!_passwordRequired)
        {
            Admit(clientId);
        }

        return true;
    }

    /// <summary>
    /// Notes that the password prompt for a client has started; from now on the password's own time
    /// limit applies instead of <see cref="JoinTimeoutSeconds"/>.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    public void OnPasswordRequested(ulong clientId)
    {
        _joinDeadlines.Remove(clientId);
    }

    /// <summary>
    /// Admits a client: its held requests are carried out on the next <see cref="Tick"/> and later
    /// requests are no longer held.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    public void Admit(ulong clientId)
    {
        if (!_connected.Contains(clientId) || _refusedNames.ContainsKey(clientId))
        {
            return;
        }

        _admitted.Add(clientId);
        _joinDeadlines.Remove(clientId);
    }

    /// <summary>
    /// Keeps a request of a client that has not been admitted yet.
    /// </summary>
    /// <param name="clientId">Netcode client id of the sender.</param>
    /// <param name="request">The request.</param>
    public void Hold(ulong clientId, HeldRequest request)
    {
        if (!_connected.Contains(clientId) || _removals.ContainsKey(clientId))
        {
            return;
        }

        if (!_held.TryGetValue(clientId, out HeldRequests held))
        {
            held = new HeldRequests();
            _held[clientId] = held;
            DedicatedServerPlugin.Log.LogInfo($"Holding back the requests of client #{clientId} until the player is logged in.");
        }

        held.Add(request);
        if (TraceRequests)
        {
            DedicatedServerPlugin.Log.LogInfo($"[Trace] Held {request.Name} of client #{clientId} ({held.Count} held).");
        }

        if (held.Count > MaxHeldRequests || held.Bytes > MaxHeldBytes)
        {
            DedicatedServerPlugin.Log.LogWarning(
                $"Client #{clientId} sent more than {MaxHeldRequests} requests or {MaxHeldBytes / (1024 * 1024)} MiB before logging in.");
            _removals[clientId] = "Too many requests before logging in.";
        }
    }

    /// <summary>
    /// Forgets a client that has left and discards its held requests.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    public void OnClientDisconnected(ulong clientId)
    {
        if (_held.TryGetValue(clientId, out HeldRequests held))
        {
            DedicatedServerPlugin.Log.LogInfo($"Discarded {held.Count} held requests of client #{clientId}.");
        }

        _connected.Remove(clientId);
        _admitted.Remove(clientId);
        _joinDeadlines.Remove(clientId);
        _refusedNames.Remove(clientId);
        _held.Remove(clientId);
        _removals.Remove(clientId);
    }

    /// <summary>
    /// Removes refused clients and clients that did not finish joining in time, and carries out the held
    /// requests of admitted players. Call once per frame.
    /// </summary>
    public void Tick()
    {
        if (_connected.Count == 0)
        {
            return;
        }

        float now = Time.realtimeSinceStartup;
        foreach (KeyValuePair<ulong, float> entry in _joinDeadlines.ToArray())
        {
            if (now >= entry.Value && !_removals.ContainsKey(entry.Key))
            {
                DedicatedServerPlugin.Log.LogWarning(
                    $"Removing client #{entry.Key}: its game did not report a player name within {JoinTimeoutSeconds} s.");
                _removals[entry.Key] = "Joining took too long.";
            }
        }

        foreach (KeyValuePair<ulong, string> removal in _removals.ToArray())
        {
            _removals.Remove(removal.Key);
            _joinDeadlines.Remove(removal.Key);
            if (_held.TryGetValue(removal.Key, out HeldRequests discarded))
            {
                DedicatedServerPlugin.Log.LogInfo($"Discarded {discarded.Count} held requests of client #{removal.Key}.");
                _held.Remove(removal.Key);
            }

            NetworkManager networkManager = NetworkManager.Singleton;
            if (networkManager != null && networkManager.IsServer && networkManager.ConnectedClients.ContainsKey(removal.Key))
            {
                networkManager.DisconnectClient(removal.Key, removal.Value);
            }
        }

        foreach (ulong clientId in _held.Keys.Where(_admitted.Contains).ToArray())
        {
            HeldRequests held = _held[clientId];
            _held.Remove(clientId);
            int carriedOut = held.CarryOut(clientId);
            DedicatedServerPlugin.Log.LogInfo(
                $"Carried out {carriedOut} of {held.Count} requests ({held.Bytes / 1024.0:0.#} KiB) that client #{clientId} sent before logging in.");
        }
    }

    /// <summary>
    /// A request (RPC) of a client, held until the client is admitted.
    /// </summary>
    internal sealed class HeldRequest
    {
        private readonly NetworkBehaviour _target;
        private readonly NetworkBehaviour.RpcReceiveHandler _handler;
        private readonly byte[] _payload;
        private readonly int _length;
        private readonly __RpcParams _parameters;

        /// <summary>
        /// Keeps a request. The payload is copied, because Netcode reuses the receive buffer.
        /// </summary>
        /// <param name="target">The network behaviour the RPC was sent to.</param>
        /// <param name="handler">The RPC's original receive handler.</param>
        /// <param name="payload">The RPC's arguments as received.</param>
        /// <param name="parameters">The RPC's parameters, including the sender.</param>
        /// <param name="name">Type and method name of the RPC, for the log.</param>
        public HeldRequest(NetworkBehaviour target, NetworkBehaviour.RpcReceiveHandler handler, FastBufferReader payload,
            __RpcParams parameters, string name)
        {
            _target = target;
            _handler = handler;
            _length = payload.Length;
            // One spare byte: FastBufferReader cannot be created from an empty managed array.
            _payload = new byte[_length + 1];
            Array.Copy(payload.ToArray(), _payload, _length);
            _parameters = parameters;
            Name = name;
        }

        /// <summary>Type and method name of the RPC.</summary>
        public string Name { get; }

        /// <summary>Size of the payload in bytes.</summary>
        public int Length => _length;

        /// <summary>
        /// Runs the RPC's original handler, as Netcode would have when the request arrived.
        /// </summary>
        /// <returns><c>false</c> if the target no longer exists.</returns>
        public bool CarryOut()
        {
            if (_target == null || !_target.IsSpawned)
            {
                return false;
            }

            var reader = new FastBufferReader(_payload, Allocator.Temp, _length);
            try
            {
                _handler(_target, reader, _parameters);
            }
            finally
            {
                reader.Dispose();
            }

            return true;
        }
    }

    /// <summary>
    /// The held requests of one client, in the order they arrived.
    /// </summary>
    private sealed class HeldRequests
    {
        private readonly List<HeldRequest> _requests = new List<HeldRequest>();

        /// <summary>Number of held requests.</summary>
        public int Count => _requests.Count;

        /// <summary>Total payload size in bytes.</summary>
        public int Bytes { get; private set; }

        /// <summary>
        /// Appends a request.
        /// </summary>
        /// <param name="request">The request.</param>
        public void Add(HeldRequest request)
        {
            _requests.Add(request);
            Bytes += request.Length;
        }

        /// <summary>
        /// Carries out all requests in their original order.
        /// </summary>
        /// <param name="clientId">Netcode client id of the sender, for the log.</param>
        /// <returns>Number of requests carried out; requests to objects that no longer exist are skipped.</returns>
        public int CarryOut(ulong clientId)
        {
            int carriedOut = 0;
            foreach (HeldRequest request in _requests)
            {
                try
                {
                    if (request.CarryOut())
                    {
                        carriedOut++;
                    }
                }
                catch (Exception exception)
                {
                    DedicatedServerPlugin.Log.LogWarning($"Held request {request.Name} of client #{clientId} failed: {exception}");
                }
            }

            return carriedOut;
        }
    }
}
