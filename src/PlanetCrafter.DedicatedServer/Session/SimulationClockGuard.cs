using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Session;

/// <summary>
/// Keeps the world simulation of the server running at normal speed, or stopped while
/// <see cref="AutoPause"/> pauses it.
/// </summary>
/// <remarks>
/// <para>
/// The game stops time (<see cref="Time.timeScale"/> = 0) in two places meant for a player in front of
/// the screen: <c>IntroVideoPlayer</c> while the intro video of a new world plays, and
/// <c>UiWindow.CheckTimeScale</c> while a window is open in a single-player session. On a server the
/// first one never ends, because a game without graphics plays no video. With time stopped, the server
/// no longer runs anything that uses scaled time: player gauges (oxygen, water, food), machines,
/// growth and terraformation. Players notice it as gauges that never change.
/// </para>
/// <para>
/// New worlds created by the server are marked as having played the intro
/// (<see cref="WorldCreator"/>). This guard covers everything else, for example an imported world
/// that was created in the game's menu but never played. Several places in the game also set the time
/// scale back to 1 (for example <c>DyingConsequencesHandler</c>); while the world is paused on purpose, the
/// guard puts it back to 0.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> skip the intro video and the single-player pause on a
/// dedicated server (or in batch mode).
/// </para>
/// </remarks>
internal sealed class SimulationClockGuard
{
    /// <summary>Seconds between two checks (real time).</summary>
    private const float CheckIntervalSeconds = 1f;

    private float _nextCheckTime;
    private bool _reported;

    /// <summary>
    /// Restores the wanted time scale if the game has changed it. Call once per frame.
    /// </summary>
    /// <param name="wanted">The time scale the world should run at: 1, or 0 while paused on purpose.</param>
    public void Tick(float wanted)
    {
        if (Time.unscaledTime < _nextCheckTime)
        {
            return;
        }

        _nextCheckTime = Time.unscaledTime + CheckIntervalSeconds;
        if (Mathf.Approximately(Time.timeScale, wanted))
        {
            return;
        }

        if (wanted > 0f && !_reported)
        {
            DedicatedServerPlugin.Log.LogWarning(
                $"The game set the time scale to {Time.timeScale} (intro video or single-player pause); " +
                "a server keeps the simulation running at 1.");
            _reported = true;
        }

        Time.timeScale = wanted;
    }
}
