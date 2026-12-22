# Configuration

## Contents

- [Where settings live](#where-settings-live)
- [Server settings](#server-settings)
- [Planets and game modes](#planets-and-game-modes)
- [Docker: `.env` and container settings](#docker-env-and-container-settings)
- [Client plugin settings](#client-plugin-settings)

## Where settings live

| What | File | Created |
|---|---|---|
| Server plugin | `BepInEx\config\planetcrafter.dedicatedserver.cfg` in the server's game folder | on the first start |
| Client plugin | `BepInEx\config\planetcrafter.directconnect.cfg` in the player's game folder | on the first start |
| Docker | `compose.yaml` and `.env` next to it | by you (`.env` from `.env.example`) |

Every server setting can also be given as an environment variable, which is how the Docker image
configures the server. An environment variable wins over the file but is never written back to it;
an empty variable counts as not set. The server logs every setting that an environment variable
overrides, and prints the effective settings at startup (the password only as `set` or `none`).

Settings are read once at startup. Restart the server after a change.

## Server settings

| Section | Setting | Default | Environment variable | Description |
|---|---|---|---|---|
| Server | `Enabled` | `true` | `PLANETCRAFTER_SERVER_ENABLED` | Run this game instance as dedicated server. `false` starts the game normally. |
| Server | `ServerName` | `Server` | `PLANETCRAFTER_SERVER_NAME` | Name of the server. It is the name of the hidden host player; players see it as the sender of the server's chat messages. |
| Server | `HideHostPlayer` | `true` | `PLANETCRAFTER_SERVER_HIDE_HOST` | Hide the host player's character from all players. It stays at the starting point, where new players arrive, but nobody sees it there, bumps into it or finds it on the map. |
| Server | `DataDirectory` | `ServerData` | `PLANETCRAFTER_SERVER_DATA_DIR` | Folder for worlds, backups, `Server.conf` and server state. Relative paths are resolved against the game folder. The game's own save folder is never used. Set by the Docker image. |
| Server | `Port` | `7777` | `PLANETCRAFTER_SERVER_PORT` | UDP port the server listens on (1-65535). |
| Server | `ListenAddress` | `0.0.0.0` | `PLANETCRAFTER_SERVER_LISTEN_ADDRESS` | IP address to listen on. `0.0.0.0` listens on all IPv4 interfaces; `127.0.0.1` only accepts players on the same machine. |
| Server | `IgnoreIcmpPortUnreachable` | `true` | `PLANETCRAFTER_SERVER_IGNORE_ICMP` | Windows only: keeps the server reachable when a player's game crashes (see [Findings](findings.md#a-crashed-client-makes-a-direct-ip-host-on-windows-deaf)). |
| World | `Planet` | `Prime` | `PLANETCRAFTER_SERVER_PLANET` | Starting planet of the world the server runs (see [below](#planets-and-game-modes)). |
| World | `GameMode` | `Standard` | `PLANETCRAFTER_SERVER_GAME_MODE` | Game mode of the world: `Chill`, `Standard`, `Intense`, `Hardcore` or `Creative`. |
| World | `WorldName` | *(empty)* | `PLANETCRAFTER_SERVER_WORLD_NAME` | Load a world by file name, without `.json`, whatever planet it started on. Empty: chosen by `Planet` and `GameMode`. An unknown name creates a new world with that name. |
| World | `AutoLoadDelaySeconds` | `3` | `PLANETCRAFTER_SERVER_AUTOLOAD_DELAY` | Seconds to wait after the main menu is ready before the world is loaded. |
| World | `AutoSaveIntervalMinutes` | `5` | `PLANETCRAFTER_SERVER_AUTOSAVE_MINUTES` | Minutes between automatic saves. `0` disables them; the world is still saved on shutdown. |
| World | `BackupCount` | `10` | `PLANETCRAFTER_SERVER_BACKUP_COUNT` | Rotating backups kept per world in `Backups` (0-1000). A backup of the previous state is made before every save. `0` disables backups. |
| World | `AutoPause` | `false` | `PLANETCRAFTER_SERVER_AUTOPAUSE` | Pause the world while no player is connected: machines, growth, terraformation, day and night stop, and there are no automatic saves. The world is saved when the last player leaves and continues as soon as a player connects. `false`: the world also runs without players. See [Automatic pause](technical.md#automatic-pause). |
| Dlc | `EnabledPlanets` | *(empty)* | `PLANETCRAFTER_SERVER_DLC_PLANETS` | Comma-separated DLC planets the server offers: `Humble`, `Toxicity`, `Magnetaris`. See [DLC planets](technical.md#dlc-planets). |
| Security | `Password` | *(empty)* | `PLANETCRAFTER_SERVER_PASSWORD` | Server password. Every player who joins must type it into the chat. Empty: no password. Case-sensitive; spaces around it are ignored. |
| Security | `PasswordTimeoutSeconds` | `30` | `PLANETCRAFTER_SERVER_PASSWORD_TIMEOUT` | Seconds a joining player has to type the password (10-600). |
| Security | `PasswordAttempts` | `3` | `PLANETCRAFTER_SERVER_PASSWORD_ATTEMPTS` | Wrong passwords a player may type before being removed (1-20). |
| Security | `PasswordPrompt` | *(English text)* | `PLANETCRAFTER_SERVER_PASSWORD_PROMPT` | Chat message that asks for the password. Placeholders `{player}`, `{seconds}`. |
| Security | `PasswordAcceptedMessage` | *(English text)* | `PLANETCRAFTER_SERVER_PASSWORD_ACCEPTED` | Chat message after the right password. Placeholder `{player}`. |
| Security | `PasswordWrongMessage` | *(English text)* | `PLANETCRAFTER_SERVER_PASSWORD_WRONG` | Chat message after a wrong password. Placeholders `{player}`, `{attempts}`. |
| Security | `AllowedPlayers` | *(empty)* | `PLANETCRAFTER_SERVER_ALLOWED_PLAYERS` | Comma-separated names of the players who may join, for example `Player 1, Mein Char Name`. Spaces around a name are ignored; upper and lower case must match. Anybody else is removed as soon as the game reports the name. Empty: everybody may join. See [Allowed players](technical.md#allowed-players-and-logging-in). |
| Performance | `TargetFrameRate` | `30` | `PLANETCRAFTER_SERVER_TARGET_FPS` | Frame rate limit of the server simulation (10-240). Without a limit a headless server uses a full CPU core. |
| Logging | `GameLogLevel` | `Warning` | `PLANETCRAFTER_SERVER_GAME_LOG_LEVEL` | Least severe message of the game itself that is logged: `Exception`, `Error`, `Warning` or `Log`. |
| Logging | `NetworkTrace` | `false` | `PLANETCRAFTER_SERVER_NETWORK_TRACE` | Log transport events, connection approvals and the network driver state, to diagnose connection problems. |

## Planets and game modes

`Planet` and `GameMode` decide which world the server runs:

- The server loads the most recently saved world in the data directory that was started on
  `Planet` with `GameMode`. It reads both from the save file without loading the world.
- If there is none, it creates one, as "New game" in the main menu would, and names it after the
  planet (`Humble-1`).
- Worlds of other planets or modes stay in the data directory and are listed in the log. Switch the
  setting back and the server continues that world.
- `WorldName` overrides the choice and loads a world by file name, whatever planet it started on
  (for imported worlds); if that file does not exist, the server creates it with `Planet` and
  `GameMode`.

To change the planet, edit the setting and restart the server (Docker: `docker compose up -d`).

`Planet` accepts the starting planets of the game's "New game" dialog (game 2.210):

| Planet | DLC | Note |
|---|---|---|
| `Prime` | no | Default. |
| `Humble` | yes | Also list it in `[Dlc] EnabledPlanets`. |
| `Selenea` | no | |
| `Toxicity` | yes | Also list it in `[Dlc] EnabledPlanets`. |
| `Magnetaris` | yes | Also list it in `[Dlc] EnabledPlanets`. |

Aqualis and Skeo are not starting planets; players reach them by travelling. If the value is not a
starting planet, the server stops with an error that lists the valid ones (a container waits
instead of restarting). The list comes from the game's planet list (`PlanetData.startingPlanet`),
the same source as the "New game" dialog, so a future game version with more planets needs no
change here.

The starting planet identifies a world; it never changes. Inside a world, the game itself decides
where a session continues: `SavedDataHandler.InitSavedData` loads the planet of the host player
(`JsonablePlayerState.planetId`, here the hidden host), so a world whose players travelled from
Prime to Aqualis continues on Aqualis and is still chosen by `Planet = Prime`. The server does not
move a world to another planet; that happens only by travelling in the game.

`GameMode` accepts the presets of the "New game" dialog: `Chill`, `Standard`, `Intense`,
`Hardcore` and `Creative`. According to the game code, achievements are off in worlds with free
crafting (Creative) or with everything unlocked, as in the game itself.

## Docker: `.env` and container settings

`compose.yaml` holds the settings of each server as environment variables. All
[server settings](#server-settings) can be added there. For `server-1`, the values that differ
between installations come from the file `.env` next to `compose.yaml` (copy `.env.example`):

| `.env` variable | Sets | Default |
|---|---|---|
| `SERVER_PASSWORD` | `PLANETCRAFTER_SERVER_PASSWORD` | *(no password)* |
| `SERVER_ALLOWED_PLAYERS` | `PLANETCRAFTER_SERVER_ALLOWED_PLAYERS` | *(everybody may join)* |
| `SERVER_PLANET` | `PLANETCRAFTER_SERVER_PLANET` | `Prime` |
| `SERVER_GAMEMODE` | `PLANETCRAFTER_SERVER_GAME_MODE` | `Standard` |
| `SERVER_WORLD` | `PLANETCRAFTER_SERVER_WORLD_NAME` | *(chosen by planet and mode)* |
| `SERVER_AUTOPAUSE` | `PLANETCRAFTER_SERVER_AUTOPAUSE` | `false` |

In `.env`, quotes around the list are optional: `SERVER_ALLOWED_PLAYERS=Player 1, Spieler drei` and
`SERVER_ALLOWED_PLAYERS="Player 1, Spieler drei"` mean the same. A name that contains a comma cannot be
listed.

`.env` is ignored by git, so the password does not end up in the repository. A second server gets
its values directly in its own service block. `docker compose config` shows the resolved settings
without starting anything (it prints the password as well).

The container itself understands these variables:

| Variable | Default | Description |
|---|---|---|
| `UPDATE_ON_START` | `true` | Check for a game update with SteamCMD when the container starts (at most every 15 minutes). |
| `STEAM_USERNAME` | *(from `steam-login`)* | Steam account for downloads. |
| `STOP_TIMEOUT` | `90` | Seconds the server gets to save and stop before it is ended. |
| `TZ` | `UTC` | Time zone of log and backup times, e.g. `Europe/Berlin`. |

`PLANETCRAFTER_SERVER_DATA_DIR` is set by the container (`/server/data`, the `saves` folder).

## Client plugin settings

`BepInEx\config\planetcrafter.directconnect.cfg` in the player's game folder:

| Section | Setting | Default | Description |
|---|---|---|---|
| General | `Enabled` | `true` | `false` turns the plugin off: no patches, the game behaves as without it. |
| Diagnostics | `GameLogLevel` | `Exception` | The game's own log filter. `Warning` or `Log` shows why a connection fails (in `BepInEx\LogOutput.log`). |
| Diagnostics | `DeveloperTools` | `false` | Aids for development and automated tests: a report about the main menu's join buttons in the log, and the launch option `-quit-after <seconds>`. |

Launch options of the client plugin (Steam: right-click the game, **Properties**, **Launch
options**):

| Option | Description |
|---|---|
| `-connect <host:port>` | Join this server directly from the main menu. Fills in and confirms the direct-IP dialog. |
| `-name <player name>` | Player name for the join (GOG version only; the Steam version always uses the Steam name). |
| `-quit-after <seconds>` | Quit the game normally that many seconds after joining. Needs `DeveloperTools = true`. |
