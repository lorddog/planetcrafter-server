# Changelog

All notable changes to this project are listed here. The project uses
[semantic versioning](https://semver.org/).

## 1.0.0 - 2026-12-22

First release. Tested with The Planet Crafter 2.210 (Steam build 27444506) and BepInEx 5.4.23.6.

### Server plugin (`PlanetCrafter.DedicatedServer`)

- Runs the game headless (`-batchmode -nographics`) as direct-IP host with the game's own
  `UnityTransportNetworkBackend`; no Steam, GOG Galaxy or PlayFab needed for networking.
- Own data folder for worlds, backups and state; the game's save folder is never touched.
- World chosen by starting planet and game mode (Prime, Humble, Selenea, Toxicity, Magnetaris;
  Chill to Creative) or by file name, and created like "New game" if there is none.
- Hidden host player: kept alive and invisible to players; new players arrive at the starting point
  as usual.
- Stable player identities (SteamID64, or the name for players without Steam); single-player worlds
  keep their player's character.
- DLC planets offered by the operator and opened once a player who owns the DLC has joined.
- Optional server password, typed into the chat, with timeout and attempt limit.
- Optional list of allowed player names; other players are removed as soon as their name arrives.
- Players who have not logged in yet cannot change the world: their requests are held back and
  carried out once they log in.
- Automatic saves with rotating backups, save on shutdown.
- Optional automatic pause: the world stops while no player is connected.
- Console commands (`help`, `status`, `players`, `save`, `stop`) on standard input and through a
  command inbox.
- On Windows the server stays reachable when a player's game crashes (Unity Transport ICMP issue).
- Every setting in the BepInEx configuration file or as environment variable.

### Client plugin (`PlanetCrafter.DirectConnect`)

- Multiplayer button and direct-IP join in the Steam version, with the DLCs still detected.
- Reports the player's DLC planets to the server.
- Launch options `-connect` and `-name`; developer aids behind `[Diagnostics] DeveloperTools`.

### Docker

- One image for Linux (Docker Engine) and Windows (Docker Desktop): the game runs under Wine, is
  downloaded and updated with SteamCMD, and the server plugin is built against it on start.
- Several servers side by side, graceful stop with save, console access, settings in `.env`
  (password, allowed players, planet, game mode, world, automatic pause).
- Tested on Docker Desktop (Windows 11); a Linux host is not tested yet.

### Release packages

- Compiled packages for players and Windows servers: `-with-BepInEx` zips with BepInEx 5.4.23.6
  (unchanged) and the plugin, extracted into the game folder in one step, and plugin-only zips for
  game folders that have BepInEx already. Third-party licenses are included; the source code of
  BepInEx's loader (UnityDoorstop, LGPL 2.1) is part of the release.
