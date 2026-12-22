using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HarmonyLib;
using PlanetCrafter.DedicatedServer.Configuration;
using SpaceCraft;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Session;

/// <summary>
/// Saves the world periodically and on demand, and keeps rotating backups.
/// </summary>
/// <remarks>
/// <para>
/// The game's own auto-save (<c>SessionController.SetAutoSaveDelay</c>) also runs on the server: it saves
/// the world and, offset by half the interval, a hidden copy named <c>Backup.json</c>. Its interval comes
/// from the game options (stored per user account, not per server) and it only saves while the local
/// player can move. The server therefore adds its own schedule with a fixed, configurable interval,
/// rotating backups and a save on shutdown. Both use the game's regular save entry point,
/// <see cref="SavedDataHandler.SaveWorldData"/>, which never runs two saves at the same time.
/// </para>
/// <para>
/// <see cref="SavedDataHandler.SaveWorldData"/> is asynchronous (a coroutine that waits for save
/// locks). The end of a save is detected through the handler's private <c>_saving</c> flag; whether
/// the file was actually written is confirmed by the <see cref="SavedDataHandler.OnSaved"/> event.
/// </para>
/// </remarks>
internal sealed class WorldSaver
{
    /// <summary>Name of the backup folder inside the data directory.</summary>
    public const string BackupFolderName = "Backups";

    /// <summary>Maximum time a single save may take before it is reported as failed.</summary>
    private const float SaveTimeoutSeconds = 120f;

    private static readonly AccessTools.FieldRef<SavedDataHandler, bool> IsSavingRef =
        AccessTools.FieldRefAccess<SavedDataHandler, bool>("_saving");

    private readonly ServerSettings _settings;
    private float _nextAutoSaveTime = float.MaxValue;

    /// <summary>
    /// Creates a world saver for the given settings.
    /// </summary>
    /// <param name="settings">The effective server settings.</param>
    public WorldSaver(ServerSettings settings)
    {
        _settings = settings;
    }

    /// <summary>Whether a save started by this class is still running.</summary>
    public bool IsSaving { get; private set; }

    /// <summary>Local time of the last successful save, or <c>null</c> if the world has not been saved yet.</summary>
    public DateTime? LastSaveTime { get; private set; }

    /// <summary>
    /// Whether a world is loaded and can be saved: a planet is active and the host player exists.
    /// </summary>
    public static bool IsWorldReady =>
        Managers.GetManager<PlanetLoader>()?.GetCurrentPlanetData() != null &&
        Managers.GetManager<PlayersManager>()?.GetActivePlayerController() != null;

    /// <summary>
    /// Starts the auto-save timer. Call when the world has become ready.
    /// </summary>
    public void StartAutoSave()
    {
        if (_settings.AutoSaveIntervalMinutes <= 0f)
        {
            DedicatedServerPlugin.Log.LogInfo("Automatic saves are disabled.");
            return;
        }

        _nextAutoSaveTime = Time.unscaledTime + _settings.AutoSaveIntervalMinutes * 60f;
        DedicatedServerPlugin.Log.LogInfo($"Automatic saves every {_settings.AutoSaveIntervalMinutes} min.");
    }

    /// <summary>
    /// Restarts the auto-save interval from now, for example when a paused world continues.
    /// </summary>
    public void RestartAutoSaveTimer()
    {
        if (_settings.AutoSaveIntervalMinutes > 0f)
        {
            _nextAutoSaveTime = Time.unscaledTime + _settings.AutoSaveIntervalMinutes * 60f;
        }
    }

    /// <summary>
    /// Starts an automatic save when it is due. Call once per frame, except while the world is paused.
    /// </summary>
    /// <param name="runner">Component used to run the save coroutine.</param>
    public void Tick(MonoBehaviour runner)
    {
        if (Time.unscaledTime < _nextAutoSaveTime || IsSaving)
        {
            return;
        }

        _nextAutoSaveTime = Time.unscaledTime + _settings.AutoSaveIntervalMinutes * 60f;
        runner.StartCoroutine(Save("automatic save"));
    }

