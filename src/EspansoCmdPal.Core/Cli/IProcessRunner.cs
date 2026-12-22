using EspansoCmdPal.Core.Models;

namespace EspansoCmdPal.Core.Cli;

/// <summary>
/// Abstraction over external process execution for testability.
/// </summary>
public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);
}
