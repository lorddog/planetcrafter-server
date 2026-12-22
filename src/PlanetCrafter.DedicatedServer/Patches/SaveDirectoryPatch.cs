using HarmonyLib;
using TKoU.UniversalSaveSystem.Standalone;

namespace PlanetCrafter.DedicatedServer.Patches;

/// <summary>
/// Redirects the game's save directory to the server's data directory.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> on PC the save system stores everything in <c>Application.persistentDataPath</c>
/// (<c>%USERPROFILE%\AppData\LocalLow\MijuGames\Planet Crafter</c>). A server running on the
/// same machine or user account as a regular game would otherwise load and overwrite the
/// player's own saves, and its <c>Server.conf</c> would affect the player's single-player games.
/// </para>
/// <para>
/// <b>How:</b> <c>CustomStandaloneSaveSystemService.InternalInitialize</c> passes
/// <c>Application.persistentDataPath</c> to the <see cref="WorkerStandalone"/> constructor,
/// which is the only place where the root directory is decided. This prefix replaces the
/// constructor argument.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> let <c>CustomStandaloneSaveSystemService</c> read the
/// root directory from a command line argument such as <c>-savedir &lt;path&gt;</c> and fall
/// back to <c>Application.persistentDataPath</c> when it is absent.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(WorkerStandalone), MethodType.Constructor, typeof(string))]
internal static class SaveDirectoryPatch
{
    /// <summary>
    /// Directory that replaces the game's save directory. The patch does nothing while this is <c>null</c>.
    /// </summary>
    public static string TargetDirectory { get; set; }

    /// <summary>
    /// Replaces the root directory argument before the constructor runs.
    /// </summary>
    /// <param name="rootSaveDirectory">The root directory chosen by the game.</param>
    [HarmonyPrefix]
    private static void Prefix(ref string rootSaveDirectory)
    {
        if (string.IsNullOrEmpty(TargetDirectory))
        {
            return;
        }

        DedicatedServerPlugin.Log.LogInfo($"Save directory redirected from '{rootSaveDirectory}' to '{TargetDirectory}'.");
        rootSaveDirectory = TargetDirectory;
    }
}
