namespace EspansoCmdPal.Core.Models;

/// <summary>
/// Indicates how Espanso directory paths were resolved.
/// </summary>
public enum EspansoPathSource
{
    Cli,
    ScoopFallback,
    AppDataFallback,
    UserProfileFallback
}

/// <summary>
/// Resolved Espanso directory layout.
/// </summary>
public sealed record EspansoPaths(
    string ConfigDirectory,
    string? PackagesDirectory,
    string? RuntimeDirectory,
    EspansoPathSource Source)
{
    public string MatchDirectory => Path.Combine(ConfigDirectory, "match");

    public string BaseMatchFile => Path.Combine(MatchDirectory, "base.yml");

    public string DefaultConfigFile => Path.Combine(ConfigDirectory, "config", "default.yml");

    /// <summary>
    /// Candidate match directories inspected during resolution, in priority order.
    /// </summary>
    public IReadOnlyList<string> CheckedMatchDirectories { get; init; } = [];

    /// <summary>
    /// Diagnostic message explaining why <c>espanso path</c> discovery fell back, or <c>null</c> when CLI resolution succeeded.
    /// </summary>
    public string? CliDiagnostic { get; init; }
}
