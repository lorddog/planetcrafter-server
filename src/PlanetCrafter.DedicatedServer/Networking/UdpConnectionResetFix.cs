using System;
using System.Runtime.InteropServices;
using MonoMod.RuntimeDetour;
using UnityEngine;

namespace PlanetCrafter.DedicatedServer.Networking;

/// <summary>
/// Keeps the server reachable on Windows after a client disappears without disconnecting.
/// </summary>
/// <remarks>
/// <para>
/// <b>Problem.</b> When a client process ends abruptly (crash, kill), the server keeps sending to the
/// client's address until the connection times out (30 s). The client's machine answers with ICMP
/// "port unreachable", which makes receives on the server's UDP socket fail. Unity Transport's
/// <c>UDPNetworkInterface.ReceiveJob</c> does not return the buffer of a failed receive to its pool, so
/// after a short burst of such errors no receive is scheduled any more: the server hears nobody, all
/// connected players time out and new players cannot join, while the socket stays bound and no error is
/// logged. Observed on Windows over loopback with the game's default settings as well; Unity staff
/// confirmed the buffer leak as a Unity Transport bug (forum thread "Unity Transport 6.6.0: UDP host stops
/// receiving after abrupt client disconnect on Windows", September 2026).
/// </para>
/// <para>
/// <b>Fix.</b> Windows can be told not to report ICMP "port unreachable" on a UDP socket
/// (<c>WSAIoctl(SIO_UDP_CONNRESET, FALSE)</c>). Unity Transport does not expose its socket, so this class
/// installs a native detour on <c>ws2_32!WSASocketW</c>, through which Unity's networking layer creates
/// its sockets, and applies the option to every UDP socket right after it is created. Sockets that Unity
/// Transport recreates after errors are covered as well.
/// </para>
/// <para>
/// <b>Equivalent change in the game:</b> update Unity Transport once it releases the buffers of failed
/// receives, or disable <c>SIO_UDP_CONNRESET</c> on the transport socket on Windows. As an operator-side
/// workaround, a firewall that drops incoming ICMP type 3 (destination unreachable) has the same effect.
/// </para>
/// </remarks>
internal static class UdpConnectionResetFix
{
    /// <summary><c>_WSAIOW(IOC_VENDOR, 12)</c>: enable or disable reporting of ICMP port unreachable.</summary>
    private const uint SioUdpConnReset = 0x9800000C;

    private const int SockDgram = 2;

    private static readonly IntPtr InvalidSocket = new IntPtr(-1);

    private static NativeDetour _detour;
    private static WsaSocketW _original;
    private static WsaSocketW _replacement;

    /// <summary>Signature of <c>ws2_32!WSASocketW</c>.</summary>
    [UnmanagedFunctionPointer(CallingConvention.Winapi, SetLastError = true)]
    private delegate IntPtr WsaSocketW(int addressFamily, int type, int protocol, IntPtr protocolInfo, uint group, uint flags);

    /// <summary>Whether the fix applies to the current platform (Windows players, including Wine).</summary>
    public static bool IsSupported => Application.platform == RuntimePlatform.WindowsPlayer;

    /// <summary>
    /// Installs the detour. Must run before the network session starts; safe to call more than once.
    /// </summary>
    public static void Install()
    {
        if (!IsSupported || _detour != null)
        {
            return;
        }

        try
        {
            IntPtr module = LoadLibrary("ws2_32.dll");
            IntPtr target = module == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(module, "WSASocketW");
            if (target == IntPtr.Zero)
            {
                DedicatedServerPlugin.Log.LogWarning("ws2_32!WSASocketW not found; the UDP connection-reset fix is not active.");
                return;
            }

            _replacement = OnSocketCreated;
            _detour = new NativeDetour(target, Marshal.GetFunctionPointerForDelegate(_replacement));
            _original = _detour.GenerateTrampoline<WsaSocketW>();
            DedicatedServerPlugin.Log.LogInfo("UDP connection-reset fix installed (ws2_32!WSASocketW).");
        }
        catch (Exception ex)
        {
            DedicatedServerPlugin.Log.LogWarning($"Could not install the UDP connection-reset fix: {ex.Message}");
            _detour?.Dispose();
            _detour = null;
        }
    }

    /// <summary>
    /// Creates the socket with the original function and disables ICMP error reporting on UDP sockets.
    /// May be called on any thread.
    /// </summary>
    /// <param name="addressFamily">Address family (<c>AF_INET</c>, <c>AF_INET6</c>, ...).</param>
    /// <param name="type">Socket type (<c>SOCK_DGRAM</c> for UDP).</param>
    /// <param name="protocol">Protocol.</param>
    /// <param name="protocolInfo">Optional <c>WSAPROTOCOL_INFOW</c>.</param>
    /// <param name="group">Socket group.</param>
    /// <param name="flags">Socket flags (e.g. <c>WSA_FLAG_REGISTERED_IO</c>).</param>
    /// <returns>The new socket, or <c>INVALID_SOCKET</c>.</returns>
    private static IntPtr OnSocketCreated(int addressFamily, int type, int protocol, IntPtr protocolInfo, uint group, uint flags)
    {
        IntPtr socket = _original(addressFamily, type, protocol, protocolInfo, group, flags);
        if (socket == InvalidSocket || type != SockDgram)
        {
            return socket;
        }

        // This runs on whatever native thread creates a socket: nothing may escape into native code.
        int lastError = Marshal.GetLastWin32Error();
        try
        {
            var disable = new byte[4];
            if (WSAIoctl(socket, SioUdpConnReset, disable, disable.Length, null, 0, out _, IntPtr.Zero, IntPtr.Zero) == 0)
            {
                DedicatedServerPlugin.Log.LogInfo($"Disabled ICMP port-unreachable reporting on a new UDP socket (flags 0x{flags:X}).");
            }
            else
            {
                DedicatedServerPlugin.Log.LogWarning($"WSAIoctl(SIO_UDP_CONNRESET) failed (error {Marshal.GetLastWin32Error()}).");
            }
        }
        catch
        {
            // Ignore: the socket is valid either way, only the fix is missing.
        }

        SetLastError(lastError);
        return socket;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibrary(string fileName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr module, string procName);

    [DllImport("kernel32.dll")]
    private static extern void SetLastError(int errorCode);

    [DllImport("ws2_32.dll", SetLastError = true)]
    private static extern int WSAIoctl(
        IntPtr socket, uint controlCode, byte[] inBuffer, int inBufferSize, byte[] outBuffer, int outBufferSize,
        out int bytesReturned, IntPtr overlapped, IntPtr completionRoutine);
}
