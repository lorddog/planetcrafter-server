using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Configuration;

/// <summary>
/// Effective settings of the dedicated server for the current process.
/// </summary>
/// <remarks>
/// <para>
/// Every setting is stored in the BepInEx configuration file
/// (<c>BepInEx/config/planetcrafter.dedicatedserver.cfg</c>) and can be overridden by an
/// environment variable. Environment variables are meant for containers: they win over the
/// file but are never written back to it.
/// </para>
/// <para>
/// The values are resolved once at startup; the instance is immutable afterwards.
/// </para>
/// </remarks>
internal sealed class ServerSettings
{
    /// <summary>Prefix shared by all environment variables of the server.</summary>
    public const string EnvironmentPrefix = "PLANETCRAFTER_SERVER_";

    /// <summary>Whether the plugin acts as dedicated server at all.</summary>
    public bool Enabled { get; private set; }

    /// <summary>
    /// Absolute path of the directory that holds the server's worlds, <c>Server.conf</c> and
    /// other persistent data. Replaces the game's default save directory.
    /// </summary>
    public string DataDirectory { get; private set; }

    /// <summary>UDP port the server listens on.</summary>
    public ushort Port { get; private set; }

    /// <summary>IP address the server listens on (<c>0.0.0.0</c> for all IPv4 interfaces).</summary>
    public string ListenAddress { get; private set; }

    /// <summary>
    /// Name of the server. It is also the in-game name of the hidden host player that represents the
    /// server in the world; players see it as the sender of the server's chat messages.
    /// </summary>
    public string ServerName { get; private set; }

    /// <summary>
    /// Whether the host player's character is hidden from players
    /// (see <see cref="Patches.HostPlayerVisibilityPatch"/>).
    /// </summary>
    public bool HideHostPlayer { get; private set; }

    /// <summary>
    /// Ids of the DLC planets the server offers (e.g. <c>Humble</c>). A DLC planet is only opened to players
    /// once a player who owns the DLC has joined; see <see cref="Dlc.DlcAccess"/>.
    /// </summary>
    public IReadOnlyCollection<string> EnabledDlcPlanets { get; private set; }

    /// <summary>
    /// File name of the world to load, without extension. Empty means: the most recent world that
    /// started on <see cref="Planet"/> with <see cref="GameMode"/>.
    /// </summary>
    public string WorldName { get; private set; }

    /// <summary>Starting planet of the world the server runs (e.g. <c>Prime</c>, <c>Humble</c>).</summary>
    public string Planet { get; private set; }

    /// <summary>Game mode preset of the world the server runs (e.g. <c>Standard</c>).</summary>
    public string GameMode { get; private set; }

    /// <summary>Delay in seconds after the main menu is shown before the world is loaded.</summary>
    public float AutoLoadDelaySeconds { get; private set; }

    /// <summary>Interval between automatic saves in minutes; 0 disables automatic saves.</summary>
    public float AutoSaveIntervalMinutes { get; private set; }

    /// <summary>Number of rotating world backups kept in the <c>Backups</c> sub folder; 0 disables backups.</summary>
    public int BackupCount { get; private set; }

    /// <summary>
    /// Whether the world is paused while no player is connected (see <see cref="Session.AutoPause"/>).
    /// </summary>
    public bool AutoPause { get; private set; }

    /// <summary>Frame rate the server simulation is limited to.</summary>
    public int TargetFrameRate { get; private set; }

    /// <summary>Least severe Unity log type of the game that is written to the log.</summary>
    public LogType GameLogLevel { get; private set; }

    /// <summary>Whether transport events, approvals and the network driver state are traced.</summary>
    public bool NetworkTrace { get; private set; }

    /// <summary>Server password players type into the chat after joining; empty means no password.</summary>
    public string Password { get; private set; }

    /// <summary>Seconds a joining player has to type the password.</summary>
    public int PasswordTimeoutSeconds { get; private set; }

    /// <summary>Wrong passwords a player may type before being removed.</summary>
    public int PasswordAttempts { get; private set; }

