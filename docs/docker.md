# Running the server with Docker

The image runs the Windows game under Wine on Linux. The same image works on a Linux server
(Docker Engine) and on Windows (Docker Desktop). It downloads the game with SteamCMD, installs
BepInEx, builds the server plugin from this repository against the downloaded game, creates a
world on first start and runs the server. Nothing has to be installed by hand besides Docker.

> **Tested** on Docker Desktop (Windows 11, WSL 2): first start with an empty data folder (BepInEx
> installation, plugin build, new world), joining from Windows clients, two servers at the same time
> on different ports, console commands, `docker compose stop` with save, waiting for a Steam login,
> and the SteamCMD login and download with a real account. **Not tested yet: a Linux host.** The
> Linux steps below follow Docker's standard installation; please report problems.

## Contents

- [Requirements](#requirements)
- [Install Docker](#install-docker)
- [Set up the server](#set-up-the-server)
- [Open the port](#open-the-port)
- [Everyday use](#everyday-use)
- [Game updates](#game-updates)
- [Several servers](#several-servers)
- [The `saves` folder](#the-saves-folder)

## Requirements

- A 64-bit Intel or AMD machine (Wine cannot run the game on ARM), Docker with Compose v2.
- About 3 GB of disk for the image and 7 GB per server for its game copy. Measured per idle server:
  1.3 GB of RAM and about a third of one CPU core (Wine adds most of that; natively on Windows
  the same server needs about 6 %).
- A Steam account that owns The Planet Crafter. SteamCMD needs it to download the game; the
  server itself runs without Steam. GOG has no command line download, so GOG owners need a Steam
  copy for the container or run the server [on Windows](windows.md).
- Internet access for building the image (Debian packages, .NET SDK, BepInEx, SteamCMD).

## Install Docker

**Linux** (Ubuntu or Debian), with Docker's installation script:

```sh
curl -fsSL https://get.docker.com | sudo sh
sudo usermod -aG docker $USER      # then log out and in again
docker compose version             # must show v2.x
```

**Windows:** install [Docker Desktop](https://www.docker.com/products/docker-desktop/) with the WSL 2
backend.

## Set up the server

1. **Get the files.** Clone the repository, or download and extract the source code of the
   [latest release](https://github.com/lorddog/planetcrafter-server/releases/latest):

   ```sh
   git clone https://github.com/lorddog/planetcrafter-server.git planetcrafter-server
   cd planetcrafter-server
   ```

2. **Settings.** Copy `.env.example` to `.env` and fill it in:

   ```sh
   cp .env.example .env
   nano .env
   ```

   ```ini
   SERVER_PASSWORD=choose-a-password
   SERVER_ALLOWED_PLAYERS=Player 1, Spieler drei
   SERVER_GAMEMODE=Standard
   SERVER_PLANET=Prime
   SERVER_WORLD=
   SERVER_AUTOPAUSE=false
   ```

   | Variable | Values |
   |---|---|
   | `SERVER_PASSWORD` | The password players type into the chat; empty for none. |
   | `SERVER_ALLOWED_PLAYERS` | Comma-separated player names that may join, exactly as in the game; empty: everybody. |
   | `SERVER_GAMEMODE` | `Chill`, `Standard`, `Intense`, `Hardcore`, `Creative` |
   | `SERVER_PLANET` | `Prime`, `Humble`, `Selenea`, `Toxicity`, `Magnetaris` |
   | `SERVER_WORLD` | A world's file name in `saves` without `.json`; empty: chosen by planet and mode. |
   | `SERVER_AUTOPAUSE` | `true`: the world pauses while no player is connected. `false`: it also runs without players. |

   In `compose.yaml`, set the server name (`PLANETCRAFTER_SERVER_NAME`) and the DLC planets the
   server offers (`PLANETCRAFTER_SERVER_DLC_PLANETS`). A DLC planet as `SERVER_PLANET` must be in that
   list. All settings: [Configuration](configuration.md).

3. **Optional: bring a world.** To continue an existing world, put its file into a folder `saves`
   next to `compose.yaml` and choose it (see [Worlds](operations.md#worlds)). Without one, the
   server creates a new world.

4. **Build and start:**

   ```sh
   docker compose up -d --build
   ```

   The first build takes a few minutes.

5. **Log in to Steam once:**

   ```sh
   docker compose exec server-1 steam-login
   ```

   `steam-login` asks for the Steam user name; SteamCMD then asks for the password and the Steam
   Guard code. It is needed once: SteamCMD keeps a login token in the `steam` volume (the password
   itself is not stored), and every later start uses it to check for game updates. The server waits
   for the login on its first start, then downloads the game (about 7 GB), creates or loads the
   world and logs `Server '<name>' is ready`.

6. **Watch it start:**

   ```sh
   docker compose logs -f server-1      # Ctrl+C leaves the log; the server keeps running
   ```

## Open the port

Players connect over UDP, port `7777` by default:

- Firewall of the host, for example `sudo ufw allow 7777/udp` if `ufw` is active.
- Firewall of the hosting provider, if the server is rented.
- Port forwarding in the router (UDP 7777 to the server), if the server runs at home.

Players join with `<address of the host>:7777` (see [Joining as a player](players.md)).

## Everyday use

| Task | Command |
|---|---|
| Follow the log | `docker compose logs -f server-1` |
| Send a command | `docker compose exec server-1 console status` (or `save`, `players`, `help`) |
| Interactive console | `docker compose exec server-1 console` |
| Stop (saves the world) | `docker compose stop` |
| Start again | `docker compose start` |
| Apply changed settings | `docker compose up -d` |
| Update to a new version of this project | replace the files (or `git pull`), then `docker compose up -d --build` |
| Check `compose.yaml` and `.env` | `docker compose config` (prints the password as well) |

`docker compose stop` asks the server to save and waits for it (up to two minutes). The server
command `stop` ends the server process; Docker then starts it again, so inside a container it acts
as a restart. A server that crashes is restarted by Docker as well.

When the settings prevent the start (for example an unknown planet), the server logs the reason and
the container waits instead of restarting. Fix the setting and run `docker compose up -d`.

The server log may lag a few seconds behind: BepInEx writes its log in batches. The `console`
command waits for the server's answer.

## Game updates

On every start the container checks for a game update (at most every 15 minutes, so that a server
that keeps crashing does not log in to Steam again and again). Players need the same game version
as the server: after a game update, restart the server with `docker compose restart`. Set
`UPDATE_ON_START: "false"` in `compose.yaml` to keep a version. When the plugin no longer builds
against an updated game, the container says so and waits instead of starting; a new version of this
project is needed then.

## Several servers

Each server is one service in `compose.yaml` with its own host port, its own game volume and its
own save folder; the file contains a commented example for `server-2` on port `7778` with the
folder `saves-2`. Inside the container the server always uses port 7777, so `status` shows 7777;
players use the host port. All servers share the Steam login (volume `steam`); their updates run
one after the other.

One world must only run on one server at a time. Two servers with copies of the same world would
create two separate save states.

## The `saves` folder

Each server keeps its data in a folder next to `compose.yaml` (`saves` for `server-1`), mounted as
`/server/data`; it is not part of git:

```
compose.yaml
.env
saves/
  Prime-1.json           worlds (the game's Backup.json is its own auto-save, not a world)
  Backups/               rotating backups of the worlds
  State/                 DLC confirmations
  logs/                  Unity's player.log and Wine's output
  Commands/              command inbox (see console)
  Server.conf            written by the server on every start
```

On Linux the container gives the files to its user (uid 1000), usually the first user of the host.

Worlds, backups and planet changes: see [Operating the server](operations.md).
