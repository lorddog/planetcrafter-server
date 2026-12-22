using HarmonyLib;
using SpaceCraft;
using UnityEngine;

namespace PlanetCrafter.DirectConnect.Patches;

/// <summary>
/// Optionally shows the game's own warnings and errors in the player's log, to diagnose connection problems.
/// </summary>
/// <remarks>
/// <c>GameInitializer.Awake</c> sets <c>Debug.unityLogger.filterLogType</c> to <see cref="LogType.Exception"/>,
/// which hides, for example, why a connection attempt failed. The default of the setting keeps the game's
/// behavior; players can raise it in the plugin configuration when they need to investigate a problem.
/// </remarks>
[HarmonyPatch(typeof(GameInitializer), "Awake")]
internal static class GameLogLevelPatch
{
    /// <summary>The log filter to apply. The patch does nothing while this is <c>null</c>.</summary>
    public static LogType? LogLevel { get; set; }

    /// <summary>
    /// Replaces the log filter that <c>GameInitializer.Awake</c> has just set.
    /// </summary>
    [HarmonyPostfix]
    private static void Postfix()
    {
        if (LogLevel is { } level && level != LogType.Exception)
        {
            Debug.unityLogger.filterLogType = level;
            DirectConnectPlugin.Log.LogInfo($"Game log filter set to {level}.");
        }
    }
}
