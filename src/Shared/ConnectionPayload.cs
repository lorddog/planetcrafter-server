using System;
using System.Collections.Generic;
using System.Linq;

namespace PlanetCrafter.Shared;

/// <summary>
/// Format of the connection payload that a client sends when it joins a server.
/// </summary>
/// <remarks>
/// <para>
/// The game sends <c>"&lt;game version&gt;|&lt;session id&gt;"</c> as Netcode connection data
/// (<c>NetworkConfig.ConnectionData</c>), and the host's <c>SessionController.ApprovalCheck</c> reads
/// exactly these two fields. The client plugin appends further fields; hosts without the server plugin
/// ignore them, so a modded client can still join any regular host.
/// </para>
/// <para>
/// Additional fields:
/// </para>
/// <list type="bullet">
/// <item><c>dlc=&lt;planet id&gt;,&lt;planet id&gt;</c>: DLC planets that the client's own game considers
/// purchased (<c>PlanetList.GetIsPlanetPurchased</c>, i.e. Steam or GOG Galaxy on the player's machine).</item>
/// </list>
/// <para>
/// This file is compiled into both the server and the client plugin.
/// </para>
/// </remarks>
internal static class ConnectionPayload
{
    /// <summary>Separator between payload fields, as used by the game.</summary>
    public const char FieldSeparator = '|';

    /// <summary>Prefix of the field that lists the client's purchased DLC planets.</summary>
    public const string DlcFieldPrefix = "dlc=";

    /// <summary>Separator between planet ids inside the DLC field.</summary>
    private const char ListSeparator = ',';

    /// <summary>
    /// Appends the DLC field to a payload. Does nothing if the payload already has one.
    /// </summary>
    /// <param name="payload">The game's payload.</param>
    /// <param name="planetIds">Ids of the DLC planets the client owns.</param>
    /// <returns>The extended payload.</returns>
    public static string AppendDlc(string payload, IEnumerable<string> planetIds)
    {
        if (payload.Split(FieldSeparator).Any(field => field.StartsWith(DlcFieldPrefix, StringComparison.Ordinal)))
        {
            return payload;
        }

        return payload + FieldSeparator + DlcFieldPrefix + string.Join(ListSeparator.ToString(), planetIds);
    }

    /// <summary>
    /// Reads the DLC field of a payload.
    /// </summary>
    /// <param name="payload">The payload as received by the server.</param>
    /// <returns>The reported planet ids; empty if the client did not send the field (e.g. an unmodded client).</returns>
    public static IReadOnlyCollection<string> ReadDlc(string payload)
    {
        string field = (payload ?? string.Empty)
            .Split(FieldSeparator)
            .FirstOrDefault(part => part.StartsWith(DlcFieldPrefix, StringComparison.Ordinal));

        if (field == null)
        {
            return Array.Empty<string>();
        }

        return field.Substring(DlcFieldPrefix.Length)
            .Split(new[] { ListSeparator }, StringSplitOptions.RemoveEmptyEntries)
            .Select(id => id.Trim())
            .Where(id => id.Length > 0)
            .ToArray();
    }
}
