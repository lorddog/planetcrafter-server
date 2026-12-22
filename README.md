# Planet Crafter Dedicated Server

A headless dedicated server for [The Planet Crafter](https://store.steampowered.com/app/1284190/The_Planet_Crafter/),
built as [BepInEx 5](https://github.com/BepInEx/BepInEx) plugins on top of an unmodified game
installation. Players join by IP address from the Steam and the GOG version, DLC planets work, and a
Docker image runs the server on Linux.

The project is also meant as a **working example for the game's developers** of how a dedicated
server could fit into the game's existing architecture (`INetworkBackend`,
`UnityTransportNetworkBackend`, `Server.conf`). Every patch documents the equivalent change in the
game's own source, so the patches double as a change list.

> This is a non-commercial fan project. It is not affiliated with or endorsed by Miju Games. It
> contains no game files; you need your own copy of The Planet Crafter.

## Features

- Runs the regular game headless as a direct-IP host, without Steam, GOG Galaxy or a graphics card.
- Chooses or creates the world by starting planet (Prime, Humble, Selenea, Toxicity, Magnetaris)
  and game mode, or hosts an existing single-player world.
- DLC planets: opened for everybody once a player who owns the DLC has joined.
- Optional server password, typed into the in-game chat, and an optional list of allowed player
  names. Until they have logged in, players cannot change the world.
- Automatic saves with rotating backups, clean shutdown, console commands.
- Optional automatic pause: the world stops while nobody plays.
- Stable player identities: everybody keeps their character across restarts.
- Invisible host player: nothing stands in the way at the starting point.
- Docker image: downloads and updates the game with SteamCMD, several servers side by side.

## Components

| Component | Runs on | Purpose |
|---|---|---|
| `PlanetCrafter.DedicatedServer` | the server's game copy | Runs the game as a headless dedicated server. |
| `PlanetCrafter.DirectConnect` | every player's game | Lets Steam players join by IP address and reports the player's DLCs to the server. |
| Docker image (`docker/`, `compose.yaml`) | Linux or Windows with Docker | Runs the server under Wine with everything set up automatically. |

## Quick start

**Server with Docker** (Linux or Windows; needs a Steam account that owns the game):

```sh
git clone https://github.com/lorddog/planetcrafter-server.git planetcrafter-server
cd planetcrafter-server
cp .env.example .env                       # set password, allowed players, planet, game mode
docker compose up -d --build
docker compose exec server-1 steam-login   # once: SteamCMD downloads the game
docker compose logs -f server-1            # wait for "Server '...' is ready"
```

Open UDP port 7777. Details: [Docker](docs/docker.md). Without Docker: [Windows](docs/windows.md).

**Players:** extract `PlanetCrafter.DirectConnect-<version>-with-BepInEx.zip` from the
[releases](https://github.com/lorddog/planetcrafter-server/releases/latest) into the game folder (BepInEx and the
compiled client plugin, nothing to build), then **Multiplayer** → enter `host:7777` → **Join**.
Details: [Joining as a player](docs/players.md).

## Documentation

| Page | For |
|---|---|
| [Docker](docs/docker.md) | Running the server on Linux or Windows with Docker. |
| [Windows](docs/windows.md) | Running the server natively on Windows. |
| [Joining as a player](docs/players.md) | Installing the client plugin and joining. |
| [Configuration](docs/configuration.md) | All settings, planets and game modes. |
| [Operating the server](docs/operations.md) | Commands, worlds, importing saves, backups, logs. |
| [Troubleshooting](docs/troubleshooting.md) | Common problems and messages. |
| [How it works](docs/technical.md) | Design, patches and their equivalent in the game. |
| [Findings for the developers](docs/findings.md) | Issues found in the game and Unity, with evidence. |
| [Building from source](docs/building.md) | Build, project layout, testing, releases. |
| [Changelog](CHANGELOG.md) | Changes per version. |

## Status

Version 1.0.0, tested with game version 2.210 and BepInEx 5.4.23.6:

- **Tested** on Windows 11, natively and with Docker Desktop: hosting, joining from the Steam and the
  GOG version, DLC confirmation, server password, list of allowed players, held requests before
  login, world selection and creation, backups, clean shutdown, two servers side by side, SteamCMD
  download, recovery from crashed clients.
- **Not tested yet:** a Linux host for the Docker image, travelling to a DLC planet in the game,
  joining a Steam friend by invite code with the client plugin installed, and logging in from a game
  with a window while the server holds the player's requests (tested with headless clients only).

Known limits:

- DLC ownership is reported by the client plugin and cannot be verified by the server.
- Until they have typed the password, players are in the world for up to the configured time
  (30 seconds by default). They can walk around and look, but everything they do to the world
  waits until they have logged in.
- Player names are chosen by the players: the list of allowed players keeps out strangers, but only
  the password keeps out somebody who knows a listed name.
- New players arrive where the hidden host stands: the world's starting point. In a terraformed
  world that place can be under water, and new players drown on arrival (see
  [Troubleshooting](docs/troubleshooting.md#new-players-drown-when-they-arrive)).
- Server and players need the same game version; a game update may need a new version of this
  project.

## License

[MIT](LICENSE). The Planet Crafter is developed by Miju Games; its name and game files belong to
their owners.

## Credits

- The idea of driving the game as a headless host with a BepInEx plugin was explored earlier by
  *soulo*'s "Planet Crafter Dedicated Host" plugin. This project is an independent implementation.
- [BepInEx](https://github.com/BepInEx/BepInEx) and [Harmony](https://github.com/pardeike/Harmony)
  make the plugins possible.
