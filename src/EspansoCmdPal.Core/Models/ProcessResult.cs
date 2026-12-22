namespace EspansoCmdPal.Core.Models;

/// <summary>
/// Captures the exit code and standard streams of a completed process invocation.
/// </summary>
public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Succeeded => ExitCode == 0;
}
