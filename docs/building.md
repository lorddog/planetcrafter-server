# Building from source

The plugins compile against the game's own assemblies, which are not part of this repository and
must never be committed (`.gitignore` excludes all `*.dll`). The Docker image builds the server
plugin by itself against the game it downloads; building by hand is only needed for development,
for the Windows setup without a release, and for releases.

## Contents

- [Requirements](#requirements)
- [Build](#build)
- [Project layout](#project-layout)
- [Conventions](#conventions)
- [Testing](#testing)
- [Making a release](#making-a-release)

## Requirements

- [.NET SDK](https://dotnet.microsoft.com/download) 8 or later (the plugins target .NET Standard 2.1).
- A Planet Crafter installation (Steam or GOG) with
  [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) (`BepInEx_win_x64_5.4.23.6.zip`)
  installed. Use a copy that serves as server, not the installation you play with.
- PowerShell 7 for the release script.

## Build

1. Copy `local.props.example` to `local.props` and set `GameDir` to the game copy (with BepInEx
   installed). Optionally set `ClientGameDir` to a game installation with BepInEx for the client
   plugin. With `DeployToGame=true` the build copies the plugins into the `BepInEx\plugins` folders
   of these installations. `local.props` is ignored by git.
2. Build:

   ```sh
   dotnet build -c Release
   ```

   Without `local.props`, pass the game folder on the command line:
   `dotnet build -c Release -p:GameDir="D:\Servers\PlanetCrafter"`.

The outputs are `src/<project>/bin/Release/netstandard2.1/<project>.dll`.

## Project layout

| Path | Content |
|---|---|
| `src/PlanetCrafter.DedicatedServer/` | Server plugin. `DedicatedServerPlugin.cs` is the entry point and describes the lifecycle. |
| `src/PlanetCrafter.DedicatedServer/Patches/` | Harmony patches; each documents why it exists and the equivalent change in the game. |
| `src/PlanetCrafter.DedicatedServer/Session/` | World selection, creation, loading and saving, host player, connection log. |
| `src/PlanetCrafter.DedicatedServer/Dlc/`, `Security/`, `Players/` | DLC rules, server password, player ids. |
| `src/PlanetCrafter.DedicatedServer/Commands/` | Console commands, standard input and command inbox. |
| `src/PlanetCrafter.DedicatedServer/Networking/` | `UdpConnectionResetFix` (native detour). |
| `src/PlanetCrafter.DedicatedServer/Diagnostics/` | Startup reports and the network trace. |
| `src/PlanetCrafter.DirectConnect/` | Client plugin: direct-IP join for the Steam version, DLC report. |
| `src/Shared/` | Code used by both plugins (the connection payload). |
| `build/` | Shared MSBuild files (game references, deployment) and the release script. |
| `build/release/` | Third-party notices for the release packages (not part of the Docker image). |
| `docker/` | Dockerfile and the container's scripts (`entrypoint`, `server`, `console`, `steam-login`). |
| `compose.yaml`, `.env.example` | Docker Compose setup. |
| `docs/` | Documentation. |

## Conventions

- Source code, comments and documentation are in English.
- Code is documented with XML doc comments (the build generates the documentation file).
- Every patch explains **why** it is needed, **how** it works and the **equivalent change in the
  game**, so that the game's developers can read the patches as a change list
  (see [How it works](technical.md#patches-and-their-equivalent-in-the-game)).
- Prefer the game's own API over patches; patch only after the cause is understood.
- Keep `PluginInfo.Version` and the project's `<Version>` in sync.

## Testing

There are no automated tests; the game cannot run in a test runner. Tests run against real game
copies:

- A server copy and a client copy of the game, each with BepInEx (for example
  `PlanetCrafterServer-Instance` and `PlanetCrafterClient-Instance` next to the repository), set in
  `local.props` as `GameDir` and `ClientGameDir`.
- The server runs headless as described in [Windows](windows.md). For tests, give it a temporary
  data folder and another port with `PLANETCRAFTER_SERVER_DATA_DIR` and `PLANETCRAFTER_SERVER_PORT`.
- Clients can run headless too: `"Planet Crafter.exe" -batchmode -nographics -connect 127.0.0.1:7777
  -name Alice -quit-after 60`. `-quit-after` needs `[Diagnostics] DeveloperTools = true` in the
  client copy. A `steam_appid.txt` (containing `1284190`) in the client copy starts it in Steam mode
  with the running Steam client; without it, it runs like the GOG version.
- Several clients can run from the same copy at the same time.
- `-connect` stores the address and the player name in the game's settings (Windows registry,
  `HKCU\Software\MijuGames\Planet Crafter`), which every copy shares with your regular game.

## Making a release

The release offers everything compiled: players and Windows server operators download a zip and
extract it into their game folder, without .NET or any other developer tool.

1. Set the new version in both project files (`<Version>`) and both `PluginInfo.cs`, and add it to
   `CHANGELOG.md`.
2. Commit and tag (`git tag v<version>`). Each DLL records the commit it was built from (product
   version `<version>+<commit>`), so build from the tagged commit.
3. Build and pack:

   ```powershell
   pwsh build/package-release.ps1
   ```

   The script checks that the versions agree, builds in Release mode with local paths mapped away,
   refuses DLLs that still contain the local repository path, warns if the commit is not tagged
   `v<version>` or the working tree has changes, and writes to `artifacts/`:

   | File | For |
   |---|---|
   | `PlanetCrafter.DirectConnect-<version>-with-BepInEx.zip` | Players: BepInEx and the client plugin. |
   | `PlanetCrafter.DedicatedServer-<version>-with-BepInEx.zip` | Windows servers: BepInEx and the server plugin. |
   | `PlanetCrafter.DirectConnect-<version>.zip` | The client plugin alone, for game folders with BepInEx and for updates. |
   | `PlanetCrafter.DedicatedServer-<version>.zip` | The server plugin alone, for game folders with BepInEx and for updates. |
   | `UnityDoorstop-4.6.0-source.zip` | Source code of BepInEx's loader `winhttp.dll` (see below). |
   | `SHA256SUMS.txt` | Checksums of the files above. |

   Every zip is extracted directly into a game folder. A plugin zip holds
   `BepInEx/plugins/<plugin>/<plugin>.dll` and the license. A `-with-BepInEx` zip adds all files of
   the official BepInEx release, unchanged, and `BepInEx/core/THIRD-PARTY-NOTICES.txt`.

4. Test the `-with-BepInEx` zips once in game copies that never had BepInEx: a server, and a client
   that joins it.
5. Push the commit and the tag, and create a GitHub release for the tag with every file listed in
   `SHA256SUMS.txt` plus `SHA256SUMS.txt` itself. Use the version's section of `CHANGELOG.md` as
   release notes, saved for example as `notes.md`:

   ```powershell
   $assets = Get-Content artifacts\SHA256SUMS.txt | ForEach-Object { Join-Path artifacts ($_ -split '  ')[1] }
   gh release create v<version> @assets artifacts\SHA256SUMS.txt --title "<version>" --notes-file notes.md
   gh release view v<version>   # lists the attached files
   ```

**BepInEx in the packages.** The script reads the BepInEx version and the SHA-256 of its zip from
`BEPINEX_VERSION` and `BEPINEX_SHA256` in `docker/Dockerfile`, so the packages and the Docker image
use the same BepInEx. It downloads the zip once into `artifacts/.cache` (or takes
`-BepInExZip <path>`) and checks the hash. BepInEx, HarmonyX, MonoMod and Mono.Cecil are under the
MIT license. BepInEx's loader `winhttp.dll` (UnityDoorstop) is under the LGPL 2.1, which asks for
its source code to be offered where the binary is offered; hence `UnityDoorstop-<version>-source.zip`
in the release. `build/release/THIRD-PARTY-NOTICES.txt` names every component with its license, as
published in the upstream repositories at the versions included. For another BepInEx release,
update the two `ARG`s, the UnityDoorstop values at the top of the script and the notices. The
script refuses notices that do not name the BepInEx and UnityDoorstop versions in use.
