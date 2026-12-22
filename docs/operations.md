# Operating the server

Day-to-day tasks for both setups. The **data folder** is `saves` next to `compose.yaml` with
[Docker](docker.md), and `ServerData` in the server's game folder [on Windows](windows.md).

## Contents

- [Console commands](#console-commands)
- [Worlds](#worlds)
- [Backups](#backups)
- [Logs](#logs)
- [DLC confirmations](#dlc-confirmations)

## Console commands

| Command | Description |
|---|---|
| `help` | Lists all commands. |
| `status` | Shows world, players, access (password, allowed players), automatic pause, uptime, performance and DLC planets. |
| `players` | Lists the players in the session (the hidden host and players who have not logged in yet are marked). |
| `save` | Saves the world now. |
| `stop` (`quit`, `exit`) | Saves the world and stops the server. |

How to send them:

- **Docker:** `docker compose exec server-1 console <command>` prints the answer;
  `docker compose exec server-1 console` opens an interactive console. In a container, `stop` acts
  as a restart (Docker starts the server again); use `docker compose stop` to stop it.
- **Windows:** `Send-ServerCommand <command>` (see [Windows](windows.md#starting-and-stopping)); the
  answer appears in the log.
- **Command inbox** (both): a text file `<name>.cmd` in `<data folder>\Commands`, one command per
  line. Write the file under another name and rename it to `.cmd` when it is complete; the server
  executes and deletes it within half a second. Files left over from before a start are deleted.
- **Standard input:** when a program starts the server with redirected standard input.

Use `stop` (or `docker compose stop`) to end the server. Killing the process ends it without saving.

## Worlds

Worlds are the `*.json` files in the data folder. The server chooses one by the settings `Planet`
and `GameMode`, or by file name with `WorldName` (Docker: `SERVER_PLANET`, `SERVER_GAMEMODE`,
`SERVER_WORLD` in `.env`); see [Planets and game modes](configuration.md#planets-and-game-modes).
Change worlds only while the server is stopped, otherwise the next save overwrites your change.

**Start a new world:**

- On another planet or game mode: change `Planet` or `GameMode` and restart. The old world stays
  and continues when you switch back.
- On the same planet: stop the server, move the current world file (for example `Prime-1.json`) out
  of the data folder, and start again. The server creates a new world (`Prime-1.json` again, or the
  next free number).
- Or set `WorldName` to a new name; the server creates a world with that name.

**Host a world from single player:**

1. Find the save on Windows in `%USERPROFILE%\AppData\LocalLow\MijuGames\Planet Crafter`. The file
   name is not the name shown in the game; the game shows `saveDisplayName` from inside the file.
2. Stop the server and copy the file into the data folder **under a name that is not taken yet**,
   for example `MyWorld.json`. A single-player `Standard-1.json` would otherwise overwrite a server
   world of the same name.
3. Choose it: `WorldName = MyWorld` (Docker: `SERVER_WORLD=MyWorld`), or set `Planet` and `GameMode`
   to the world's, if it is the only world of that planet and mode.
4. If the world is on a DLC planet, list the planet in `[Dlc] EnabledPlanets`.
5. Start the server. Your character stays yours when you join: the game would give the
   single-player character to the host, and the server prevents that.

**Take a world back to single player:** stop the server and copy the world file into the game's save
folder above.

**Delete a world:** stop the server and delete its file. Its backups stay in `Backups`.

## Backups

Before every save the server copies the current world file to
`Backups/<world>-<yyyyMMdd-HHmmss>.json` and keeps the newest `BackupCount` (10) per world. With an
automatic save every 5 minutes, the backups cover the last 50 minutes of running world. With
`AutoPause`, the world is saved once when the last player leaves and not again while it is paused,
so a quiet night does not push out the backups. The game also writes its own auto-save `Backup.json`
into the data folder; the server never loads it as world.

**Restore a backup:** stop the server, copy the backup over the world file (for example
`Backups/Prime-1-20261221-153000.json` to `Prime-1.json`), start the server.

Back up the whole data folder regularly yourself; it contains everything the server needs besides
the game.

## Logs

| Log | Docker | Windows |
|---|---|---|
| Server log | `docker compose logs -f server-1` | `BepInEx\LogOutput.log` |
| Unity's log | `saves/logs/player.log` | `player.log` (as given with `-logFile`) |
| Wine | `saves/logs/wine.log` | – |

The server log is written in batches and may lag a few seconds behind. For connection problems,
see `NetworkTrace` and `GameLogLevel` in [Configuration](configuration.md#server-settings).

## DLC confirmations

Which DLC planets have been confirmed by an owner is stored in `State/dlc-confirmations.json` in the
data folder. `status` shows the state of every DLC planet. To withdraw the confirmations, stop the
server and delete the file. See [DLC planets](technical.md#dlc-planets).
