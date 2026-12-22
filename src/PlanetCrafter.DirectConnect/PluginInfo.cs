namespace PlanetCrafter.DirectConnect;

/// <summary>
/// Identity of the client plugin as registered with BepInEx.
/// </summary>
internal static class PluginInfo
{
    /// <summary>Unique BepInEx plugin identifier. Also used as the Harmony instance id.</summary>
    public const string Guid = "planetcrafter.directconnect";

    /// <summary>Human-readable plugin name.</summary>
    public const string Name = "Planet Crafter Direct Connect";

    /// <summary>Plugin version (keep in sync with the project's Version property).</summary>
    public const string Version = "1.0.0";
}
