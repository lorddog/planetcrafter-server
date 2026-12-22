# Running the server on Windows

The server can run natively on Windows from a copy of the game folder (Steam or GOG). It needs no
Steam client and uses about 6 % of one CPU core when idle. For Linux, or to let the game be
downloaded and updated automatically, use [Docker](docker.md) instead.

## Contents

- [Requirements](#requirements)
- [Set up the server copy](#set-up-the-server-copy)
- [First start and settings](#first-start-and-settings)
- [Starting and stopping](#starting-and-stopping)
- [Open the port](#open-the-port)
- [Updates](#updates)

## Requirements

- Windows 10 or 11, 64-bit.
- The Planet Crafter (Steam or GOG). Tested with game version 2.210.
- `PlanetCrafter.DedicatedServer-<version>-with-BepInEx.zip` from the
  [releases](https://github.com/lorddog/planetcrafter-server/releases/latest): BepInEx 5.4.23.6 and the compiled
  server plugin. Nothing needs to be built or installed besides it. To build the plugin yourself
  instead, see [Building](building.md).

## Set up the server copy

Use a **separate copy** of the game folder as server, not the installation you play with:

1. Copy the whole game folder, for example to `C:\Servers\PlanetCrafter`. The Steam installation is
   usually `C:\Program Files (x86)\Steam\steamapps\common\The Planet Crafter`.
2. Extract `PlanetCrafter.DedicatedServer-<version>-with-BepInEx.zip` into the copy, so that
   `winhttp.dll`, `doorstop_config.ini` and the `BepInEx` folder sit next to `Planet Crafter.exe`.
   The plugin ends up in
   `BepInEx\plugins\PlanetCrafter.DedicatedServer\PlanetCrafter.DedicatedServer.dll`.

If the copy has BepInEx 5 already, `PlanetCrafter.DedicatedServer-<version>.zip` holds only the
plugin folder. Tested with a fresh copy of the game files: extract the `-with-BepInEx` zip, start
as below, and the server is ready on the first start.

A copy keeps your own game, saves and settings apart from the server: the server writes its worlds
into its own data folder (`ServerData` inside the copy) and never touches the game's save folder.

## First start and settings

Open PowerShell in the copy and start the server:

```powershell
cd C:\Servers\PlanetCrafter
Start-Process ".\Planet Crafter.exe" -ArgumentList "-batchmode -nographics -logFile player.log"
```

`-batchmode -nographics` runs the game without a window or graphics card; the server runs in the
background. Follow its log (`Ctrl+C` ends the display, not the server):

```powershell
Get-Content .\BepInEx\LogOutput.log -Wait -Tail 30
```

On the first start BepInEx creates its folders and the server creates its configuration and a new
world on Prime. The line `Server '<name>' is ready` marks a running server. Unity's own log goes to
`player.log`.

Stop it (see [Starting and stopping](#starting-and-stopping) for `Send-ServerCommand`), then edit
`BepInEx\config\planetcrafter.dedicatedserver.cfg`, for example:

```ini
[Server]
ServerName = My Planet Crafter Server

[World]
Planet = Humble
GameMode = Standard

[Dlc]
EnabledPlanets = Humble, Toxicity, Magnetaris

[Security]
Password = choose-a-password
```

All settings: [Configuration](configuration.md). To host an existing world, see
[Worlds](operations.md#worlds).

## Starting and stopping

The game is a Windows program without a console, so a terminal cannot type into it. Commands go
through the server's [command inbox](operations.md#console-commands): text files in
`ServerData\Commands`. This PowerShell function writes one (adjust the path to your copy):

```powershell
function Send-ServerCommand([string]$Command) {
    $file = Join-Path "C:\Servers\PlanetCrafter\ServerData\Commands" ([guid]::NewGuid().ToString())
    Set-Content -Path "$file.tmp" -Value $Command
    Rename-Item "$file.tmp" "$file.cmd"
}
```

| Task | Command |
|---|---|
| Start | `Start-Process ".\Planet Crafter.exe" -ArgumentList "-batchmode -nographics -logFile player.log"` (in the copy) |
| Follow the log | `Get-Content .\BepInEx\LogOutput.log -Wait -Tail 30` |
| Status, players, save | `Send-ServerCommand status`, `Send-ServerCommand players`, `Send-ServerCommand save` |
| Stop (saves the world) | `Send-ServerCommand stop` |

The answers appear in the log. The inbox folder exists once the server has started. Killing the
process ends the server **without saving** (the last automatic save is at most
`AutoSaveIntervalMinutes` old).

Tested on Windows 11 exactly as shown: start, ready line in the log, `status` and `stop` through
`Send-ServerCommand`, world saved on stop, exit code 0.

Running the server as a Windows service or scheduled task is not covered by this project. A program
that starts the server with redirected standard input can also send commands that way.

## Open the port

Allow UDP port 7777 (or your `Port`) in the Windows firewall, for example in an administrator
PowerShell:

```powershell
New-NetFirewallRule -DisplayName "Planet Crafter Server" -Direction Inbound -Protocol UDP -LocalPort 7777 -Action Allow
```

If the server runs at home, forward UDP 7777 in the router to this machine. Players join with
`<address of this machine>:7777` (see [Joining as a player](players.md)).

## Updates

- **Game update:** a copied game folder is not updated by Steam or GOG. Copy the updated game files
  over the server copy (keep `BepInEx`, `winhttp.dll`, `doorstop_config.ini` and `ServerData`), so
  that the server has the same version as the players.
- **New version of this project:** stop the server, extract the new
  `PlanetCrafter.DedicatedServer-<version>.zip` (the plugin only; it leaves BepInEx and its
  settings alone) over the old one, start the server.
