using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PlanetCrafter.DedicatedServer.Commands;

/// <summary>
/// Reads server commands from files in a folder, for setups that cannot use standard input.
/// </summary>
/// <remarks>
/// <para>
/// Every <c>*.cmd</c> file in <c>&lt;DataDirectory&gt;/Commands</c> holds one or more command lines.
/// The server executes the files in order of their names and deletes them. Writers create the file
/// under another name first and rename it to <c>*.cmd</c> when it is complete, so that the server
/// never reads half a file.
/// </para>
/// <para>
/// The container setup uses this instead of standard input: under Wine, Unity does not finish
/// quitting while a thread is blocked reading standard input, so the game there gets no standard
/// input at all (see <see cref="ConsoleInput"/>). Polling a folder never blocks.
/// </para>
/// <para>
/// Files left over from an earlier run are deleted unread at startup, so that a stale <c>stop</c>
/// cannot end the next session.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> a dedicated server would offer a remote console instead
/// (for example RCON over TCP with a password).
/// </para>
/// </remarks>
internal sealed class CommandInbox
{
    /// <summary>Name of the inbox folder inside the server's data directory.</summary>
    public const string FolderName = "Commands";

    /// <summary>File extension of complete command files.</summary>
    public const string CommandFileExtension = ".cmd";

    /// <summary>Seconds between two looks into the folder.</summary>
    private const float PollIntervalSeconds = 0.5f;

    private readonly string _directory;

    /// <summary>Files that were executed but could not be deleted; they are never executed twice.</summary>
    private readonly HashSet<string> _undeletable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private float _nextPollTime;

    /// <summary>
    /// Creates the inbox folder and removes command files of an earlier run.
    /// </summary>
    /// <param name="dataDirectory">The server's data directory.</param>
    public CommandInbox(string dataDirectory)
    {
        _directory = Path.Combine(dataDirectory, FolderName);
        Directory.CreateDirectory(_directory);

        foreach (string stale in GetCommandFiles())
        {
            DedicatedServerPlugin.Log.LogWarning($"Ignoring command file from an earlier run: {Path.GetFileName(stale)}");
            TryDelete(stale);
        }
    }

    /// <summary>Full path of the inbox folder.</summary>
    public string FolderPath => _directory;

    /// <summary>
    /// Returns the command lines that arrived since the last call. Looks into the folder at most
    /// every <see cref="PollIntervalSeconds"/>.
    /// </summary>
    /// <param name="now">The current real time in seconds (<c>Time.realtimeSinceStartup</c>).</param>
    /// <returns>The command lines, oldest file first.</returns>
    public IEnumerable<string> Poll(float now)
    {
        if (now < _nextPollTime)
        {
            return Array.Empty<string>();
        }

        _nextPollTime = now + PollIntervalSeconds;
        var lines = new List<string>();
        foreach (string file in GetCommandFiles())
        {
            try
            {
                lines.AddRange(File.ReadAllLines(file)
                    .Select(line => line.Trim())
                    .Where(line => line.Length > 0));
            }
            catch (IOException ex)
            {
                DedicatedServerPlugin.Log.LogWarning($"Cannot read command file {Path.GetFileName(file)}: {ex.Message}");
            }

            TryDelete(file);
        }

        return lines;
    }

    /// <summary>
    /// Lists the complete command files, oldest name first.
    /// </summary>
    /// <returns>The file paths.</returns>
    private string[] GetCommandFiles()
    {
        try
        {
            return Directory.GetFiles(_directory, "*" + CommandFileExtension)
                .Where(file => !_undeletable.Contains(file))
                .OrderBy(file => file, StringComparer.Ordinal)
                .ToArray();
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Deletes a processed command file, or remembers it so that it is not executed again.
    /// </summary>
    /// <param name="file">The file path.</param>
    private void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            _undeletable.Add(file);
            DedicatedServerPlugin.Log.LogWarning($"Cannot delete command file {Path.GetFileName(file)}: {ex.Message}");
        }
    }
}
