# Joining as a player

To join a dedicated server, every player needs BepInEx 5 and the `PlanetCrafter.DirectConnect` plugin
in the game folder they play with.

- **Steam version:** required. Without it the Steam version offers no join by IP address, and
  without Steam the game does not detect the DLCs.
- **GOG version:** joining works without it, but the server only learns about your DLC planets
  through the plugin. On a server whose DLC planet nobody has confirmed yet, players without the
  plugin cannot join (see [DLC planets](technical.md#dlc-planets)).

Nothing of the game itself is changed: BepInEx loads through `winhttp.dll` next to the game's exe.

## Contents

- [Installation](#installation)
- [Joining a server](#joining-a-server)
- [Server password and allowed players](#server-password-and-allowed-players)
- [Good to know](#good-to-know)
- [Settings](#settings)
- [Removing it](#removing-it)

## Installation

1. **Close the game.** Find the game folder: in Steam, right-click The Planet Crafter →
   **Manage** → **Browse local files** (usually
   `C:\Program Files (x86)\Steam\steamapps\common\The Planet Crafter`). In GOG Galaxy: the game's
   settings → **Manage installation** → **Show folder**.
2. **Download** `PlanetCrafter.DirectConnect-<version>-with-BepInEx.zip` from the
   [releases](https://github.com/lorddog/planetcrafter-server/releases/latest). It holds BepInEx 5.4.23.6,
   unchanged from the [BepInEx release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6),
   and the compiled plugin: there is nothing to build and no other tool to install.
3. **Extract it into the game folder**, so that `winhttp.dll`, `doorstop_config.ini` and the
   `BepInEx` folder sit next to `Planet Crafter.exe`. The plugin ends up in
   `BepInEx\plugins\PlanetCrafter.DirectConnect\PlanetCrafter.DirectConnect.dll`.

Check: after the next start, `BepInEx\LogOutput.log` in the game folder contains
`Planet Crafter Direct Connect 1.0.0 loaded.`

**BepInEx installed already** (for example for other mods)? Take
`PlanetCrafter.DirectConnect-<version>.zip` instead. It holds only the plugin folder and leaves
BepInEx and its settings as they are. The same zip updates the plugin to a new version: extract it
over the old one.

## Joining a server

1. Start the game as usual (through Steam or GOG).
2. Choose **Multiplayer** in the main menu.
3. Enter the server address as `address:port`, for example `192.0.2.10:7777`. The port can be left
   out if it is 7777. The game's network code also accepts a host name such as
   `play.example.com:7777`; tested were IP addresses.
4. Press **Join**. The game remembers the address for next time.

In the Steam version the game uses your Steam name as player name; the name field only applies to
the GOG version.

**Launch option:** `-connect <host:port>` joins directly when the game starts (Steam: right-click
the game → **Properties** → **Launch options**). The GOG version also takes `-name <player name>`.
Remove the option again to get the main menu.

## Server password and allowed players

If the server has a password, it asks you in the chat right after you join:

1. Open the chat and type the password.
2. Nobody else sees what you type, not even yourself in the chat.
3. The server confirms that you are logged in.

Without the right password in time (30 seconds by default) or after too many wrong tries (3 by
default), the server removes you; you can join again and retry. Each join needs the password again.

Until you have logged in, you can walk around and look, but whatever you do to the world (build,
pick up, take from a container, ...) waits: the server carries it out once you are logged in. Your
backpack also appears only then. Type the password first, then play.

**List of allowed players:** a server can also let in only the players on its list. If your name is
not on it, the server removes you right after the world has loaded. The name is your Steam name
(Steam version) or the name you join with (GOG version; without one, the game uses
`Convict-<number>`), with exactly the same upper and lower case.
If you change your Steam name, ask the operator to update the list.

## Good to know

- **Same game version:** your game must have the same version as the server. After a game update,
  the server needs to be updated too.
- **"Modded" in the bottom right corner:** the game shows this whenever `BepInEx\plugins` contains
  any file, and marks saves as modded for the developers' bug reports. According to the game code it
  changes nothing else: achievements depend only on the game mode (Creative and "everything
  unlocked" turn them off, as always).
- **Where you start:** new players arrive at the starting point of the world. The server has an
  invisible host player standing there; you will not see or bump into it. In a long-terraformed world
  that point can be under water (see
  [Troubleshooting](troubleshooting.md#new-players-drown-when-they-arrive)).
- **Alone on the server** (from the game code, not tested in a window): the pause menu stops the
  game only on your screen. The world on the server keeps running, including your oxygen, water and
  food. Sleeping in a bed does not make it day.
- **Your character:** the server recognizes you by your Steam account (Steam version) or by your
  player name (GOG version), so use the same name every time in the GOG version.
- **Steam friends and invite codes** keep using Steam; the plugin only changes joins from the
  direct-IP dialog. Joining a friend by invite code with the plugin installed is not tested yet.
- **DLC planets:** the plugin tells the server which DLC planets your game has detected; it unlocks
  nothing in your own game. On the server, a DLC planet is open to everybody once a player who owns
  it has joined, as in regular multiplayer where the host's purchase counts for the session.

## Settings

`BepInEx\config\planetcrafter.directconnect.cfg` (created on the first start):

| Section | Setting | Default | Description |
|---|---|---|---|
| General | `Enabled` | `true` | `false` turns the plugin off: no patches, the game behaves as without it. |
| Diagnostics | `GameLogLevel` | `Exception` | The game's own log filter. `Warning` or `Log` shows why a connection fails (in `BepInEx\LogOutput.log`). |
| Diagnostics | `DeveloperTools` | `false` | For development and tests only. |

## Removing it

Delete `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `changelog.txt` (BepInEx's) and
the `BepInEx` folder from the game folder. Steam's "Verify integrity of game files" does not remove
these files. To keep BepInEx but turn the plugin off, set `Enabled = false`; to get rid of the
"Modded" label, the `BepInEx\plugins` folder must be empty.
