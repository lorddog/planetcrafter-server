using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using PlanetCrafter.DedicatedServer.Commands;
using PlanetCrafter.DedicatedServer.Configuration;
using PlanetCrafter.DedicatedServer.Diagnostics;
using PlanetCrafter.DedicatedServer.Dlc;
using PlanetCrafter.DedicatedServer.Networking;
using PlanetCrafter.DedicatedServer.Patches;
using PlanetCrafter.DedicatedServer.Security;
using PlanetCrafter.DedicatedServer.Session;
using SpaceCraft;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PlanetCrafter.DedicatedServer;

/// <summary>
/// Entry point of the dedicated server plugin.
/// </summary>
/// <remarks>
/// <para>
/// The plugin turns a regular Planet Crafter installation into a headless dedicated server.
/// It is written as a reference for the game's developers: wherever the game's behavior has to
/// be changed, the corresponding patch documents the equivalent change in the game's source.
/// </para>
/// <para>
/// Lifecycle:
/// </para>
/// <list type="number">
/// <item>On load the plugin resolves its settings, redirects the save directory, writes
/// <c>Server.conf</c> and applies its patches.</item>
/// <item>When the main menu appears it loads the configured world as direct-IP host. If the server
/// has no world yet, it creates one first, as "New game" in the main menu would.</item>
/// <item>While the world runs it keeps the hidden host player alive, saves periodically, pauses the
/// world while no player is connected if configured (<see cref="AutoPause"/>) and executes operator
/// commands from standard input and from command files (<see cref="CommandInbox"/>).</item>
/// <item>On <c>stop</c> or when Unity reports a quit request, it saves the world and exits.
/// If the game ever returns to the main menu (the session failed or ended), the process exits with
/// a non-zero code so that a supervisor (e.g. Docker) can restart it.</item>
/// </list>
/// <para>
/// Start the game with <c>-batchmode -nographics</c> to run it without a window or GPU.
/// </para>
/// </remarks>
[BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
public sealed class DedicatedServerPlugin : BaseUnityPlugin, IServerControl
{
    /// <summary>Delay before the platform report is written, so that platform SDKs can finish initializing.</summary>
    private const float PlatformReportDelaySeconds = 2f;

    /// <summary>Exit code used when the server stops normally.</summary>
    private const int ExitCodeOk = 0;

    /// <summary>Exit code used when the session cannot be started or ends unexpectedly.</summary>
    private const int ExitCodeSessionFailed = 1;

    /// <summary>
    /// Exit code used when the settings prevent the server from starting (for example an unknown
    /// starting planet). Restarting does not help, so supervisors should not restart on this code.
    /// </summary>
    private const int ExitCodeConfigurationError = 2;

    private readonly ConsoleInput _consoleInput = new ConsoleInput();
    private readonly HostPlayerGuard _hostPlayerGuard = new HostPlayerGuard();
    private readonly SimulationClockGuard _simulationClockGuard = new SimulationClockGuard();
    private readonly ConnectionLog _connectionLog = new ConnectionLog();
    private readonly NetworkTrace _networkTrace = new NetworkTrace();

    private ServerSettings _settings;
    private WorldSaver _worldSaver;
    private AutoPause _autoPause = new AutoPause(enabled: false);
    private ServerCommands _commands;
    private CommandInbox _commandInbox;
    private Harmony _harmony;

    private bool _serverStartScheduled;
    private bool _worldReady;
    private bool _shutdownStarted;
    private bool _quitAllowed;
    private bool _frameRateOverrideLogged;
    private float _averageFrameTime = 1f / 30f;
    private DateTime _worldReadyTime;

    /// <summary>Shared logger of the plugin, available after <see cref="Awake"/>.</summary>
    internal static ManualLogSource Log { get; private set; }

    /// <summary>
    /// Called by BepInEx when the plugin is loaded, before the first scene is active.
    /// </summary>
    private void Awake()
    {
        Log = Logger;
        _settings = ServerSettings.Load(Config, Paths.GameRootPath, Log);

        if (!_settings.Enabled)
        {
            Log.LogInfo($"{PluginInfo.Name} {PluginInfo.Version} is disabled in the configuration; the game starts normally.");
            return;
        }

        Log.LogInfo($"{PluginInfo.Name} {PluginInfo.Version} starting (batch mode: {Application.isBatchMode}).");
        Log.LogInfo($"Settings: {_settings}");

        if (!Application.isBatchMode)
        {
            Log.LogWarning("The game is not running in batch mode. Start it with -batchmode -nographics for a headless server.");
        }

        Directory.CreateDirectory(_settings.DataDirectory);
        ServerConfFile.Write(_settings);

        SaveDirectoryPatch.TargetDirectory = _settings.DataDirectory;
        ListenAddressPatch.ListenAddress = _settings.ListenAddress;
        GameLogLevelPatch.LogLevel = _settings.GameLogLevel;
        PlayerIdentityPatch.HostPlayerName = _settings.ServerName;
        HostPlayerVisibilityPatch.Enabled = _settings.HideHostPlayer;
        NetworkTrace.Enabled = _settings.NetworkTrace;
        DlcAccess.Initialize(_settings);
        PasswordGate.Current = _settings.Password.Length > 0 ? new PasswordGate(_settings) : null;
        AdmissionGate.Current = _settings.Password.Length > 0 || _settings.AllowedPlayers.Count > 0 ? new AdmissionGate(_settings) : null;
        AdmissionGate.TraceRequests = _settings.NetworkTrace;
        _harmony = new Harmony(PluginInfo.Guid);
        _harmony.PatchAll(typeof(DedicatedServerPlugin).Assembly);
        if (HeldRequestsPatch.RegisteredTypeCount > 0)
        {
            Log.LogWarning($"{HeldRequestsPatch.RegisteredTypeCount} network types registered their RPCs before the server's patches; " +
                           "their requests are not held back for players who have not logged in.");
        }

        _worldSaver = new WorldSaver(_settings);
        _autoPause = new AutoPause(_settings.AutoPause);
        if (_settings.IgnoreIcmpPortUnreachable)
        {
            UdpConnectionResetFix.Install();
        }
        _commands = new ServerCommands(this);
        _commandInbox = new CommandInbox(_settings.DataDirectory);

        ApplyFrameRateLimit();
        SceneManager.sceneLoaded += OnSceneLoaded;
        Application.wantsToQuit += OnWantsToQuit;
        _consoleInput.Start();
    }

    /// <summary>
    /// Runs the per-frame server tasks: frame rate limit, commands, host player and auto-save.
    /// </summary>
    private void Update()
    {
        if (_settings is not { Enabled: true })
        {
            return;
        }

        _averageFrameTime = Mathf.Lerp(_averageFrameTime, Time.unscaledDeltaTime, 0.05f);
        EnforceFrameRateLimit();
        _simulationClockGuard.Tick(_autoPause.TimeScale);

        while (_consoleInput.TryDequeue(out string line))
        {
            _commands.Execute(line);
        }

        foreach (string line in _commandInbox.Poll(Time.realtimeSinceStartup))
        {
            _commands.Execute(line);
        }

        if (!_worldReady && WorldSaver.IsWorldReady)
        {
            _worldReady = true;
            _worldReadyTime = DateTime.Now;
            _worldSaver.StartAutoSave();
            _connectionLog.Attach(this, NetworkManager.Singleton);
            _networkTrace.Attach(NetworkManager.Singleton);
            foreach (string unknown in DlcAccess.GetUnknownConfiguredPlanets())
            {
                Log.LogWarning($"[Dlc] EnabledPlanets names '{unknown}', which is not a DLC planet of this game version.");
            }

            foreach (string line in DlcAccess.Describe())
            {
                Log.LogInfo(line);
            }

            if (AdmissionGate.Current != null)
            {
                Log.LogInfo($"Requests of players who have not logged in are held back ({HeldRequestsPatch.WrappedCount} RPC methods watched so far).");
            }

            Log.LogMessage($"Server '{_settings.ServerName}' is ready: world '{Managers.GetManager<SavedDataHandler>().GetCurrentSaveFileName()}' " +
                           $"on {_settings.ListenAddress}:{_settings.Port}. Type 'help' for commands.");
        }

        if (_worldReady && !_shutdownStarted)
        {
            _hostPlayerGuard.Tick();
            switch (_autoPause.Tick())
            {
                case AutoPause.Change.PausedAfterPlayers:
                    // Nothing changes while paused: one save, none until the world continues.
                    StartCoroutine(SaveWhenPaused());
                    break;
                case AutoPause.Change.Resumed:
                    _worldSaver.RestartAutoSaveTimer();
                    break;
            }

            if (!_autoPause.IsPaused)
            {
                _worldSaver.Tick(this);
            }

            _networkTrace.Tick();
            PasswordGate.Current?.Tick();
            AdmissionGate.Current?.Tick();
        }
    }

    /// <summary>
    /// Removes patches and event handlers when the plugin object is destroyed.
    /// </summary>
    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Application.wantsToQuit -= OnWantsToQuit;
        _connectionLog.Detach();
        _networkTrace.Detach();
        _harmony?.UnpatchSelf();
    }

    /// <inheritdoc />
    public void RequestSave()
    {
        StartCoroutine(_worldSaver.Save("save command"));
    }

    /// <inheritdoc />
    public void RequestShutdown(string reason)
    {
        if (_shutdownStarted)
        {
            Log.LogInfo("Shutdown is already in progress.");
            return;
        }

        _shutdownStarted = true;
        StartCoroutine(Shutdown(reason));
    }

    /// <inheritdoc />
    public IEnumerable<string> GetStatus()
    {
        SavedDataHandler savedData = Managers.GetManager<SavedDataHandler>();
        PlanetData planet = Managers.GetManager<PlanetLoader>()?.GetCurrentPlanetData();
        NetworkManager networkManager = NetworkManager.Singleton;
        int clientCount = networkManager != null && networkManager.IsServer ? networkManager.ConnectedClientsIds.Count - 1 : 0;

        yield return $"World:    {savedData?.GetCurrentSaveFileName() ?? "-"} (planet {planet?.id ?? "-"})";
        yield return $"Endpoint: {_settings.ListenAddress}:{_settings.Port}, listening: {networkManager != null && networkManager.IsListening}";
        yield return $"Players:  {Math.Max(0, clientCount)} connected (not counting the hidden host)" +
                     (AdmissionGate.Current == null ? string.Empty : $", {AdmissionGate.Current.WaitingCount} not logged in yet");
        yield return $"Access:   {(_settings.Password.Length == 0 ? "no password" : "password")}, " +
                     (_settings.AllowedPlayers.Count == 0 ? "anybody may join" : $"{_settings.AllowedPlayers.Count} allowed player names");
        yield return $"Pause:    {_autoPause.Describe()}";
        yield return $"Uptime:   {(_worldReady ? (DateTime.Now - _worldReadyTime).ToString(@"d\.hh\:mm\:ss") : "world not ready")}";
        yield return $"Saved:    {_worldSaver.LastSaveTime?.ToString("yyyy-MM-dd HH:mm:ss") ?? "not yet"}";
        yield return $"Perf:     {1f / Mathf.Max(0.0001f, _averageFrameTime):0.0} fps (limit {_settings.TargetFrameRate}), " +
                     $"time scale {Time.timeScale:0.##}, managed memory {GC.GetTotalMemory(false) / (1024 * 1024)} MiB";

        List<PlanetData> travelPlanets = PlanetNetworkLoader.Instance != null
            ? PlanetNetworkLoader.Instance.GetAvailablePlanets(includeCurrentPlanet: true, includeLockedPlanets: true)
            : null;
        yield return $"Planets:  {(travelPlanets == null ? "-" : string.Join(", ", travelPlanets.Select(available => available.id)))} (available in this session)";

        foreach (string line in DlcAccess.Describe())
        {
            yield return line;
        }
    }

    /// <inheritdoc />
    public IEnumerable<string> GetPlayers()
    {
        List<PlayerMainController> players = Managers.GetManager<PlayersManager>()?.playersControllers;
        if (players == null || players.Count == 0)
        {
            yield return "No players.";
            yield break;
        }

        foreach (PlayerMainController player in players)
        {
            if (player == null)
            {
                continue;
            }

            ulong clientId = player.TryGetComponent(out NetworkObject networkObject) ? networkObject.OwnerClientId : ulong.MaxValue;
            string role = clientId == NetworkManager.ServerClientId ? " (hidden host)"
                : PasswordGate.Current != null && PasswordGate.Current.IsPending(clientId) ? " (waiting for the password)"
                : AdmissionGate.Current != null && !AdmissionGate.Current.IsAdmitted(clientId) ? " (not logged in yet)"
                : string.Empty;
            yield return $"#{clientId} {player.playerName}{role}";
        }
    }

    /// <summary>
    /// Drives the server lifecycle from scene changes.
    /// </summary>
    /// <param name="scene">The scene that has been loaded.</param>
    /// <param name="mode">How the scene was loaded.</param>
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Log.LogInfo($"Scene loaded: '{scene.name}' ({mode}).");

        if (scene.name == GameConfig.introSceneName)
        {
            if (!_serverStartScheduled)
            {
                _serverStartScheduled = true;
                StartCoroutine(StartServer());
            }
            else if (!_shutdownStarted)
            {
                Log.LogError("The game returned to the main menu; the session has ended. Shutting down.");
                Quit(ExitCodeSessionFailed);
            }
        }
        else if (scene.name == GameConfig.mainSceneName && mode == LoadSceneMode.Single)
        {
            StartCoroutine(SessionReport.Run(Log));
        }
    }

    /// <summary>
    /// Intercepts quit requests that Unity reports through <see cref="Application.wantsToQuit"/> (for
    /// example closing the window) so that the world is saved first.
    /// </summary>
    /// <remarks>
    /// Not every way of ending the process passes through Unity: a killed process or a signal that the
    /// platform layer (e.g. Wine in a container) does not translate ends the game without saving.
    /// Use the <c>stop</c> command for a reliable shutdown.
    /// </remarks>
    /// <returns><c>true</c> to let the game quit now; <c>false</c> to quit after saving.</returns>
    private bool OnWantsToQuit()
    {
        if (_quitAllowed || !_worldReady)
        {
            return true;
        }

        RequestShutdown("quit requested by the operating system");
        return false;
    }

    /// <summary>
    /// Writes the platform report and loads the configured world once the main menu is ready.
    /// </summary>
    /// <returns>The coroutine.</returns>
    private IEnumerator StartServer()
    {
        yield return new WaitForSecondsRealtime(PlatformReportDelaySeconds);
        PlatformReport.Write(Log);

        yield return new WaitForSecondsRealtime(Math.Max(0f, _settings.AutoLoadDelaySeconds - PlatformReportDelaySeconds));

        string worldName = WorldAutoLoader.ResolveWorld(_settings, out bool worldExists);
        if (!worldExists)
        {
            Log.LogMessage($"World '{worldName}' does not exist in {_settings.DataDirectory}; creating it.");
            if (!WorldCreator.TryCreate(_settings, worldName, out string error))
            {
                Log.LogError(error);
                Quit(ExitCodeConfigurationError);
                yield break;
            }
        }

        while (!WorldAutoLoader.Load(worldName))
        {
            yield return new WaitForSecondsRealtime(0.5f);
        }
    }

    /// <summary>
    /// Saves the world shortly after it has been paused. The game still finishes simulation steps that
    /// were due in the frame the pause began; waiting a moment of real time puts them into the save, so
    /// that the saved world is exactly the paused one.
    /// </summary>
    /// <returns>The coroutine.</returns>
    private IEnumerator SaveWhenPaused()
    {
        yield return new WaitForSecondsRealtime(1f);
        if (!_shutdownStarted)
        {
            yield return _worldSaver.Save("world paused");
        }
    }

    /// <summary>
    /// Saves the world (if one is loaded) and quits the game.
    /// </summary>
    /// <param name="reason">Why the server stops, for the log.</param>
    /// <returns>The coroutine.</returns>
    private IEnumerator Shutdown(string reason)
    {
        Log.LogMessage($"Server is stopping ({reason}).");

        if (_worldReady)
        {
            while (_worldSaver.IsSaving)
            {
                yield return null;
            }

            yield return _worldSaver.Save("shutdown");
        }

        Quit(ExitCodeOk);
    }

    /// <summary>
    /// Quits the game with the given exit code, bypassing <see cref="OnWantsToQuit"/>.
    /// </summary>
    /// <param name="exitCode">Process exit code.</param>
    private void Quit(int exitCode)
    {
        Log.LogMessage($"Exiting with code {exitCode}.");
        _quitAllowed = true;
        Application.Quit(exitCode);
    }

    /// <summary>
    /// Re-applies the frame rate limit when the game has changed it (it does so in some menus).
    /// </summary>
    private void EnforceFrameRateLimit()
    {
        if (Application.targetFrameRate == _settings.TargetFrameRate)
        {
            return;
        }

        if (!_frameRateOverrideLogged)
        {
            Log.LogInfo($"Frame rate limit was changed to {Application.targetFrameRate} by the game; enforcing {_settings.TargetFrameRate}.");
            _frameRateOverrideLogged = true;
        }

        ApplyFrameRateLimit();
    }

    /// <summary>
    /// Limits the simulation frame rate; a headless Unity player otherwise runs as fast as possible.
    /// </summary>
    private void ApplyFrameRateLimit()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = _settings.TargetFrameRate;
    }
}
