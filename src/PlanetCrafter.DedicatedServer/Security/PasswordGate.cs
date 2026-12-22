using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using PlanetCrafter.DedicatedServer.Configuration;
using SpaceCraft;
using Unity.Netcode;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Security;

/// <summary>
/// Asks every player who joins for the server password in the chat and removes players who do not
/// give it in time.
/// </summary>
/// <remarks>
/// <para>
/// Flow: when a player has joined (their player object reports a name), the server writes a prompt
/// into the chat and repeats it every <see cref="ReminderIntervalSeconds"/> seconds. Every chat message
/// of a player who has not logged in yet is taken as a password attempt and never shown to anybody
/// (<see cref="Patches.ChatPasswordPatch"/>), the sender included. The right password logs the player
/// in; the player is removed (<see cref="NetworkManager.DisconnectClient(ulong, string)"/>) after too
/// many wrong attempts or when the time is up. Each join needs the password again.
/// </para>
/// <para>
/// Messages go through the game's own chat (<c>ChatHandler.ReceiveChatMessageClientRpc</c>), which
/// sends to all players; the prompt therefore names the player it is meant for. The password itself
/// never appears in the chat or in the log.
/// </para>
/// <para>
/// Until a player has logged in, they are in the world for at most the configured time: they can walk
/// around and look, but the server holds back everything they do to the world (<see cref="AdmissionGate"/>).
/// A password protects the server against strangers who know its address, not against players who know
/// the password.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> a password field in the direct-IP dialog, sent in the
/// connection payload and checked in <c>SessionController.ApprovalCheck</c>, so that a wrong password
/// never enters the world.
/// </para>
/// </remarks>
internal sealed class PasswordGate
{
    /// <summary>Seconds between two reminders while a player has not logged in.</summary>
    private const float ReminderIntervalSeconds = 10f;

    /// <summary>The game's chat RPC that shows a message to all players.</summary>
    private static readonly System.Reflection.MethodInfo ReceiveChatMessageClientRpc =
        AccessTools.Method(typeof(ChatHandler), "ReceiveChatMessageClientRpc", new[] { typeof(ulong), typeof(string) });

    private readonly ServerSettings _settings;
    private readonly Dictionary<ulong, PendingLogin> _pending = new Dictionary<ulong, PendingLogin>();

    /// <summary>
    /// Chat messages to send on the next <see cref="Tick"/>. Replies to a password attempt are created
    /// while the chat RPC executes on the server; a client RPC of the same chat handler sent from there
    /// would only run locally (Netcode executes host RPCs nested), so they wait for the next frame.
    /// </summary>
    private readonly Queue<string> _outbox = new Queue<string>();

    /// <summary>
    /// Creates the gate for the given settings.
    /// </summary>
    /// <param name="settings">The effective server settings.</param>
    public PasswordGate(ServerSettings settings)
    {
        _settings = settings;
    }

    /// <summary>The gate of the running server; <c>null</c> while no password is configured.</summary>
    public static PasswordGate Current { get; set; }

    /// <summary>Number of players who have joined but not logged in yet.</summary>
    public int PendingCount => _pending.Count;

    /// <summary>
    /// Returns whether a client has joined but not logged in yet.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    /// <returns><c>true</c> while the player still has to give the password.</returns>
    public bool IsPending(ulong clientId)
    {
        return _pending.ContainsKey(clientId);
    }

    /// <summary>
    /// Starts the login of a player who has just joined.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    /// <param name="playerName">The player's name.</param>
    /// <param name="onLoggedIn">Called once the player has given the right password.</param>
    public void OnPlayerJoined(ulong clientId, string playerName, Action onLoggedIn)
    {
        float now = Time.realtimeSinceStartup;
        _pending[clientId] = new PendingLogin(playerName, now + _settings.PasswordTimeoutSeconds, onLoggedIn)
        {
            NextReminderTime = now,
        };
        DedicatedServerPlugin.Log.LogInfo(
            $"Player '{playerName}' has {_settings.PasswordTimeoutSeconds} s to type the server password.");
    }

    /// <summary>
    /// Forgets a client that has left.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    public void OnClientDisconnected(ulong clientId)
    {
        _pending.Remove(clientId);
    }

    /// <summary>
    /// Handles a chat message on its way through the server.
    /// </summary>
    /// <param name="clientId">Netcode client id of the sender.</param>
    /// <param name="message">The message.</param>
    /// <returns><c>true</c> if the message was a password attempt and must not be passed on.</returns>
    public bool HandleChatMessage(ulong clientId, string message)
    {
        if (!_pending.TryGetValue(clientId, out PendingLogin login))
        {
            return false;
        }

        if (IsPassword(message))
        {
            _pending.Remove(clientId);
            DedicatedServerPlugin.Log.LogMessage($"Player '{login.PlayerName}' logged in with the server password.");
            _outbox.Enqueue(Format(_settings.PasswordAcceptedMessage, login));
            login.OnLoggedIn?.Invoke();
            return true;
        }

        login.Attempts++;
        int left = _settings.PasswordAttempts - login.Attempts;
        DedicatedServerPlugin.Log.LogWarning($"Player '{login.PlayerName}' typed a wrong server password ({login.Attempts}/{_settings.PasswordAttempts}).");
        if (left <= 0)
        {
            Remove(clientId, login, "Wrong server password.", "too many wrong passwords");
        }
        else
        {
            _outbox.Enqueue(Format(_settings.PasswordWrongMessage, login, left));
        }

        return true;
    }

