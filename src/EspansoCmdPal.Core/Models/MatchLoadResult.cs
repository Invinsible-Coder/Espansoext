namespace EspansoCmdPal.Core.Models;

/// <summary>
/// Diagnostic entry for a match file that was skipped or failed to load.
/// </summary>
public sealed record MatchFileDiagnostic(
    string FilePath,
    string Reason,
    bool IsError);

/// <summary>
/// Result of scanning an Espanso match directory, pairing loaded files with per-file diagnostics.
/// </summary>
public sealed record MatchLoadResult(
    IReadOnlyDictionary<string, EspansoMatchFile> Files,
    IReadOnlyList<MatchFileDiagnostic> Diagnostics);
