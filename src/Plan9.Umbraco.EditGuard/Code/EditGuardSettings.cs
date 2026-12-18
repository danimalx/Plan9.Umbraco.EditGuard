namespace Plan9.Umbraco.EditGuard;

/// <summary>
/// Settings for the edit conflict guard, read from "Plan9:EditGuard" in appsettings.
/// All optional; the defaults need no configuration.
/// </summary>
public sealed class EditGuardSettings
{
    public const string Section = "Plan9:EditGuard";

    /// <summary>Turns the whole guard off (heartbeats still answer, saves are never blocked).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// How long an open page counts as "open" after its last heartbeat. The backoffice pings every 20s,
    /// but browsers slow timers in background tabs to about once a minute, so keep this above 60.
    /// </summary>
    public int PresenceSeconds { get; set; } = 90;

    /// <summary>
    /// Block API users (e.g. an AI assistant over MCP) from saving or publishing while anyone else has the page open.
    /// Off by default: people often keep a page open while an assistant edits it, then preview. With this off,
    /// the assistant's save goes through, the open page shows a red "saved by ... reload" banner, and saving
    /// from the out-of-date copy is blocked, so nothing is overwritten either way.
    /// </summary>
    public bool BlockApiUsers { get; set; }

    /// <summary>
    /// Extra users (email or username) whose saves are blocked while anyone else has the page open.
    /// (API users are covered by BlockApiUsers instead.)
    /// </summary>
    public string[] BlockWhileOthersEditing { get; set; } = [];
}
