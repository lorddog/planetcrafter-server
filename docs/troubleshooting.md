# Troubleshooting

## Contents

- [Players cannot connect](#players-cannot-connect)
- [A player is rejected or removed](#a-player-is-rejected-or-removed)
- [The server does not start](#the-server-does-not-start)
- [Docker](#docker)
- [In the game](#in-the-game)
- [New players drown when they arrive](#new-players-drown-when-they-arrive)
- [Harmless messages](#harmless-messages)
- [Reporting a problem](#reporting-a-problem)

## Players cannot connect

- **No Multiplayer button in the Steam version:** the client plugin is missing or not loaded. Check
  that `BepInEx\LogOutput.log` in the player's game folder contains
  `Planet Crafter Direct Connect ... loaded.` (see [Joining as a player](players.md#installation)).
- **Is the server running?** The server log must contain `Server '<name>' is ready`.
- **Port:** players connect over **UDP** (7777 by default). Check the firewall of the server, the
  firewall of the hosting provider and, for a server at home, the port forwarding in the router.
  Forwarding TCP only is not enough.
- **Address:** `host:port`, for example `192.0.2.10:7777`. With Docker, the port is the host port in
  `compose.yaml` (`"7778:7777/udp"` means 7778).
- **Same game version:** the server and all players need the same game version. Docker updates the
  game on start; restart the server after a game update (`docker compose restart`).
- **Details:** set `[Diagnostics] GameLogLevel = Log` in the player's client plugin, and
  `NetworkTrace = true` on the server (Docker: `PLANETCRAFTER_SERVER_NETWORK_TRACE: "true"`), then try
  again and read both logs.

## A player is rejected or removed

| Server log | Meaning |
|---|---|
| `Client #n rejected: the world is on the unconfirmed DLC planet '<planet>' ...` | The world is on a DLC planet that no owner has confirmed yet. A player who owns the DLC (with the client plugin) has to join first. `(it reported no DLC planets, or it has no client plugin)` means the player's game reported none. |
| `Removing player '<name>' (client #n): too many wrong passwords` | Wrong server password too often. The player can join again. |
| `Removing player '<name>' (client #n): no password within 30 s` | The player did not type the password into the chat in time. |
| `Refusing player '<name>' (client #n): the name is not on the list of allowed players` | The name is not in `[Security] AllowedPlayers` (Docker: `SERVER_ALLOWED_PLAYERS` in `.env`). Names must match exactly, including upper and lower case; the log shows the name as the game reported it. A Steam player who changed their Steam name needs the new name on the list. |
| `Removing client #n: its game did not report a player name within 120 s` | With a password or a list of allowed players, a player's game has 120 seconds to load the world. A very slow computer, or a game that is not a regular client. |
| `Refusing client #n: its game reported an empty player name` | Only a modified game sends no name; the regular game always sends one. |
| `Client #n sent more than ... requests ... before logging in` | The player's game sent an unusual amount of requests before logging in and was removed. |

## The server does not start

- **Unknown planet or game mode** (when the server has to create a world): the log names the problem
  and lists the valid starting planets. The Docker container then waits instead of restarting; fix
  the setting and run `docker compose up -d`.
- **A DLC planet as starting planet** must also be listed in `[Dlc] EnabledPlanets`
  (Docker: `PLANETCRAFTER_SERVER_DLC_PLANETS`).
- **A world loads that you did not expect:** the server takes the most recently saved world of the
  configured planet and game mode, or the one in `WorldName`. The log lists the worlds it did not
  load (`Not loading world ...`). A `WorldName` that does not exist creates a new, empty world with
  that name; check the spelling and the case.
- **Windows:** BepInEx must be in the server copy (`winhttp.dll` next to `Planet Crafter.exe`), and
  the plugin in `BepInEx\plugins\PlanetCrafter.DedicatedServer\`. `BepInEx\LogOutput.log` shows
  whether it was loaded.

## Docker

| Message | What to do |
|---|---|
| `invalid interpolation format for services...` | A `${...}` in `compose.yaml` is wrong. The default value needs `:-`, for example `"${SERVER_PLANET:-Prime}"`. |
| The `.env` value has no effect | The variable name in `.env` must match `compose.yaml` exactly (`SERVER_PLANET`, not `SERVER1_PLANET`). `docker compose config` shows the resolved values. |
| `The game is downloaded with SteamCMD and needs a Steam account ...` | Run `docker compose exec server-1 steam-login` once. |
| `The login was not stored. Run steam-login again.` | The password or the Steam Guard code was wrong, or the login timed out. Try again. |
| `No Steam login is stored, so the game cannot be updated.` | The server starts the installed game; log in with `steam-login` to get updates again. |
| `The server plugin does not build against this game version` | A game update changed what the plugin relies on. A new version of this project is needed. |
| `The server cannot start; see the messages above.` | Read the lines above, fix the cause, then `docker compose up -d`. |
| `User planetcrafter (uid 1000) cannot write to ...` | The data folder belongs to another user and could not be handed over. Give it to uid 1000: `sudo chown -R 1000:1000 saves`. |

## In the game

- **"Modded" in the bottom right corner:** normal with BepInEx plugins installed; see
  [Good to know](players.md#good-to-know).
- **Gauges do not move:** fixed in 1.0 (the intro video stopped time on the server, see
  [Findings](findings.md#the-intro-video-stops-time-on-a-host-without-graphics)). The server log
  says `The game set the time scale to 0 ...` when the server had to correct it.
- **The pause menu freezes the game but oxygen goes down:** the server keeps running while you are in
  the menu; see [Good to know](players.md#good-to-know).
- **A player lost their character (GOG version):** players without Steam are recognized by name.
  Joining with another name creates a new character.

## New players drown when they arrive

New players (who have no character in the world yet) arrive where the hidden host player stands, as
in regular multiplayer where they arrive next to the host. The hidden host stays at the world's
starting point. In a world that has been terraformed for a long time, the water may have risen above
that point: new players then arrive under water, run out of oxygen and die, and each death leaves a
container with some of their items. Players who already have a character arrive where they left.

Seen in a copy of a played Prime world, also without password and list, so it is not caused by the
login. There is no setting yet to choose another arrival point.

## Harmless messages

- `cant resolve internal call to "UnityEngine.UnityLogWriter::WriteStringToUnityLogImpl"` and
  "Your mono runtime and class libraries are out of sync" at startup: BepInEx 5 on Unity 6 probes
  for a function that no longer exists and falls back to another one.
- `Failed to sign in for reason FAILURE_REASON_GALAXY_SERVICE_NOT_AVAILABLE` in Unity's log of the
  server: the server runs without GOG Galaxy, which it does not need.

## Reporting a problem

Open an issue on [GitHub](https://github.com/lorddog/planetcrafter-server/issues) with:

- the game version and the version of this project (the first lines of the server log),
- Docker or Windows, and the operating system,
- the server log around the problem (Docker: `docker compose logs server-1`), and for join problems
  the player's `BepInEx\LogOutput.log`.

Remove passwords and other private data before you post logs.
