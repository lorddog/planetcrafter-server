namespace PlanetCrafter.DedicatedServer;

/// <summary>
/// Identity of the dedicated server plugin as registered with BepInEx.
/// </summary>
internal static class PluginInfo
{
    /// <summary>Unique BepInEx plugin identifier. Also used as the Harmony instance id.</summary>
    public const string Guid = "planetcrafter.dedicatedserver";

    /// <summary>Human-readable plugin name.</summary>
    public const string Name = "Planet Crafter Dedicated Server";

    /// <summary>Plugin version (keep in sync with the project's Version property).</summary>
    public const string Version = "1.0.0";
}
