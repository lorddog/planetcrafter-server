using HarmonyLib;
using SpaceCraft;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Patches;

/// <summary>
/// Lets the server decide how much of the game's own logging is written to the log.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> <c>GameInitializer.Awake</c> sets <c>Debug.unityLogger.filterLogType</c> to
/// <see cref="LogType.Exception"/>, which hides every warning and error the game reports.
/// That is sensible for players, but a server operator needs those messages to diagnose problems.
/// </para>
/// <para>
/// <b>How:</b> this postfix runs right after <c>GameInitializer.Awake</c> and replaces the filter
/// with the configured level.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> read the filter from a command line argument
/// (e.g. <c>-loglevel warning</c>) and keep <see cref="LogType.Exception"/> as default.
/// </para>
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
        if (LogLevel is { } level)
        {
            Debug.unityLogger.filterLogType = level;
            DedicatedServerPlugin.Log.LogInfo($"Game log filter set to {level}.");
        }
    }
}
