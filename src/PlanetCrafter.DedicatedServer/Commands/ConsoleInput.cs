using System;
using System.Collections.Concurrent;
using System.Threading;

namespace PlanetCrafter.DedicatedServer.Commands;

/// <summary>
/// Reads server commands from standard input on a background thread.
/// </summary>
/// <remarks>
/// <para>
/// Unity does not read standard input, and game code must run on the main thread. This class
/// therefore reads lines on a background thread and queues them; the plugin dequeues and executes
/// them from <c>Update</c>.
/// </para>
/// <para>
/// Standard input is available when the server is started from a terminal or through a pipe.
/// </para>
/// <para>
/// Under Wine, Unity does not finish quitting while this thread is blocked reading standard input
/// (observed: the process exits at once when standard input is closed). The container setup
/// therefore gives the game no standard input, which ends this thread right away, and sends
/// commands through <see cref="CommandInbox"/> instead. Native Windows is not affected.
/// </para>
/// </remarks>
internal sealed class ConsoleInput
{
    private readonly ConcurrentQueue<string> _lines = new ConcurrentQueue<string>();
    private Thread _thread;

    /// <summary>
    /// Starts reading standard input. Does nothing if reading has already started.
    /// </summary>
    public void Start()
    {
        if (_thread != null)
        {
            return;
        }

        _thread = new Thread(ReadLoop)
        {
            IsBackground = true,
            Name = "Server console input",
        };
        _thread.Start();
    }

    /// <summary>
    /// Takes the next command line from the queue.
    /// </summary>
    /// <param name="line">The command line.</param>
    /// <returns><c>true</c> if a line was available.</returns>
    public bool TryDequeue(out string line)
    {
        return _lines.TryDequeue(out line);
    }

    /// <summary>
    /// Reads lines until standard input is closed.
    /// </summary>
    private void ReadLoop()
    {
        try
        {
            string line;
            while ((line = Console.In.ReadLine()) != null)
            {
                if (line.Trim().Length > 0)
                {
                    _lines.Enqueue(line.Trim());
                }
            }

            DedicatedServerPlugin.Log.LogInfo("Standard input closed; console commands are no longer read.");
        }
        catch (ThreadAbortException)
        {
            // The runtime aborts background threads when the game quits; nothing to report.
        }
        catch (Exception ex)
        {
            DedicatedServerPlugin.Log.LogWarning($"Console input is unavailable: {ex.Message}");
        }
    }
}
