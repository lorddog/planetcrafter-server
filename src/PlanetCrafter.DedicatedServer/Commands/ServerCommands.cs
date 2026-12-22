using System;
using System.Collections.Generic;
using System.Linq;

namespace PlanetCrafter.DedicatedServer.Commands;

/// <summary>
/// Parses and executes operator commands such as <c>save</c> or <c>stop</c>.
/// </summary>
internal sealed class ServerCommands
{
    private readonly IServerControl _server;
    private readonly Dictionary<string, Command> _commands = new Dictionary<string, Command>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Creates the command set for the given server.
    /// </summary>
    /// <param name="server">The server the commands operate on.</param>
    public ServerCommands(IServerControl server)
    {
        _server = server;

        Register(new Command("help", "Lists all commands.", ShowHelp));
        Register(new Command("status", "Shows world, players, uptime and performance.", () => Print(_server.GetStatus())));
        Register(new Command("players", "Lists the players in the session.", () => Print(_server.GetPlayers())));
        Register(new Command("save", "Saves the world now.", _server.RequestSave));
        Register(new Command("stop", "Saves the world and stops the server.", () => _server.RequestShutdown("stop command")), "quit", "exit");
    }

    /// <summary>
    /// Executes a command line. Unknown commands are reported in the log.
    /// </summary>
    /// <param name="line">The command line as typed by the operator.</param>
    public void Execute(string line)
    {
        string name = line.Split(new[] { ' ' }, 2)[0];
        if (!_commands.TryGetValue(name, out Command command))
        {
            DedicatedServerPlugin.Log.LogWarning($"Unknown command '{name}'. Type 'help' for a list of commands.");
            return;
        }

        DedicatedServerPlugin.Log.LogInfo($"> {line}");
        try
        {
            command.Action();
        }
        catch (Exception ex)
        {
            DedicatedServerPlugin.Log.LogError($"Command '{name}' failed: {ex}");
        }
    }

    /// <summary>
    /// Registers a command under its name and optional aliases.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="aliases">Additional names for the command.</param>
    private void Register(Command command, params string[] aliases)
    {
        _commands[command.Name] = command;
        foreach (string alias in aliases)
        {
            _commands[alias] = command;
        }
    }

    /// <summary>
    /// Writes the list of commands to the log.
    /// </summary>
    private void ShowHelp()
    {
        Print(_commands.Values.Distinct().OrderBy(command => command.Name).Select(command => $"{command.Name,-8} {command.Description}"));
    }

    /// <summary>
    /// Writes lines to the log.
    /// </summary>
    /// <param name="lines">The lines.</param>
    private static void Print(IEnumerable<string> lines)
    {
        foreach (string line in lines)
        {
            DedicatedServerPlugin.Log.LogInfo(line);
        }
    }

    /// <summary>
    /// A named operator command.
    /// </summary>
    private sealed class Command
    {
        /// <summary>
        /// Creates a command.
        /// </summary>
        /// <param name="name">Name typed by the operator.</param>
        /// <param name="description">One-line description for <c>help</c>.</param>
        /// <param name="action">What the command does.</param>
        public Command(string name, string description, Action action)
        {
            Name = name;
            Description = description;
            Action = action;
        }

        /// <summary>Name typed by the operator.</summary>
        public string Name { get; }

        /// <summary>One-line description for <c>help</c>.</summary>
        public string Description { get; }

        /// <summary>What the command does.</summary>
        public Action Action { get; }
    }
}
