namespace OrbitDrop.Infrastructure;

/// <summary>
/// The OrbitDrop community (a Discord server run by the developer). The tray's "Join the community" row and the card in
/// Settings › General appear only while there's an invite.
/// </summary>
public static class Community
{
    /// <summary>A never-expiring Discord invite, or null while the server isn't ready.</summary>
    public const string? Invite = "https://discord.gg/gjBBqtfECR";
}