    /// <summary>Chat message asking for the password (placeholders <c>{player}</c>, <c>{seconds}</c>).</summary>
    public string PasswordPrompt { get; private set; }

    /// <summary>Chat message after the right password (placeholder <c>{player}</c>).</summary>
    public string PasswordAcceptedMessage { get; private set; }

    /// <summary>Chat message after a wrong password (placeholders <c>{player}</c>, <c>{attempts}</c>).</summary>
    public string PasswordWrongMessage { get; private set; }

    /// <summary>
    /// Names of the players who may join; empty means everybody. Compared exactly (ordinal), like the
    /// game compares player names (see <see cref="Security.AdmissionGate"/>).
    /// </summary>
    public IReadOnlyCollection<string> AllowedPlayers { get; private set; }

    /// <summary>
    /// Whether ICMP "port unreachable" reporting is disabled on the server's UDP socket on Windows
    /// (see <see cref="Networking.UdpConnectionResetFix"/>).
    /// </summary>
    public bool IgnoreIcmpPortUnreachable { get; private set; }

    /// <summary>
    /// Binds all settings to the given configuration file and resolves environment overrides.
    /// </summary>
    /// <param name="config">The plugin's BepInEx configuration file.</param>
    /// <param name="gameRootPath">Root folder of the game installation, used for relative paths.</param>
    /// <param name="log">Logger used to report environment overrides.</param>
    /// <returns>The effective settings.</returns>
    public static ServerSettings Load(ConfigFile config, string gameRootPath, ManualLogSource log)
    {
        var resolver = new Resolver(log);

        bool enabled = resolver.Bool(
            config.Bind("Server", "Enabled", true,
                "Run this game instance as dedicated server. Disable to start the game normally."),
            "ENABLED");

        string dataDirectory = resolver.String(
            config.Bind("Server", "DataDirectory", "ServerData",
                "Directory for worlds, Server.conf and other server data. Relative paths are resolved " +
                "against the game folder. The game's default save folder is never used by the server."),
            "DATA_DIR");

        int port = resolver.Int(
            config.Bind("Server", "Port", 7777,
                new ConfigDescription("UDP port the server listens on.", new AcceptableValueRange<int>(1, 65535))),
            "PORT");

        string listenAddress = resolver.String(
            config.Bind("Server", "ListenAddress", "0.0.0.0",
                "IP address to listen on. 0.0.0.0 listens on all IPv4 interfaces; 127.0.0.1 only accepts local connections."),
            "LISTEN_ADDRESS");

        string serverName = resolver.String(
            config.Bind("Server", "ServerName", "Server",
                "Name of the server. It is the name of the host player that represents the server inside " +
                "the world; players see it as the sender of the server's chat messages."),
            "NAME");

        bool hideHostPlayer = resolver.Bool(
            config.Bind("Server", "HideHostPlayer", true,
                "Hide the host player's character from all players. It stays at the starting point, where new " +
                "players arrive, but nobody sees it there, bumps into it or finds it on the map."),
            "HIDE_HOST");

        string dlcPlanets = resolver.String(
            config.Bind("Dlc", "EnabledPlanets", "",
                "Comma-separated DLC planets the server offers: Humble, Toxicity, Magnetaris. A DLC planet is " +
                "opened to all players once a player who owns the DLC has joined the server (as in regular " +
                "multiplayer, where the host's purchase counts). Leave empty to offer no DLC planets."),
            "DLC_PLANETS");

        string worldName = resolver.String(
            config.Bind("World", "WorldName", "",
                "Leave empty to let Planet and GameMode choose the world. Set a file name without the .json " +
                "extension (for example 'Standard-1') to load that world whatever planet it started on; if it " +
                "does not exist, the server creates it with Planet and GameMode."),
            "WORLD_NAME");

        string planet = resolver.String(
            config.Bind("World", "Planet", "Prime",
                "Starting planet of the world the server runs. The server loads the most recently saved world " +
                "that started on this planet with GameMode, and creates one if there is none; worlds of other " +
                "planets stay in DataDirectory. Game 2.210 offers Prime, Humble, Selenea, Toxicity and " +
                "Magnetaris (the server log lists them if the value is wrong). A DLC planet (Humble, Toxicity, " +
                "Magnetaris) must also be listed in [Dlc] EnabledPlanets."),
            "PLANET");

        string gameMode = resolver.String(
            config.Bind("World", "GameMode", "Standard",
                new ConfigDescription("Game mode of the world the server runs, chosen together with Planet.",
                    new AcceptableValueList<string>("Chill", "Standard", "Intense", "Hardcore", "Creative"))),
            "GAME_MODE");

        float autoLoadDelay = resolver.Float(
            config.Bind("World", "AutoLoadDelaySeconds", 3f,
                "Seconds to wait after the main menu is ready before the world is loaded."),
            "AUTOLOAD_DELAY");

        float autoSaveInterval = resolver.Float(
            config.Bind("World", "AutoSaveIntervalMinutes", 5f,
                "Minutes between automatic saves. 0 disables automatic saves (the world is still saved on shutdown)."),
            "AUTOSAVE_MINUTES");

        int backupCount = resolver.Int(
            config.Bind("World", "BackupCount", 10,
                new ConfigDescription("Number of rotating backups kept in DataDirectory/Backups. A backup of the previous " +
                    "state is made before every save. 0 disables backups.", new AcceptableValueRange<int>(0, 1000))),
            "BACKUP_COUNT");

        bool autoPause = resolver.Bool(
            config.Bind("World", "AutoPause", false,
                "Pause the world while no player is connected: machines, growth, terraformation, day and night " +
                "stop, and there are no automatic saves. The world is saved when the last player leaves and " +
                "continues as soon as a player connects. Off: the world also runs without players."),
            "AUTOPAUSE");

        int targetFrameRate = resolver.Int(
            config.Bind("Performance", "TargetFrameRate", 30,
                new ConfigDescription("Frame rate limit of the server simulation. Without a limit a headless server uses a full CPU core.",
                    new AcceptableValueRange<int>(10, 240))),
            "TARGET_FPS");

        string gameLogLevel = resolver.String(
            config.Bind("Logging", "GameLogLevel", "Warning",
                new ConfigDescription("Least severe message of the game itself that is logged. The game only logs exceptions by default.",
                    new AcceptableValueList<string>("Exception", "Error", "Warning", "Log"))),
            "GAME_LOG_LEVEL");

        bool ignoreIcmp = resolver.Bool(
            config.Bind("Server", "IgnoreIcmpPortUnreachable", true,
                "Windows only: stop the server's UDP socket from reporting ICMP 'port unreachable'. Without it, a " +
                "player whose game crashes makes the server deaf to everybody (a Unity Transport issue)."),
            "IGNORE_ICMP");

        string password = resolver.String(
            config.Bind("Security", "Password", "",
                "Server password. Every player who joins is asked in the chat to type it and is removed if they " +
                "do not within PasswordTimeoutSeconds. Leave empty for no password."),
            "PASSWORD");

        int passwordTimeout = resolver.Int(
            config.Bind("Security", "PasswordTimeoutSeconds", 30,
                new ConfigDescription("Seconds a joining player has to type the password.", new AcceptableValueRange<int>(10, 600))),
            "PASSWORD_TIMEOUT");

        int passwordAttempts = resolver.Int(
            config.Bind("Security", "PasswordAttempts", 3,
                new ConfigDescription("Wrong passwords a player may type before being removed.", new AcceptableValueRange<int>(1, 20))),
            "PASSWORD_ATTEMPTS");

        string passwordPrompt = resolver.String(
            config.Bind("Security", "PasswordPrompt",
                "{player}, please type the server password into the chat ({seconds} s left). Nobody else sees it.",
                "Chat message that asks a joining player for the password. Placeholders: {player}, {seconds}."),
            "PASSWORD_PROMPT");

        string passwordAccepted = resolver.String(
            config.Bind("Security", "PasswordAcceptedMessage", "{player} is logged in. Welcome!",
                "Chat message after the right password. Placeholder: {player}."),
            "PASSWORD_ACCEPTED");

        string passwordWrong = resolver.String(
            config.Bind("Security", "PasswordWrongMessage", "{player}, that password is wrong. Attempts left: {attempts}.",
                "Chat message after a wrong password. Placeholders: {player}, {attempts}."),
            "PASSWORD_WRONG");

        string allowedPlayers = resolver.String(
            config.Bind("Security", "AllowedPlayers", "",
                "Comma-separated names of the players who may join, for example 'Player 1, Mein Char Name'. " +
                "Spaces around a name are ignored; upper and lower case must match. A player whose name is not " +
                "listed is removed as soon as the game reports the name. Leave empty to let everybody join. " +
                "Players choose their names themselves: the list keeps out strangers who do not know the names, " +
                "a Password keeps out everybody who does not know it."),
            "ALLOWED_PLAYERS");

        bool networkTrace = resolver.Bool(
            config.Bind("Logging", "NetworkTrace", false,
                "Log transport events, connection approvals and the network driver state with timestamps, " +
                "to diagnose connection problems."),
            "NETWORK_TRACE");

        return new ServerSettings
        {
            Enabled = enabled,
            DataDirectory = Path.GetFullPath(Path.IsPathRooted(dataDirectory) ? dataDirectory : Path.Combine(gameRootPath, dataDirectory)),
            Port = (ushort)Math.Max(1, Math.Min(65535, port)),
            ListenAddress = listenAddress.Trim(),
            ServerName = string.IsNullOrWhiteSpace(serverName) ? "Server" : serverName.Trim(),
            HideHostPlayer = hideHostPlayer,
            EnabledDlcPlanets = dlcPlanets
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(id => id.Trim())
                .Where(id => id.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            WorldName = worldName.Trim(),
            Planet = planet.Trim(),
            GameMode = gameMode.Trim(),
            AutoLoadDelaySeconds = Math.Max(0f, autoLoadDelay),
            AutoSaveIntervalMinutes = Math.Max(0f, autoSaveInterval),
            BackupCount = Math.Max(0, backupCount),
            AutoPause = autoPause,
            TargetFrameRate = targetFrameRate,
            GameLogLevel = ParseLogType(gameLogLevel, log),
            NetworkTrace = networkTrace,
            IgnoreIcmpPortUnreachable = ignoreIcmp,
            Password = password.Trim(),
            PasswordTimeoutSeconds = Math.Max(10, passwordTimeout),
            PasswordAttempts = Math.Max(1, passwordAttempts),
            PasswordPrompt = passwordPrompt,
            PasswordAcceptedMessage = passwordAccepted,
            PasswordWrongMessage = passwordWrong,
            AllowedPlayers = allowedPlayers
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(name => name.Trim())
                .Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToArray(),
        };
    }

    /// <summary>
    /// Converts a configured log level to a Unity <see cref="LogType"/>.
    /// </summary>
    /// <param name="value">The configured value.</param>
    /// <param name="log">Logger for invalid values.</param>
    /// <returns>The log type, <see cref="LogType.Warning"/> if the value is invalid.</returns>
    private static LogType ParseLogType(string value, ManualLogSource log)
    {
        if (Enum.TryParse(value?.Trim(), ignoreCase: true, out LogType result))
        {
            return result;
        }

        log.LogWarning($"Unknown GameLogLevel '{value}', using Warning.");
        return LogType.Warning;
    }

    /// <summary>
    /// Returns a one-line summary of the settings for the log.
    /// </summary>
    /// <returns>The summary.</returns>
    public override string ToString()
    {
        return $"ServerName='{ServerName}', HideHostPlayer={HideHostPlayer}, DataDirectory='{DataDirectory}', Listen={ListenAddress}:{Port}, " +
               $"DlcPlanets={(EnabledDlcPlanets.Count == 0 ? "none" : string.Join(",", EnabledDlcPlanets))}, " +
               $"Planet={Planet}, GameMode={GameMode}, WorldName='{(WorldName.Length == 0 ? "<by planet and mode>" : WorldName)}', " +
               $"Password={(Password.Length == 0 ? "none" : $"set ({PasswordTimeoutSeconds} s, {PasswordAttempts} attempts)")}, " +
               $"AllowedPlayers={(AllowedPlayers.Count == 0 ? "anybody" : string.Join(", ", AllowedPlayers.Select(name => $"'{name}'")))}, " +
               $"AutoSave={AutoSaveIntervalMinutes} min, AutoPause={AutoPause}, " +
               $"Backups={BackupCount}, TargetFrameRate={TargetFrameRate}, GameLogLevel={GameLogLevel}";
    }

    /// <summary>
    /// Resolves configuration values, giving environment variables precedence over the file.
    /// </summary>
    private sealed class Resolver
    {
        private readonly ManualLogSource _log;

        /// <summary>
        /// Creates a resolver that reports overrides to the given log.
        /// </summary>
        /// <param name="log">Logger for override messages.</param>
        public Resolver(ManualLogSource log)
        {
            _log = log;
        }

        /// <summary>Resolves a string setting.</summary>
        /// <param name="entry">The configuration entry.</param>
        /// <param name="name">Environment variable name without <see cref="EnvironmentPrefix"/>.</param>
        /// <returns>The effective value.</returns>
        public string String(ConfigEntry<string> entry, string name)
        {
            return TryGetOverride(name, out string value) ? value : entry.Value ?? string.Empty;
        }

        /// <summary>Resolves a boolean setting (accepts true/false/1/0/yes/no).</summary>
        /// <param name="entry">The configuration entry.</param>
        /// <param name="name">Environment variable name without <see cref="EnvironmentPrefix"/>.</param>
        /// <returns>The effective value.</returns>
        public bool Bool(ConfigEntry<bool> entry, string name)
        {
            if (!TryGetOverride(name, out string value))
            {
                return entry.Value;
            }

            switch (value.Trim().ToLowerInvariant())
            {
                case "1":
                case "true":
                case "yes":
                    return true;
                case "0":
                case "false":
                case "no":
                    return false;
                default:
                    _log.LogWarning($"Ignoring invalid boolean '{value}' in {EnvironmentPrefix}{name}.");
                    return entry.Value;
            }
        }

        /// <summary>Resolves an integer setting.</summary>
        /// <param name="entry">The configuration entry.</param>
        /// <param name="name">Environment variable name without <see cref="EnvironmentPrefix"/>.</param>
        /// <returns>The effective value.</returns>
        public int Int(ConfigEntry<int> entry, string name)
        {
            if (!TryGetOverride(name, out string value))
            {
                return entry.Value;
            }

            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
            {
                return result;
            }

            _log.LogWarning($"Ignoring invalid integer '{value}' in {EnvironmentPrefix}{name}.");
            return entry.Value;
        }

        /// <summary>Resolves a floating point setting (invariant culture).</summary>
        /// <param name="entry">The configuration entry.</param>
        /// <param name="name">Environment variable name without <see cref="EnvironmentPrefix"/>.</param>
        /// <returns>The effective value.</returns>
        public float Float(ConfigEntry<float> entry, string name)
        {
            if (!TryGetOverride(name, out string value))
            {
                return entry.Value;
            }

            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float result))
            {
                return result;
            }

            _log.LogWarning($"Ignoring invalid number '{value}' in {EnvironmentPrefix}{name}.");
            return entry.Value;
        }

        /// <summary>
        /// Reads the environment variable for a setting.
        /// </summary>
        /// <param name="name">Environment variable name without <see cref="EnvironmentPrefix"/>.</param>
        /// <param name="value">The variable's value, if it is set and not empty.</param>
        /// <returns><c>true</c> if the variable overrides the configuration file.</returns>
        private bool TryGetOverride(string name, out string value)
        {
            value = Environment.GetEnvironmentVariable(EnvironmentPrefix + name);
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            _log.LogInfo($"Setting overridden by environment variable {EnvironmentPrefix}{name}.");
            return true;
        }
    }
}