    /// <summary>
    /// Backs up the current world file and saves the world. Run as a coroutine; it ends when the
    /// save has completed, failed or timed out.
    /// </summary>
    /// <param name="reason">Why the world is saved, for the log.</param>
    /// <returns>The coroutine.</returns>
    public IEnumerator Save(string reason)
    {
        var handler = Managers.GetManager<SavedDataHandler>();
        if (handler == null || !IsWorldReady)
        {
            DedicatedServerPlugin.Log.LogWarning($"Cannot save ({reason}): no world is loaded.");
            yield break;
        }

        if (IsSaving || IsSavingRef(handler))
        {
            DedicatedServerPlugin.Log.LogInfo($"Save ({reason}) skipped: a save is already running.");
            yield break;
        }

        IsSaving = true;
        try
        {
            string worldName = handler.GetCurrentSaveFileName();
            BackupWorld(worldName);

            bool saved = false;
            void OnSaved() => saved = true;
            handler.OnSaved += OnSaved;

            var stopwatch = Stopwatch.StartNew();
            try
            {
                handler.SaveWorldData();

                while (IsSavingRef(handler) && stopwatch.Elapsed.TotalSeconds < SaveTimeoutSeconds)
                {
                    yield return null;
                }
            }
            finally
            {
                handler.OnSaved -= OnSaved;
            }

            if (IsSavingRef(handler))
            {
                DedicatedServerPlugin.Log.LogError($"Save ({reason}) did not complete within {SaveTimeoutSeconds} s.");
                yield break;
            }

            // The game clears its saving flag on success, on internal errors and when the world is not
            // ready; only the OnSaved event confirms that the file was written.
            if (!saved)
            {
                DedicatedServerPlugin.Log.LogError($"Save ({reason}) failed; the game did not write the world. See the game log for details.");
                yield break;
            }

            LastSaveTime = DateTime.Now;
            var file = new FileInfo(GetWorldPath(worldName));
            DedicatedServerPlugin.Log.LogInfo(
                $"World '{worldName}' saved ({reason}) in {stopwatch.ElapsedMilliseconds} ms, {(file.Exists ? file.Length / 1024 : 0)} KiB.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    /// <summary>
    /// Copies the current world file into the backup folder and removes the oldest backups
    /// beyond <see cref="ServerSettings.BackupCount"/>.
    /// </summary>
    /// <param name="worldName">The world's file name without extension.</param>
    private void BackupWorld(string worldName)
    {
        if (_settings.BackupCount <= 0)
        {
            return;
        }

        string source = GetWorldPath(worldName);
        if (!File.Exists(source))
        {
            return;
        }

        try
        {
            string backupDirectory = Path.Combine(_settings.DataDirectory, BackupFolderName);
            Directory.CreateDirectory(backupDirectory);
            File.Copy(source, Path.Combine(backupDirectory, $"{worldName}-{DateTime.Now:yyyyMMdd-HHmmss}.json"), overwrite: true);

            foreach (FileInfo obsolete in new DirectoryInfo(backupDirectory)
                         .EnumerateFiles(worldName + "-*.json")
                         .OrderByDescending(file => file.Name, StringComparer.Ordinal)
                         .Skip(_settings.BackupCount))
            {
                obsolete.Delete();
            }
        }
        catch (Exception ex)
        {
            DedicatedServerPlugin.Log.LogWarning($"Backup of world '{worldName}' failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Returns the absolute path of a world file in the data directory.
    /// </summary>
    /// <param name="worldName">The world's file name without extension.</param>
    /// <returns>The path.</returns>
    private string GetWorldPath(string worldName)
    {
        return Path.Combine(_settings.DataDirectory, worldName + ".json");
    }
}
