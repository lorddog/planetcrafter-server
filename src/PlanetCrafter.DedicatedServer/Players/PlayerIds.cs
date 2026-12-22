using System.Text;

namespace PlanetCrafter.DedicatedServer.Players;

/// <summary>
/// Stable player identifiers for players who do not have a Steam ID.
/// </summary>
/// <remarks>
/// <para>
/// The game identifies a player by <c>PlayerMainController.id</c>: the SteamID64 in the Steam version,
/// otherwise the Netcode <c>OwnerClientId</c>. The client id is only a connection counter (1, 2, 3, ...),
/// so on a long-running server different players receive the same id, and saving one player replaces
/// the stored state of another (<c>SavedDataHandler.RemovePlayerStateData(id)</c>).
/// </para>
/// <para>
/// For players without a SteamID64, the server therefore derives the id from the player name. The ids
/// have the highest bit set, which keeps them apart from SteamID64 values and from client ids.
/// </para>
/// </remarks>
internal static class PlayerIds
{
    /// <summary>Lowest SteamID64 of an individual account (universe public, account type individual).</summary>
    private const ulong SteamIdIndividualMin = 0x0110000100000000UL;

    /// <summary>Upper bound (exclusive) of individual SteamID64 values.</summary>
    private const ulong SteamIdIndividualMax = 0x0110000200000000UL;

    /// <summary>Marker bit of name-based ids.</summary>
    private const ulong NameBasedFlag = 0x8000000000000000UL;

    /// <summary>
    /// Returns whether the id is a SteamID64 of an individual account.
    /// </summary>
    /// <param name="id">A player id.</param>
    /// <returns><c>true</c> for SteamID64 values.</returns>
    public static bool IsSteamId(ulong id)
    {
        return id >= SteamIdIndividualMin && id < SteamIdIndividualMax;
    }

    /// <summary>
    /// Returns whether the id was created by <see cref="FromName"/>.
    /// </summary>
    /// <param name="id">A player id.</param>
    /// <returns><c>true</c> for name-based ids.</returns>
    public static bool IsNameBased(ulong id)
    {
        return (id & NameBasedFlag) != 0;
    }

    /// <summary>
    /// Derives a stable id from a player name (64-bit FNV-1a over the UTF-8 bytes, case-sensitive,
    /// like the game's own name comparison).
    /// </summary>
    /// <param name="playerName">The player's name.</param>
    /// <returns>An id with the name-based marker bit set.</returns>
    public static ulong FromName(string playerName)
    {
        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;

        ulong hash = offsetBasis;
        foreach (byte value in Encoding.UTF8.GetBytes(playerName ?? string.Empty))
        {
            hash ^= value;
            hash *= prime;
        }

        return hash | NameBasedFlag;
    }
}
