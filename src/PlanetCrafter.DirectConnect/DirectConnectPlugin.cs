using System;
using System.Collections;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using PlanetCrafter.DirectConnect.Diagnostics;
using PlanetCrafter.DirectConnect.Dlc;
using PlanetCrafter.DirectConnect.Session;
using SpaceCraft;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PlanetCrafter.DirectConnect;

/// <summary>
/// Entry point of the client plugin that lets players join dedicated servers by IP address.
/// </summary>
/// <remarks>
/// <para>
/// Features:
/// </para>
/// <list type="bullet">
/// <item>Direct-IP joins use the game's <see cref="UnityTransportNetworkBackend"/> on every platform,
/// including the Steam version (see <see cref="Patches.DirectIpBackendPatch"/>).</item>
/// <item>Launch options <c>-connect &lt;host[:port]&gt;</c> and <c>-name &lt;player name&gt;</c> join a server
/// directly from the main menu.</item>
/// </list>
/// <para>
/// <c>[General] Enabled = false</c> turns the plugin off completely: no patches are applied and the game
/// behaves as without it.
/// </para>
/// <para>
/// <c>[Diagnostics] DeveloperTools = true</c> enables aids for development and automated tests: a report
/// about the main menu's join buttons in the log, and the launch option <c>-quit-after</c>. Both are off
/// for normal play.
/// </para>
/// </remarks>
[BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
public sealed class DirectConnectPlugin : BaseUnityPlugin
{
    /// <summary>Launch option that names the server to join.</summary>
    private const string ConnectArgument = "-connect";

    /// <summary>Launch option that sets the player name.</summary>
    private const string NameArgument = "-name";

    /// <summary>
    /// Launch option for automated tests: quit the game normally the given number of seconds after the
    /// game scene has loaded, so that the client disconnects cleanly. Only honored with
    /// <c>[Diagnostics] DeveloperTools = true</c>.
    /// </summary>
    private const string QuitAfterArgument = "-quit-after";

    /// <summary>Name used when neither the launch option nor the multiplayer menu provides one.</summary>
    private const string DefaultPlayerName = "Convict";

    /// <summary>Delay after the main menu has loaded before the automatic join starts.</summary>
    private const float AutoJoinDelaySeconds = 2f;

    private Harmony _harmony;
    private bool _mainMenuHandled;
    private bool _developerTools;

    /// <summary>Shared logger of the plugin, available after <see cref="Awake"/>.</summary>
    internal static ManualLogSource Log { get; private set; }

    /// <summary>
    /// Called by BepInEx when the plugin is loaded.
    /// </summary>
    private void Awake()
    {
        Log = Logger;

        bool pluginEnabled = Config.Bind("General", "Enabled", true,
            "Enable direct-IP joining: show the Multiplayer button in the Steam version, use the direct-IP " +
            "network backend for joins from that dialog and report owned DLC planets to dedicated servers. " +
            "Disable to run the game exactly as without this plugin.").Value;
        if (!pluginEnabled)
        {
            Log.LogInfo($"{PluginInfo.Name} {PluginInfo.Version} is disabled in the configuration; the game runs unchanged.");
            return;
        }

        string gameLogLevel = Config.Bind("Diagnostics", "GameLogLevel", "Exception",
            new BepInEx.Configuration.ConfigDescription(
                "Least severe message of the game itself that is logged. 'Exception' keeps the game's default; " +
                "use 'Warning' or 'Log' to investigate connection problems.",
                new BepInEx.Configuration.AcceptableValueList<string>("Exception", "Error", "Warning", "Log"))).Value;
        if (Enum.TryParse(gameLogLevel, ignoreCase: true, out LogType logType))
        {
            Patches.GameLogLevelPatch.LogLevel = logType;
        }

        _developerTools = Config.Bind("Diagnostics", "DeveloperTools", false,
            "Aids for development and automated tests: log a report about the main menu's join buttons and " +
            "honor the launch option -quit-after <seconds>. Leave off for normal play.").Value;

        _harmony = new Harmony(PluginInfo.Guid);
        _harmony.PatchAll(typeof(DirectConnectPlugin).Assembly);
        SceneManager.sceneLoaded += OnSceneLoaded;
        Log.LogInfo($"{PluginInfo.Name} {PluginInfo.Version} loaded.");
    }

    /// <summary>
    /// Removes patches and event handlers when the plugin object is destroyed.
    /// </summary>
    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        _harmony?.UnpatchSelf();
    }

    /// <summary>
    /// Handles the first appearance of the main menu.
    /// </summary>
    /// <param name="scene">The scene that has been loaded.</param>
    /// <param name="mode">How the scene was loaded.</param>
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (_developerTools && scene.name == GameConfig.mainSceneName && mode == LoadSceneMode.Single &&
            float.TryParse(GetArgument(QuitAfterArgument), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float quitAfterSeconds))
        {
            StartCoroutine(QuitAfter(quitAfterSeconds));
        }

        if (scene.name != GameConfig.introSceneName || _mainMenuHandled)
        {
            return;
        }

        _mainMenuHandled = true;
        StartCoroutine(OnMainMenuReady());
    }

    /// <summary>
    /// Writes the join UI report (developer tools only) and performs the automatic join requested by
    /// launch options.
    /// </summary>
    /// <returns>The coroutine.</returns>
    private IEnumerator OnMainMenuReady()
    {
        yield return new WaitForSecondsRealtime(AutoJoinDelaySeconds);
        if (_developerTools)
        {
            JoinUiReport.Write(Log);
        }

        Log.LogInfo("DLC planets (purchased according to this game): " +
                    string.Join(", ", DlcOwnership.GetDlcPlanets().Select(dlc => $"{dlc.Key}={dlc.Value}")));

        string address = GetArgument(ConnectArgument);
        if (string.IsNullOrWhiteSpace(address))
        {
            yield break;
        }

        string playerName = GetArgument(NameArgument);
        if (string.IsNullOrWhiteSpace(playerName))
        {
            playerName = TKoU.UniversalSaveSystem.PlayerPrefs.GetString("Multiplayer.PlayerName");
        }

        if (string.IsNullOrWhiteSpace(playerName))
        {
            playerName = DefaultPlayerName;
        }

        while (!DirectJoin.Start(address.Trim(), playerName.Trim()))
        {
            yield return new WaitForSecondsRealtime(0.5f);
        }
    }

    /// <summary>
    /// Quits the game normally after the given time (launch option <c>-quit-after</c>, for tests).
    /// </summary>
    /// <param name="seconds">Seconds to wait before quitting.</param>
    /// <returns>The coroutine.</returns>
    private IEnumerator QuitAfter(float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
        Log.LogInfo("Quitting (-quit-after).");
        Application.Quit();
    }

    /// <summary>
    /// Returns the value following a launch option, e.g. <c>-connect 1.2.3.4</c>.
    /// </summary>
    /// <param name="name">The option name including the leading dash.</param>
    /// <returns>The value, or <c>null</c> if the option is not present.</returns>
    private static string GetArgument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
