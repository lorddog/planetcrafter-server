using System.Text;
using BepInEx.Logging;
using SpaceCraft;
using UnityEngine;
using UnityEngine.UI;

namespace PlanetCrafter.DirectConnect.Diagnostics;

/// <summary>
/// Logs which main menu buttons open the multiplayer menus and whether the platform hides them.
/// </summary>
/// <remarks>
/// The buttons are wired in the scene, not in code, so this report is the way to see whether the
/// direct-IP menu (<see cref="MultiplayerMenu"/>) is reachable on the current platform.
/// </remarks>
internal static class JoinUiReport
{
    /// <summary>
    /// Writes the report to the given log.
    /// </summary>
    /// <param name="log">Destination of the report.</param>
    public static void Write(ManualLogSource log)
    {
        log.LogInfo($"Join UI report (platform: {(GamePlatform.IsSteam ? "Steam" : GamePlatform.IsGOG ? "GOG" : "other")}):");

        foreach (Button button in Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                string method = button.onClick.GetPersistentMethodName(i);
                if (method.IndexOf("Multiplayer", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    method.IndexOf("Join", System.StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                log.LogInfo($"  button '{GetPath(button.transform)}' -> {button.onClick.GetPersistentTarget(i)?.GetType().Name}.{method}, " +
                            $"activeInHierarchy={button.gameObject.activeInHierarchy}{DescribeHiding(button.transform)}");
                WriteSubtree(log, button.transform, "    ", 3);
            }
        }

        var intro = Object.FindAnyObjectByType<Intro>(FindObjectsInactive.Include);
        if (intro != null && intro.multiplayerMenu != null)
        {
            log.LogInfo($"  Intro.multiplayerMenu = '{GetPath(intro.multiplayerMenu.transform)}'");
            WriteSubtree(log, intro.multiplayerMenu.transform, "    ", 4);
        }
    }

    /// <summary>
    /// Logs a transform and its children with their local active state.
    /// </summary>
    /// <param name="log">Destination of the report.</param>
    /// <param name="transform">Root of the subtree.</param>
    /// <param name="indent">Indentation of the root line.</param>
    /// <param name="depth">Number of levels to log.</param>
    private static void WriteSubtree(ManualLogSource log, Transform transform, string indent, int depth)
    {
        log.LogInfo($"{indent}{transform.name} (activeSelf={transform.gameObject.activeSelf})");
        if (depth <= 1)
        {
            return;
        }

        for (int i = 0; i < transform.childCount; i++)
        {
            WriteSubtree(log, transform.GetChild(i), indent + "  ", depth - 1);
        }
    }

    /// <summary>
    /// Describes the <see cref="HideIfGamePlatform"/> components on the object and its parents.
    /// </summary>
    /// <param name="transform">The object to inspect.</param>
    /// <returns>A description, or an empty string if no such component exists.</returns>
    private static string DescribeHiding(Transform transform)
    {
        var builder = new StringBuilder();
        for (Transform current = transform; current != null; current = current.parent)
        {
            var hide = current.GetComponent<HideIfGamePlatform>();
            if (hide != null)
            {
                builder.Append($", HideIfGamePlatform on '{current.name}' (Steam={hide.HideIfSteam}, GOG={hide.HideIfGOG})");
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Returns the hierarchy path of a transform.
    /// </summary>
    /// <param name="transform">The transform.</param>
    /// <returns>The path, e.g. <c>Canvas/Menu/Button</c>.</returns>
    private static string GetPath(Transform transform)
    {
        string path = transform.name;
        for (Transform parent = transform.parent; parent != null; parent = parent.parent)
        {
            path = parent.name + "/" + path;
        }

        return path;
    }
}