    /// <summary>
    /// Sends queued replies and reminders and removes players whose time is up. Call once per frame.
    /// </summary>
    public void Tick()
    {
        while (_outbox.Count > 0)
        {
            Broadcast(_outbox.Dequeue());
        }

        if (_pending.Count == 0)
        {
            return;
        }

        float now = Time.realtimeSinceStartup;
        foreach (KeyValuePair<ulong, PendingLogin> entry in _pending.ToArray())
        {
            PendingLogin login = entry.Value;
            if (now >= login.Deadline)
            {
                Remove(entry.Key, login, "The server password was not typed in time.",
                    $"no password within {_settings.PasswordTimeoutSeconds} s");
            }
            else if (now >= login.NextReminderTime)
            {
                login.NextReminderTime = now + ReminderIntervalSeconds;
                Broadcast(Format(_settings.PasswordPrompt, login, secondsLeft: Mathf.CeilToInt(login.Deadline - now)));
            }
        }
    }

    /// <summary>
    /// Compares a chat message with the password (surrounding spaces ignored, case-sensitive).
    /// </summary>
    /// <param name="message">The chat message.</param>
    /// <returns><c>true</c> if it is the password.</returns>
    private bool IsPassword(string message)
    {
        string attempt = (message ?? string.Empty).Trim();
        string password = _settings.Password;
        int difference = attempt.Length ^ password.Length;
        for (int i = 0; i < Math.Min(attempt.Length, password.Length); i++)
        {
            difference |= attempt[i] ^ password[i];
        }

        return difference == 0;
    }

    /// <summary>
    /// Disconnects a player who did not log in.
    /// </summary>
    /// <param name="clientId">Netcode client id.</param>
    /// <param name="login">The pending login.</param>
    /// <param name="reason">Reason sent to the player.</param>
    /// <param name="logReason">Reason for the server log.</param>
    private void Remove(ulong clientId, PendingLogin login, string reason, string logReason)
    {
        _pending.Remove(clientId);
        DedicatedServerPlugin.Log.LogWarning($"Removing player '{login.PlayerName}' (client #{clientId}): {logReason}.");
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager != null && networkManager.IsServer && networkManager.ConnectedClients.ContainsKey(clientId))
        {
            networkManager.DisconnectClient(clientId, reason);
        }
    }

    /// <summary>
    /// Shows a message to all players in the chat, sent by the server's own player.
    /// </summary>
    /// <param name="message">The message.</param>
    private static void Broadcast(string message)
    {
        ChatHandler chat = ChatHandler.Instance;
        if (chat == null || !chat.IsSpawned || ReceiveChatMessageClientRpc == null)
        {
            DedicatedServerPlugin.Log.LogWarning($"Cannot send to the chat: {message}");
            return;
        }

        ReceiveChatMessageClientRpc.Invoke(chat, new object[] { NetworkManager.ServerClientId, message });
    }

    /// <summary>
    /// Fills the placeholders <c>{player}</c>, <c>{seconds}</c> and <c>{attempts}</c> of a message.
    /// </summary>
    /// <param name="template">The configured message.</param>
    /// <param name="login">The pending login.</param>
    /// <param name="attemptsLeft">Attempts left.</param>
    /// <param name="secondsLeft">Seconds left.</param>
    /// <returns>The message.</returns>
    private static string Format(string template, PendingLogin login, int attemptsLeft = 0, int secondsLeft = 0)
    {
        return template
            .Replace("{player}", login.PlayerName)
            .Replace("{seconds}", secondsLeft.ToString())
            .Replace("{attempts}", attemptsLeft.ToString());
    }

    /// <summary>
    /// A player who has joined and not logged in yet.
    /// </summary>
    private sealed class PendingLogin
    {
        /// <summary>
        /// Creates a pending login.
        /// </summary>
        /// <param name="playerName">The player's name.</param>
        /// <param name="deadline">Real time by which the password must be given.</param>
        /// <param name="onLoggedIn">Called once the player has logged in.</param>
        public PendingLogin(string playerName, float deadline, Action onLoggedIn)
        {
            PlayerName = playerName;
            Deadline = deadline;
            OnLoggedIn = onLoggedIn;
        }

        /// <summary>The player's name.</summary>
        public string PlayerName { get; }

        /// <summary>Real time (<c>Time.realtimeSinceStartup</c>) by which the password must be given.</summary>
        public float Deadline { get; }

        /// <summary>Called once the player has logged in.</summary>
        public Action OnLoggedIn { get; }

        /// <summary>Wrong attempts so far.</summary>
        public int Attempts { get; set; }

        /// <summary>When the next reminder is due.</summary>
        public float NextReminderTime { get; set; }
    }
}
