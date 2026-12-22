using EspansoCmdPal.Core.Models;

namespace EspansoCmdPal.Core.Cli;

/// <summary>
/// Typed wrapper over the Espanso command-line interface.
/// </summary>
public interface IEspansoCli
{
    Task<ProcessResult> RunAsync(
        IReadOnlyList<string> arguments,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    Task<ProcessResult> GetPathsAsync(CancellationToken cancellationToken = default);

    Task<ProcessResult> GetConfigPathAsync(CancellationToken cancellationToken = default);

    Task<ProcessResult> GetStatusAsync(CancellationToken cancellationToken = default);

    Task<ProcessResult> RestartAsync(CancellationToken cancellationToken = default);

    Task<ProcessResult> OpenSearchAsync(CancellationToken cancellationToken = default);

    Task<ProcessResult> ListMatchesAsync(CancellationToken cancellationToken = default);

    Task<ProcessResult> ExecuteMatchAsync(
        string trigger,
        IReadOnlyDictionary<string, string>? args = null,
        CancellationToken cancellationToken = default);
}
