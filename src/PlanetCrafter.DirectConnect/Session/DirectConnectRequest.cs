namespace PlanetCrafter.DirectConnect.Session;

/// <summary>
/// Marks the next client session as a direct-IP join.
/// </summary>
/// <remarks>
/// The game decides which network backend to use when the main scene starts
/// (<c>NetworkBackendProvider.PrepareBackend</c>), long after the player pressed "Join". This flag
/// carries the player's intent across the scene change. It is consumed by the first session that
/// starts afterwards, so a later join through a Steam invite uses the Steam backend again.
/// </remarks>
internal static class DirectConnectRequest
{
    private static bool _pending;

    /// <summary>Marks the next session as a direct-IP join.</summary>
    public static void Set()
    {
        _pending = true;
    }

    /// <summary>
    /// Returns whether a direct-IP join is pending and clears the flag.
    /// </summary>
    /// <returns><c>true</c> if the session that is starting is a direct-IP join.</returns>
    public static bool Consume()
    {
        bool pending = _pending;
        _pending = false;
        return pending;
    }
}
