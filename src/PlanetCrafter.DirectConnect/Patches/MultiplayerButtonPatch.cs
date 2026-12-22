using HarmonyLib;
using SpaceCraft;

namespace PlanetCrafter.DirectConnect.Patches;

/// <summary>
/// Shows the main menu's direct-IP multiplayer button in the Steam version as well.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> <c>Intro.Start</c> calls <c>multiplayerButton.SetActive(!SteamManager.Initialized)</c>,
/// so the button that opens the direct-IP dialog (<see cref="MultiplayerMenu"/>) only exists for the
/// GOG version. The dialog itself is complete in every version; only its button is hidden.
/// </para>
/// <para>
/// <b>How:</b> this postfix activates the button again after <c>Intro.Start</c>. The Steam join-code
/// menu stays available next to it.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> <c>multiplayerButton.SetActive(true)</c> on PC, together with
/// the backend selection described in <see cref="DirectIpBackendPatch"/>.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(Intro), "Start")]
internal static class MultiplayerButtonPatch
{
    /// <summary>
    /// Activates the direct-IP multiplayer button.
    /// </summary>
    /// <param name="__instance">The main menu controller.</param>
    [HarmonyPostfix]
    private static void Postfix(Intro __instance)
    {
        if (__instance.multiplayerButton != null && !__instance.multiplayerButton.activeSelf)
        {
            __instance.multiplayerButton.SetActive(true);
            DirectConnectPlugin.Log.LogInfo("Direct-IP multiplayer button enabled in the main menu.");
        }
    }
}
