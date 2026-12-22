# How it works

This page explains the design of the server and the client plugin, and lists every change to the
game's behavior together with the change in the game's own source that would replace it. The
analysis refers to game version 2.210 (Unity 6000.3, Netcode for GameObjects, Unity Transport).

For observations that are worth reporting to the game's developers, see
[Findings for the developers](findings.md).

## Contents

- [Overview](#overview)
- [The hidden host player](#the-hidden-host-player)
- [Joining from the Steam version](#joining-from-the-steam-version)
- [Player identity](#player-identity)
- [DLC planets](#dlc-planets)
- [Server password](#server-password)
- [Allowed players and logging in](#allowed-players-and-logging-in)
- [Automatic pause](#automatic-pause)
- [World selection and creation](#world-selection-and-creation)
- [Patches and their equivalent in the game](#patches-and-their-equivalent-in-the-game)
- [The Docker image](#the-docker-image)

## Overview

The server is the regular game started in Unity batch mode (`-batchmode -nographics`) with the
`PlanetCrafter.DedicatedServer` plugin. The plugin:

1. Redirects the save directory to a dedicated data directory, so the server never touches the
   saves of a player on the same machine.
2. Writes the game's own `Server.conf` (port, host player name) from the server settings.
3. Chooses the world by the configured planet and game mode, and creates it, as "New game" in the
   main menu would, if there is none yet.
4. Loads the world from the main menu as **direct-IP host**, using the game's built-in
   `UnityTransportNetworkBackend` (the "play offline" path). Steam, GOG Galaxy, PlayFab and PSN
   are not needed for networking.
5. Makes the transport listen on a configurable address instead of `127.0.0.1`.
6. Keeps the hidden host player alive (pauses its gauges) and out of the players' sight, saves the
   world periodically with rotating backups, and saves on shutdown. The game's own auto-save keeps
   running as well and writes its hidden `Backup.json` into the data directory; the server never
   loads that file as world.
7. Gives every player a stable identity and keeps the hidden host away from players' characters.
8. Applies the [DLC rules](#dlc-planets).
9. Keeps the server reachable on Windows when a player's game crashes (see
   [Findings](findings.md#a-crashed-client-makes-a-direct-ip-host-on-windows-deaf)).
10. Accepts operator commands on standard input and as files in its command inbox.

The `PlanetCrafter.DirectConnect` plugin on the players' side lets the Steam version join by IP
address and reports the player's DLC planets to the server. Nothing of the game itself is changed on
disk; BepInEx loads both plugins through `winhttp.dll` next to the game's exe.

## The hidden host player

Many game systems use `PlayersManager.GetActivePlayerController()` and expect a local player on the
host. Version 1 therefore keeps the game's `StartHost` path and parks a host player (named after the
server, `Server` by default) in the world. A true server-only mode (`NetworkManager.StartServer`) is
planned once the places that require a local player are known from real logs.

The host player would run out of oxygen, water and food, die and respawn forever. The server pauses
its gauges with the game's own `PlayerGaugesHandler.SetPauseConsumption`, which is also used during
interplanetary travel, and re-applies it when travel resets it (`HostPlayerGuard`).

The host player stands at the starting point, where the game places every new player
(`PlayerMainController.PlayerReadyServerRpc` uses the host player's respawn point or position). The
server therefore does not move it but hides it from all players (`HideHostPlayer`,
`HostPlayerVisibilityPatch`): nobody sees it, bumps into it or has a map marker for it. The game
already hides players from each other through Netcode visibility when they are far apart
(`PlayersManager.Update`, `_playerNetworkHideDistance`); the server makes that permanent for the
host player with the object's `CheckObjectVisibility`. A player's game therefore behaves as it does
far away from the host. A player who is alone on the server (the game counts the players it knows):

- stops the game on their own screen with the pause menu, while the world on the server keeps
  running and their oxygen, water and food keep going down (`UiWindow.CheckTimeScale`);
- can lie down in a bed, but it does not become day: the client may not change the server's
  day-night value and Netcode only logs an error on the player's machine (`ActionSleep`,
  `EnvironmentDayNightCycle.ResetToFullDay`).

Tested with two clients that stood at the starting point for over a minute: neither received the
host player or its map marker, they saw each other, both had the starter items, and the server
logged no Netcode warnings. With `HideHostPlayer = false`, the host player stood 0.1 m from a
joining player. The pause menu and the bed are read from the code, not tested in a game window.

## Joining from the Steam version

Without the client plugin a player has to choose: started through Steam, the game detects the
DLCs but offers no direct-IP join; started from the exe without Steam, it offers the direct-IP join
but detects no DLC. The cause, from the game code (2.210):

| Question | Answer in the code |
|---|---|
| What hides the direct-IP join? | `Intro.Start`: `multiplayerButton.SetActive(!SteamManager.Initialized)`. The button `Canvases/CanvasBase/Buttons/ButtonMultiplayer` (`Intro.ShowMultiplayerMenu`) opens the direct-IP dialog `Canvases/NetworkJoin` (`MultiplayerMenu`). With Steam it is hidden; `multiplayerJoindCodeMenu` is shown instead. |
| Which "Join" does the Steam version show? | `MultiplayerJoinCodeMenu.Join` next to the save list: it joins with a Steam invite code (`ParseConnectionString`, `onlineGame = true`), not by IP address. |
| How does the direct-IP join work? | `MultiplayerMenu.Join` stores player name and address in `SavedDataHandler` (`localPlayerName`, `serverJoinAddress`, `sessionId = 0`) and starts the main scene; `UnityTransportNetworkBackend.StartClientAsync` connects to `serverJoinAddress` (port after `:`, default 7777). Steamworks is not involved. |
| What else would stop it with Steam? | `NetworkBackendProvider.PrepareBackend(onlineGame)` returns the platform backend for online sessions; `GetPlatformBackend` picks `SteamNetworkBackend` when `SteamManager.Initialized` and `GamePlatform.IsSteam`. That backend connects to a Steam ID (`hostId`), not to the address. So showing the button alone is not enough. |
| Why are DLCs missing without Steam? | `PlanetList.GetIsPlanetPurchased` asks `SteamApps.BIsDlcInstalled` only if `SteamManager.Initialized`, otherwise GOG Galaxy (`IsDlcInstalled`); a Steam copy started from the exe has neither. |

For the join, the `PlanetCrafter.DirectConnect` plugin therefore changes two things:
`MultiplayerButtonPatch` shows the button again after `Intro.Start`, and `MultiplayerMenuJoinPatch` +
`DirectIpBackendPatch` let `PrepareBackend` return `UnityTransportNetworkBackend` for the one session
started from that dialog. In addition, `DlcReportPatch` tells a dedicated server which DLC planets the
player's game has detected (see [DLC planets](#dlc-planets)).

Steamworks stays initialized and the DLC check is not touched, so the DLCs stay available; Steam
invites and invite codes still use the Steam backend. `[General] Enabled = false` turns all of it off.

In the Steam version the game always uses the Steam persona name as player name; the name field of
the dialog and the `-name` option only apply to the GOG version.

Tested on Windows 11 with game 2.210, the client started headless with `-connect` (which goes through
`MultiplayerMenu.Join`), against the dedicated server:

| Start variant | Expected and observed |
|---|---|
| Steam running, game started with Steam (`SteamManager.Initialized`) | Multiplayer button shown, DLCs detected (Humble, Toxicity, Magnetaris), join through `UnityTransportNetworkBackend`, server sees the Steam persona name and the DLCs. |
| Without Steam (GOG mode) | Join works as without the plugin; no DLCs detected; on an unconfirmed DLC world the server rejects the player. |
| Plugin disabled (`Enabled = false`) | Plugin logs that it is disabled and applies no patch. |

Since then, the project owner has played on the Docker server from the regular Steam game in a
window, joining through the Multiplayer button. Still to check by hand: travelling to a DLC planet,
and joining a Steam friend by invite code with the plugin installed.

## Player identity

The game identifies players by SteamID64 in the Steam version and by the connection's client id
otherwise. Client ids are reused (1, 2, 3, ...), so on a long-running server one player's save
would replace another's. The server gives players without a SteamID64 a stable id derived from
their name, and finds Steam players' characters by SteamID64 even after a persona name change
(`PlayerIdentityPatch`).

When a world from single player is copied to the server, the player's character is marked as
host. The game would hand it to the hidden host; the server prevents that, so the player keeps
their character when they join.

## DLC planets

In regular multiplayer the host's purchase unlocks a DLC planet for the whole session, and all
players always share one planet. A dedicated server has no Steam or GOG account, so the game on
the server considers every DLC planet unpurchased. The server therefore uses these rules:

1. The operator lists the DLC planets the server offers in `[Dlc] EnabledPlanets`
   (`Humble`, `Toxicity`, `Magnetaris`).
2. A listed planet is **confirmed** once a player whose own game considers the DLC purchased has
   joined. The client plugin reports this from the game's own purchase check (Steam or GOG Galaxy
   on the player's machine). Confirmations are stored in `State/dlc-confirmations.json` in the data
   directory and survive restarts.
3. Confirmed planets are open to all players, like a host's purchase today. The world's own
   planet can always be loaded, even before it is confirmed.
4. While the world is on a listed planet that is not confirmed yet, only players who own the DLC
   can join; the first of them confirms it.

Tested: confirmation by a Steam player who owns all DLCs, persistence across restarts, DLC planets
in the session's travel list, and a new world on Humble: a GOG player without the DLC was rejected,
a Steam player who owns it joined and confirmed it, after which the GOG player could join. Not
tested yet: travelling to a DLC planet in the game.

**Limits:** ownership is self-reported by the client plugin and the confirmation file can be
edited; the server cannot verify purchases. In the game this would be replaced by a
platform-verified entitlement, for example a Steam auth ticket checked with `UserHasLicenseForApp`.

## Server password

With `[Security] Password` set, every player who joins is asked in the chat to type the password.
The server repeats the request every 10 seconds and removes the player after `PasswordTimeoutSeconds`
(default 30) or `PasswordAttempts` wrong passwords (default 3). Every chat message of a player who has
not logged in yet counts as an attempt and reaches nobody, not even the sender's own chat; the
password never appears in the chat or the log. Each join needs the password again. With a password,
only a logged-in player can confirm a DLC planet.

Requests, confirmations and warnings go through the game's chat to all players (the game's chat RPC
has no single recipient), so they name the player they are meant for. The texts are settings with
the placeholders `{player}`, `{seconds}` and `{attempts}`; `compose.yaml` shows German examples.
Replies are sent one frame later: a client RPC sent from inside the executing chat RPC of the same
object would only run on the server itself.

**Limit:** until they have logged in, players are in the world for at most the configured time. They
can walk around and look, but they cannot change the world (see
[Allowed players and logging in](#allowed-players-and-logging-in)). In the game, a password field in
the direct-IP dialog checked during connection approval would keep them out entirely. Players need
no plugin for the password: the chat is part of the game.

Tested with four clients: right password, wrong then right, no password (removed after 30 s), three
wrong passwords (removed). No client received any typed password; all received the server's replies.

## Allowed players and logging in

A player is let into the world (*admitted*, `AdmissionGate`) once

1. their game has reported the player name within 120 seconds of connecting
   (`PlayerMainController.PlayerReadyServerRpc`, sent when the world has loaded on the player's
   machine), and the name is in `[Security] AllowedPlayers`, if that list is set, and
2. they have typed the password, if there is one.

A client that reports no name in time, or an empty one, is removed: the game's own clients always
send a name (without one, the direct-IP backend uses `Convict-<number>`), and without a name the
password prompt could not start. The 120 seconds keep running until the prompt has started, which
has its own time limit.

**Allowed players.** The name check runs in a prefix of `PlayerReadyServerRpc` before any other patch
(`PlayerAdmissionPatch`). For a name that is not listed, the server skips the game's player setup, so
no character, inventory or stored state is created, and removes the player in the next frame. Names
are compared exactly, like the game compares player names; spaces around the names are ignored. The
name is what the client reports: the Steam persona name in the Steam version, `-name` or the name
field in the GOG version. Anybody can choose any name, so the list keeps out strangers who do not
know the names, but it does not identify anybody: without a password, a player who uses a listed name
gets in, and in the GOG version gets that player's character, because the game matches characters of
players without Steam by name. A Steam player who changes their persona name needs the new name on
the list. In the game, the server would check a platform account it can verify (for example a Steam
auth ticket) during connection approval.

**Until a player is admitted, the world stays as it is.** Everything a player does to the world
reaches the server as an RPC to one of the game's network behaviours (`InventoriesHandler`,
`WorldObjectsHandler`, `ConstructibleProxy`, more than a hundred RPC methods). Netcode keeps the
receive handler of every RPC in `NetworkBehaviour.__rpc_func_table`; a postfix on `__registerRpc`
replaces the handler of every RPC that clients may call with a wrapper (`HeldRequestsPatch`). For a
player who has not been admitted, the wrapper copies the RPC's payload instead of running it. Once the
player is admitted, the server carries out the held requests in their original order (and holds later
ones until it has done so, so that nothing overtakes them); when the player is removed, they are
discarded.

The requests are held rather than dropped because the game pairs each answer with the oldest open
request: `InventoriesHandler` keeps the callbacks of inventory requests in a queue
(`_callbackAddOrRemoveQueue`) and the server answers each request in order. After a dropped request,
every later answer would reach the wrong callback for the rest of the session.

Not held:

- RPCs that change nothing but the player's own character, on their own player object: the join
  (`PlayerMainController`), the gauges (`PlayerGaugesHandler`: oxygen, water, food, health) and the
  animation state nearby players see (`PlayerShareState`: jumping, mining, building). Other RPCs on
  the player object are held; `PlayerStatus.HandleDyingConsequencesServerRpc`, for example, drops the
  character's items into the world and can close a portal.
- The chat, which carries the password (`ChatPasswordPatch`). Chat messages of a player whose name
  has not arrived yet are dropped.
- Movement: the game moves every character on its owner's machine (`ClientNetworkTransform`), so the
  server cannot stop a player from walking around.

Loading the world alone sends one request per object of the planet's scene
(`WorldObjectsHandler.IsWorldObjectFromSceneActiveServerRpc`, about 1,400 on a new Prime world) and
the requests for the player's own inventories (`InventoriesHandler.GetOrCreateNewInventoryServerRpc`).
These are held as well. So until they have logged in, players' own backpack is not loaded yet (seen in
the tests), and according to the game code they see the planet's scene objects as they were at the
start, including resources others have already collected. Both catch up at login. A player who sends
more than 100,000 requests or 4 MiB before logging in is removed. With `[Logging] NetworkTrace`, every
held request is logged.

When the server removes a player whose name never arrived or was refused, the game would announce
" left the game" without a name to everybody (`PlayerMainController.OnNetworkDespawn`); the server
suppresses that message (`BlankLeaveMessagePatch`, see
[Findings](findings.md#a-player-who-never-finished-joining-is-announced-without-a-name)).

**Limit:** a player removed for the password (not for the list) has already been through the game's
player setup, so a character the game created for them at this join stays in the world's save, with
the starting items, like any other player who has left. What they tried to do before logging in is
not in it.

Tested on Windows with GOG-mode clients, password and list set: a listed player dropped an item and
asked for their inventory before typing the password; both were held and carried out at login, and
after login adding and destroying items gave the same backpack on the client and in the save, with a
new and with an existing character. A listed player who never typed the password was removed after
30 s; the item they dropped is not in the save. A player not on the list was refused at once and has
no character in the save. A modified client that never reports its name was removed after 120 s; the
password it typed into the chat reached nobody. With the list only, a listed player was admitted at
once and nothing was held; without password and list, nothing was held. On a copy of a played world
(about 11,900 objects), each joining client sent about 1,300 requests (4.5 KiB) before logging in,
all of them carried out at login; right password, wrong then right, no password, three wrong
passwords and an empty name all behaved as described, no typed password reached another player, and
the client logs show no exceptions. In the Docker image, a run with password and list on a new world
gave the same results: the item dropped before logging in was in the save, the unlisted player was
refused.

## Automatic pause

In regular multiplayer the world only runs while its host plays. A dedicated server runs all the
time, so without players machines keep producing, plants keep growing and the planet keeps
terraforming. With `[World] AutoPause` the world only moves on while somebody plays (`AutoPause`).

While only the hidden host is connected, the server sets `Time.timeScale` to 0, the means the game
uses for its own pause (`UiWindow.CheckTimeScale` stops time while the host of a session is alone and
a window is open). Everything that runs on game time stops: machines, growth, terraformation, day and
night, weather, gauges. Netcode runs on real time (`NetworkTimeSystem` advances with
`RealTimeProvider.UnscaledDeltaTime`), and so do the server's own tasks (saves, password time limits,
commands), so players can still connect. `SimulationClockGuard`, which otherwise puts a stopped time
scale back to 1, keeps it at 0 while the world is paused on purpose.

- The world pauses right after startup if nobody is connected, and when the last player has left.
- It continues in the frame a player connects, before their game has loaded the world. A player who
  has not typed the password yet counts too, so that their join works; a stranger who never logs in
  lets the world run until they are removed.
- When the world pauses after players were connected, it is saved once. Automatic saves wait while it
  is paused, so the backups do not fill up with identical copies; the interval starts again when the
  world continues.
- `status` shows the state (`Pause: paused since ...`).
- The save waits one second of real time after the pause has begun: the game still finishes the
  simulation steps that were due in that frame, and the saved world should be exactly the paused one.

Tested on Windows with a copy of a played world whose machines keep raising the terraformation
values: during three pauses (60, 45 and 30 seconds) the values in the saves did not change, and no
automatic save ran; while a player was connected they grew and automatic saves ran. A player joining
the paused world logged in normally; a stranger without the password woke it up until they were
removed, then it paused again. Stopping the server while paused saved and exited normally. In the
Docker image the world paused at startup, continued when a player connected and paused with a save
when they left.

## World selection and creation

The server reads the starting planet and the game mode of every world in the data directory from
the save file itself (`JsonableGameState.planetId` and `mode` in the file's game state section),
without loading the world. A missing `planetId` means Prime. It then loads the most recently saved
world that matches `[World] Planet` and `GameMode` (`WorldAutoLoader`, `WorldFiles`), or the world
named by `WorldName`.

New worlds are created like "New game" in the main menu (`WorldCreator`): the game mode preset from
the main menu (`GameSettingsUi.GetAllAvailableGameSettings()`), the starting planet from the game's
planet list (`PlanetData.startingPlanet`), a random seed, then `JSONExport.CreateNewSaveFile`. The
world is created with `hasPlayedIntro = true`; see
[Findings](findings.md#the-intro-video-stops-time-on-a-host-without-graphics) for why.

Loading uses the same steps as choosing a save and "Play offline" in the main menu
(`SavedDataHandler.SetSaveFileName`, `onlineGame = false`, `SceneLoader.LoadScene`).

## Patches and their equivalent in the game

Every patch documents in its source the equivalent change in the game, so the patches double as a
change list.

Server plugin:

| Patch | Purpose | Equivalent change in the game |
|---|---|---|
| `SaveDirectoryPatch` | Use the server data directory instead of `Application.persistentDataPath` | `-savedir <path>` command line argument for `CustomStandaloneSaveSystemService` |
| `ListenAddressPatch` | Listen on `0.0.0.0` (configurable) instead of loopback | `listenAddress` field in `Server.conf`, applied in `StartHostAsync` |
| `GameLogLevelPatch` | Show the game's warnings and errors in the server log | `-loglevel <level>` instead of the fixed `LogType.Exception` filter |
| `PlayerIdentityPatch` | Stable player ids; the hidden host does not take over characters | Platform-independent account ids; match stored players by id, then name |
| `HostPlayerVisibilityPatch` | Hide the host player's character from players | Server-only mode without a player object; until then the same visibility check on the dedicated host's player object |
| `DlcPurchasePatch`, `DlcWorldPlanetPatch`, `DlcJoinApprovalPatch` | DLC rules (see above) | Entitlements of the server owner or verified entitlements of players |
| `ChatPasswordPatch` | Keep password attempts of players who have not logged in out of the chat | Password in the connection payload, checked in `ApprovalCheck` |
| `PlayerAdmissionPatch` | Refuse players whose name is not on the list of allowed players | Check a verified platform account in `ApprovalCheck` |
| `HeldRequestsPatch` | Hold back the requests of players who have not logged in yet | None needed once password and player are checked in `ApprovalCheck` |
| `BlankLeaveMessagePatch` | No " left the game" message without a name for players who never finished joining | Announce only players whose `PlayerReadyServerRpc` has run |
| `UdpConnectionResetFix` (native detour, not Harmony) | Disable ICMP "port unreachable" reporting on UDP sockets on Windows | Fix in Unity Transport, or `SIO_UDP_CONNRESET` on the transport socket (see [Findings](findings.md#a-crashed-client-makes-a-direct-ip-host-on-windows-deaf)) |

Client plugin:

| Patch | Purpose | Equivalent change in the game |
|---|---|---|
| `MultiplayerButtonPatch` | Show the direct-IP button in the Steam version | `multiplayerButton.SetActive(true)` on PC |
| `MultiplayerMenuJoinPatch`, `DirectIpBackendPatch` | Use `UnityTransportNetworkBackend` for direct-IP joins | Let `PrepareBackend` pick the direct-IP backend for direct-IP joins |
| `DlcReportPatch` | Report the player's purchased DLC planets in the connection payload | Platform-verified entitlement during connection approval |
| `GameLogLevelPatch` | Optionally show the game's warnings and errors (`[Diagnostics] GameLogLevel`) | `-loglevel <level>` |

Behavior that needs no patch uses the game's API: `SavedDataHandler.SaveWorldData`,
`PlayerGaugesHandler.SetPauseConsumption`, `SceneLoader.LoadScene`, `JSONExport.CreateNewSaveFile`
with the main menu's game mode presets (`WorldCreator`), `Server.conf`.

## The Docker image

- Debian 13 with Debian's 64-bit Wine (10.0), Xvfb, SteamCMD, the .NET SDK (to build the plugin)
  and BepInEx 5.4.23.6 (checksum verified). The game, its files and the Steam login are never part
  of the image.
- On start, the container downloads or updates the game with SteamCMD, installs BepInEx into the game
  copy, builds the server plugin from the sources in the image against that game, and starts the game
  under Wine.
- Unity needs a window even in batch mode under Wine ("Failed to create batch mode window"
  without one), hence the virtual display.
- The game gets no standard input: under Wine, a thread blocked reading standard input keeps the
  process from exiting after `Application.Quit`. Commands use the command inbox instead; the
  container forwards `docker stop` as a `stop` command.
- The plugin is rebuilt whenever its sources, the game or BepInEx changed.
- Exit code 2 of the server means that the settings prevent the start (for example an unknown
  planet). The container then waits instead of restarting, so that Docker does not restart it in a
  loop.
