using EspansoCmdPal.Core.Models;

namespace EspansoCmdPal.Core.Cli;

/// <summary>
/// Invokes Espanso CLI subcommands via <see cref="IProcessRunner"/> without shell injection.
/// Supports Windows <c>.cmd</c>/<c>.bat</c> shims (such as Scoop installs) by wrapping them
/// via <c>cmd.exe /d /c</c> after validating arguments for control characters.
/// </summary>
public sealed class EspansoCli : IEspansoCli
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly IProcessRunner _processRunner;
    private readonly string _executablePath;
    private readonly TimeSpan _defaultTimeout;
    private readonly Func<string, string?> _getEnvironmentVariable;
    private readonly Func<string, bool> _fileExists;
    private readonly bool _isWindows;

    public EspansoCli(
        IProcessRunner? processRunner = null,
        string executablePath = "espanso",
        TimeSpan? defaultTimeout = null,
        Func<string, string?>? getEnvironmentVariable = null,
        Func<string, bool>? fileExists = null,
        bool? isWindows = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

        if (defaultTimeout is { } t && t <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(defaultTimeout), "Default timeout must be positive.");
        }

        _processRunner = processRunner ?? new ProcessRunner();
        _executablePath = executablePath;
        _defaultTimeout = defaultTimeout ?? DefaultTimeout;
        _getEnvironmentVariable = getEnvironmentVariable ?? DefaultGetEnvironmentVariable;
        _fileExists = fileExists ?? File.Exists;
        _isWindows = isWindows ?? OperatingSystem.IsWindows();
    }

    public Task<ProcessResult> RunAsync(
        IReadOnlyList<string> arguments,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        foreach (var arg in arguments)
        {
            if (arg is null)
            {
                throw new ArgumentException("CLI arguments cannot contain null entries.", nameof(arguments));
            }

            ValidateNoControlCharacters(arg, nameof(arguments));
        }

        var (fileName, resolvedArgs) = ResolveInvocation(arguments);
        return _processRunner.RunAsync(fileName, resolvedArgs, timeout ?? _defaultTimeout, cancellationToken);
    }

    public Task<ProcessResult> GetPathsAsync(CancellationToken cancellationToken = default) =>
        RunAsync(["path"], cancellationToken: cancellationToken);

    public Task<ProcessResult> GetConfigPathAsync(CancellationToken cancellationToken = default) =>
        RunAsync(["path", "config"], cancellationToken: cancellationToken);

    public Task<ProcessResult> GetStatusAsync(CancellationToken cancellationToken = default) =>
        RunAsync(["status"], cancellationToken: cancellationToken);

    public Task<ProcessResult> RestartAsync(CancellationToken cancellationToken = default) =>
        RunAsync(["restart"], cancellationToken: cancellationToken);

    public Task<ProcessResult> OpenSearchAsync(CancellationToken cancellationToken = default) =>
        RunAsync(["cmd", "search"], timeout: TimeSpan.FromSeconds(5), cancellationToken: cancellationToken);

    public Task<ProcessResult> ListMatchesAsync(CancellationToken cancellationToken = default) =>
        RunAsync(["match", "list"], cancellationToken: cancellationToken);

    public Task<ProcessResult> ExecuteMatchAsync(
        string trigger,
        IReadOnlyDictionary<string, string>? args = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trigger);
        ValidateNoControlCharacters(trigger, nameof(trigger));

        var commandArgs = new List<string> { "match", "exec", "--trigger", trigger };

        if (args is not null)
        {
            foreach (var (key, value) in args)
            {
                if (string.IsNullOrWhiteSpace(key))
                {
                    throw new ArgumentException("Match argument name cannot be null or whitespace.", nameof(args));
                }

                ValidateNoControlCharacters(key, nameof(args));
                ValidateNoControlCharacters(value ?? string.Empty, nameof(args));

                commandArgs.Add("--arg");
                commandArgs.Add($"{key}={value ?? string.Empty}");
            }
        }

        return RunAsync(commandArgs, cancellationToken: cancellationToken);
    }

    private (string FileName, IReadOnlyList<string> Arguments) ResolveInvocation(IReadOnlyList<string> arguments)
    {
        if (!_isWindows)
        {
            return (_executablePath, arguments);
        }

        var resolvedExecutable = ResolveWindowsExecutable(_executablePath);
        if (IsBatchScript(resolvedExecutable))
        {
            foreach (var arg in arguments)
            {
                if (arg.Contains('%') || arg.Contains('"') || arg.Contains('&') || arg.Contains('|') ||
                    arg.Contains('<') || arg.Contains('>') || arg.Contains('^'))
                {
                    throw new ArgumentException(
                        $"Argument '{arg}' contains characters that are unsafe to pass to a Windows batch shim.",
                        nameof(arguments));
                }
            }

            var wrappedArgs = new List<string>(arguments.Count + 3)
            {
                "/d",
                "/c",
                resolvedExecutable
            };
            wrappedArgs.AddRange(arguments);

            return ("cmd.exe", wrappedArgs);
        }

        return (resolvedExecutable, arguments);
    }

    private string ResolveWindowsExecutable(string executable)
    {
        if (Path.HasExtension(executable) || executable.Contains(Path.DirectorySeparatorChar) || executable.Contains(Path.AltDirectorySeparatorChar))
        {
            return executable;
        }

        var pathEnv = _getEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv))
        {
            return executable;
        }

        string[] preferredExtensions = [".exe", ".cmd", ".bat"];
        var directories = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var extension in preferredExtensions)
        {
            foreach (var dir in directories)
            {
                var candidate = Path.Combine(dir, executable + extension);
                if (_fileExists(candidate))
                {
                    return candidate;
                }
            }
        }

        return executable;
    }

    private static string? DefaultGetEnvironmentVariable(string name)
    {
        if (name.Equals("PATH", StringComparison.OrdinalIgnoreCase) && OperatingSystem.IsWindows())
        {
            var parts = new List<string>(3);
            foreach (var raw in new[]
            {
                Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Process),
                Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User),
                Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine)
            })
            {
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    parts.Add(raw);
                }
            }

            return parts.Count > 0 ? string.Join(Path.PathSeparator, parts) : null;
        }

        return Environment.GetEnvironmentVariable(name);
    }

    private static bool IsBatchScript(string path) =>
        path.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

    private static void ValidateNoControlCharacters(string value, string paramName)
    {
        if (value.IndexOfAny(['\0', '\r', '\n']) >= 0)
        {
            throw new ArgumentException("CLI arguments cannot contain NUL, CR, or LF characters.", paramName);
        }
    }
}
