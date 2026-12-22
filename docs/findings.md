# Findings for the developers

Observations made while building the server that affect the game itself, with the evidence and a
suggested change. Game version 2.210, Unity 6000.3.27, the game's built-in Unity Transport.

## Contents

- [A crashed client makes a direct-IP host on Windows deaf](#a-crashed-client-makes-a-direct-ip-host-on-windows-deaf)
- [The intro video stops time on a host without graphics](#the-intro-video-stops-time-on-a-host-without-graphics)
- [Unity under Wine (Docker image)](#unity-under-wine-docker-image)
- [A player who never finished joining is announced without a name](#a-player-who-never-finished-joining-is-announced-without-a-name)
- [Other findings](#other-findings)

## A crashed client makes a direct-IP host on Windows deaf

**Observed** (Windows 11; server and clients on the same machine, connected over loopback, with this
project's server plugin loaded):

- Two clients are connected. Client A's process is killed (no disconnect message).
- About 30 seconds later the host times out A **and**, one second later, B, although B is still
  running. So the host stopped receiving anything right after A died.
- A client started after the kill cannot connect: it gets no answer, and the host sees no transport
  event from it, even after A's connection has timed out.
- The host keeps running, its socket stays bound, `NetworkDriver.ReceiveErrorCode` stays 0 and
  nothing is logged.
- A client that quits normally does not cause it.
- It also happens with the game's default listen address (`127.0.0.1`).

Not observed but likely: the same with remote clients whose machine answers with ICMP, and in
regular direct-IP multiplayer of the GOG version on Windows, since both use the same transport.

**Probable cause** (from the decompiled Unity Transport, confirmed by Unity staff for Unity
Transport 6.6.0, see below): the host keeps sending to the dead client until the connection times
out, and the client's machine answers with ICMP "port unreachable" (type 3). In
`UDPNetworkInterface.ReceiveJob.Execute`, a receive that completes with
`Baselib_RegisteredNetwork_CompletionStatus.Failed` is only counted (`num2++; continue;`); its
buffer is neither enqueued nor returned with `PacketsQueue.ReleaseBuffer`. Each such error loses one
receive buffer until none is left to schedule. The socket is not recreated either, because
`GetNetworkAddress` still succeeds.

In the Unity forum thread "Unity Transport 6.6.0: UDP host stops receiving after abrupt client
disconnect on Windows" (September 2026, Unity 6000.6.0f1), a Unity staff member confirmed this as a
bug, confirmed that releasing the buffer before the `continue` is the correct fix, and announced a
fix for the next version of the package. Whether the Unity Transport shipped with Unity 6000.3 will
receive it is unknown.

**Workarounds:**

- This server disables ICMP error reporting on its UDP sockets (`WSAIoctl(SIO_UDP_CONNRESET, FALSE)`)
  by hooking `ws2_32!WSASocketW` (`UdpConnectionResetFix`, setting `IgnoreIcmpPortUnreachable`).
  Tested with the same setup as above: with the fix, B stays connected after A is killed, and a new
  client can join a few seconds after a kill; with `IgnoreIcmpPortUnreachable=false`, the problem
  reappears. The setting is therefore also a one-switch reproduction.
- Unity staff suggested, in the thread: a firewall or edge router that drops incoming ICMP type 3 on
  the host (fixes it), or a much larger `receiveQueueCapacity` (mitigates it).
- In the game: update Unity Transport once the fix is available for the game's Unity version, or
  disable `SIO_UDP_CONNRESET` on the transport socket on Windows.

**Under Wine (Docker image): not reproduced.** Same test with the server and both clients running
under Wine in containers on one Docker bridge network, A's game killed while its container keeps
running, and `IgnoreIcmpPortUnreachable=false`: B stayed connected, A's connection timed out after
30 seconds, and A could join again (WineHQ 11.0 and Debian's Wine 10.0). Whether ICMP replies
actually reached the server's socket in this setup was not captured.

## The intro video stops time on a host without graphics

`IntroVideoPlayer` sets `Time.timeScale = 0` when a host starts a world that has not played its intro
(`hasPlayedIntro` false, i.e. a new world) and sets it back to 1 when the video ends. A host in batch
mode without graphics never finishes the video, so time stays stopped: player gauges, machines,
growth and terraformation do not advance, which players see as gauges that never change. The game
sets `hasPlayedIntro` only when the world is saved. Joining clients are not affected
(`GetSavedDataPlayedIntro` returns true without a save file).

The server creates new worlds with `hasPlayedIntro = true` (`WorldCreator`) and keeps the time scale
at 1 (`SimulationClockGuard`, which also covers imported worlds that were never played). Tested: a
player's water and food dropped at the game's rates (0.13 and 0.06 per second) on a new world; a
world marked as not played was caught by the guard. In the game: skip the intro and the
single-player pause (`UiWindow.CheckTimeScale`) on a dedicated server or in batch mode.

## Unity under Wine (Docker image)

- In batch mode Unity still creates a window and exits with "Failed to create batch mode window"
  when no X display is available; a virtual display (Xvfb) is needed.
- After `Application.Quit` the process does not exit while a thread is blocked reading standard
  input (the server's console reader); it exits at once when standard input is closed. Native
  Windows is not affected. The image therefore starts the game without standard input and sends
  commands through the command inbox.
- A managed watchdog thread cannot work around this: Mono aborts it while Unity shuts down.
- Measured per idle server: 1.3 GB of RAM and about a third of one CPU core under Wine; natively
  on Windows the same server needs about 6 % of one core.

## A player who never finished joining is announced without a name

`PlayerMainController.OnNetworkDespawn` announces on the server every player object that despawns
(`ChatHandler.DispatchServicePlayerLeftMessage(playerName, ...)`). The name is set in
`PlayerReadyServerRpc`, so for a player who disconnects or is removed before that RPC has run, every
other player reads " left the game" without a name. Seen with the server's list of allowed players,
which refuses players before their setup runs; the same happens in the game whenever a join breaks
off before the player has spawned. The server suppresses the message (`BlankLeaveMessagePatch`).
**Suggested fix:** announce only players whose `PlayerReadyServerRpc` has run.

## Other findings

- Request and answer RPCs are paired by order: for example `InventoriesHandler` keeps the callbacks of
  inventory requests in a queue (`_callbackAddOrRemoveQueue`), and each answer completes the oldest
  one. A server that drops a client's request would hand every later answer to the wrong callback,
  which is why the server holds requests of players who have not logged in instead of dropping them
  (see [Allowed players and logging in](technical.md#allowed-players-and-logging-in)).
- `PlayerMainController.PlayerReadyServerRpc` may be called by every client
  (`RpcInvokePermission.Everyone`) on any player object, not only on the caller's own (from the code,
  not tested).
- Saves and `Server.conf` live in `Application.persistentDataPath`, which a server shares with a
  player on the same account; a `-savedir` option would help.
- Players without Steam are identified by their Netcode client id, which is reused; on a long-running
  host one player's save can replace another's (see [Player identity](technical.md#player-identity)).
- A world copied from single player gives the player's character to whoever hosts it.
- The game's mod detection (`ModHelper.GetIsModded`) only checks whether `BepInEx\plugins` contains
  any file. It shows "Modded" in the HUD, marks saves with `"modded": true` and adds the flag to the
  feedback form. According to the code, achievements are not affected (they depend only on the game
  mode settings).
- Unity's `JsonUtility` cannot serialize plugin types (it writes `{}`); mods must use Newtonsoft.Json.
- With BepInEx 5 on Unity 6, Mono prints `cant resolve internal call to
  "UnityEngine.UnityLogWriter::WriteStringToUnityLogImpl"` and "Your mono runtime and class libraries
  are out of sync" at startup. BepInEx probes for an internal Unity function that no longer exists
  and falls back to another one; logging works normally.
