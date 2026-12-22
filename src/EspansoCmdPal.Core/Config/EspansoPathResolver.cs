using System.ComponentModel;
using EspansoCmdPal.Core.Cli;
using EspansoCmdPal.Core.Models;

namespace EspansoCmdPal.Core.Config;

/// <summary>
/// Resolves Espanso directories by querying <c>espanso path</c> (and <c>espanso path config</c>
/// if needed) with a short timeout, then checking portable/Scoop locations (<c>SCOOP</c>,
/// <c>SCOOP_PERSIST</c>, the resolved <c>espanso.exe</c> Scoop root, and common Scoop roots when
/// packaged apps have a stripped environment), <c>%APPDATA%\espanso</c>, and <c>%USERPROFILE%\.espanso</c>.
/// Prefers candidate <c>match</c> directories that contain <c>.yml</c>/<c>.yaml</c> files over empty or missing directories.
/// </summary>
public sealed class EspansoPathResolver : IEspansoPathResolver
{
    public static readonly TimeSpan DefaultCliTimeout = TimeSpan.FromSeconds(3);

    private readonly IEspansoCli _cli;
    private readonly Func<string, string?> _getEnvironmentVariable;
    private readonly Func<string> _getAppDataFolder;
    private readonly Func<string> _getUserProfileFolder;
    private readonly Func<string, bool> _directoryExists;
    private readonly Func<string, bool> _directoryHasMatchFiles;
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string?> _resolveEspansoExecutable;
    private readonly Func<IReadOnlyList<string>> _getFallbackScoopRoots;
    private readonly TimeSpan _cliTimeout;

    public EspansoPathResolver(
        IEspansoCli? cli = null,
        Func<string, string?>? getEnvironmentVariable = null,
        Func<string>? getAppDataFolder = null,
        Func<string>? getUserProfileFolder = null,
        Func<string, bool>? directoryExists = null,
        Func<string, bool>? directoryHasMatchFiles = null,
        Func<string, bool>? fileExists = null,
        Func<string?>? resolveEspansoExecutable = null,
        TimeSpan? cliTimeout = null,
        Func<IReadOnlyList<string>>? getFallbackScoopRoots = null)
    {
        if (cliTimeout is { } t && t <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(cliTimeout), "CLI timeout must be positive.");
        }

        _cli = cli ?? new EspansoCli();
        var hasCustomEnv = getEnvironmentVariable is not null;
        _getEnvironmentVariable = getEnvironmentVariable ?? DefaultGetEnvironmentVariable;
        _getAppDataFolder = getAppDataFolder ?? (() => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        _getUserProfileFolder = getUserProfileFolder ?? (hasCustomEnv
            ? () => string.Empty
            : () => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        _directoryExists = directoryExists ?? Directory.Exists;
        _directoryHasMatchFiles = directoryHasMatchFiles ?? DefaultDirectoryHasMatchFiles;
        _fileExists = fileExists ?? File.Exists;
        _resolveEspansoExecutable = resolveEspansoExecutable ?? ResolveEspansoExecutableFromPath;
        _getFallbackScoopRoots = getFallbackScoopRoots ?? (hasCustomEnv
            ? static () => []
            : DefaultGetFallbackScoopRoots);
        _cliTimeout = cliTimeout ?? DefaultCliTimeout;
    }

    public async Task<EspansoPaths> ResolveAsync(CancellationToken cancellationToken = default)
    {
        var (cliPaths, cliDiagnostic) = await TryResolveFromCliAsync(cancellationToken).ConfigureAwait(false);
        var candidates = BuildCandidates(cliPaths);

        if (candidates.Count == 0)
        {
            var reasonSuffix = cliDiagnostic is null ? string.Empty : $" (CLI diagnostic: {cliDiagnostic})";
            throw new InvalidOperationException(
                $"Unable to resolve Espanso config path: 'espanso path' did not return a valid path and no fallback locations (SCOOP, SCOOP_PERSIST, espanso.exe, APPDATA, USERPROFILE) are available.{reasonSuffix}");
        }

        var checkedMatchDirs = candidates.Select(c => c.MatchDirectory).ToList();

        // Pass 1: Prefer the first candidate match directory containing .yml/.yaml files.
        foreach (var candidate in candidates)
        {
            if (_directoryExists(candidate.MatchDirectory) && _directoryHasMatchFiles(candidate.MatchDirectory))
            {
                return candidate with
                {
                    CheckedMatchDirectories = checkedMatchDirs,
                    CliDiagnostic = candidate.Source == EspansoPathSource.Cli ? null : cliDiagnostic
                };
            }
        }

        // Pass 2: Fall back to the first existing match directory (even if empty).
        foreach (var candidate in candidates)
        {
            if (_directoryExists(candidate.MatchDirectory))
            {
                return candidate with
                {
                    CheckedMatchDirectories = checkedMatchDirs,
                    CliDiagnostic = candidate.Source == EspansoPathSource.Cli ? null : cliDiagnostic
                };
            }
        }

        // Pass 3: No match directory exists on disk yet; return highest-priority candidate with diagnostics.
        return candidates[0] with
        {
            CheckedMatchDirectories = checkedMatchDirs,
            CliDiagnostic = candidates[0].Source == EspansoPathSource.Cli ? null : cliDiagnostic
        };
    }

    /// <summary>
    /// Parses multi-line output from <c>espanso path</c> (e.g. <c>Config: ...</c>, <c>Packages: ...</c>, <c>Runtime: ...</c>).
    /// Returns <c>null</c> if a valid <c>Config</c> directory is not present.
    /// </summary>
    public static EspansoPaths? ParsePathsOutput(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        string? configDir = null;
        string? packagesDir = null;
        string? runtimeDir = null;

        var lines = output.Split(["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim().TrimStart('\uFEFF');
            var colonIndex = line.IndexOf(':');
            if (colonIndex <= 0)
            {
                continue;
            }

            var label = line[..colonIndex].Trim();
            var value = NormalizePathCandidate(line[(colonIndex + 1)..]);
            if (value is null)
            {
                continue;
            }

            if (label.Equals("Config", StringComparison.OrdinalIgnoreCase))
            {
                configDir = value;
            }
            else if (label.Equals("Packages", StringComparison.OrdinalIgnoreCase))
            {
                packagesDir = value;
            }
            else if (label.Equals("Runtime", StringComparison.OrdinalIgnoreCase))
            {
                runtimeDir = value;
            }
        }

        if (configDir is null)
        {
            return null;
        }

        return new EspansoPaths(configDir, packagesDir, runtimeDir, EspansoPathSource.Cli);
    }

    private List<EspansoPaths> BuildCandidates(EspansoPaths? cliPaths)
    {
        var candidates = new List<EspansoPaths>();
        var seenMatchDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddCandidate(EspansoPaths candidate)
        {
            var key = candidate.MatchDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (seenMatchDirs.Add(key))
            {
                candidates.Add(candidate);
            }
        }

        // 1. CLI-reported Config directory (from `espanso path` or `espanso path config`).
        if (cliPaths is not null)
        {
            AddCandidate(cliPaths);
        }

        // 2. SCOOP environment variable (process, or user/machine registry when using default env lookup).
        var scoopRoot = NormalizeEnvPath(_getEnvironmentVariable("SCOOP"));
        if (scoopRoot is not null)
        {
            AddScoopCandidates(scoopRoot, AddCandidate);
        }

        // 3. SCOOP_PERSIST environment variable (process, or user/machine registry when using default env lookup).
        var scoopPersist = NormalizeEnvPath(_getEnvironmentVariable("SCOOP_PERSIST"));
        if (scoopPersist is not null)
        {
            AddCandidate(new EspansoPaths(
                Path.Combine(scoopPersist, "espanso"),
                PackagesDirectory: null,
                RuntimeDirectory: null,
                EspansoPathSource.ScoopFallback));
        }

        // 4. Resolved espanso.exe / espanso.cmd path (derive Scoop root when applicable).
        var resolvedExe = _resolveEspansoExecutable();
        if (!string.IsNullOrWhiteSpace(resolvedExe))
        {
            var exeScoopRoot = TryDeriveScoopRootFromExecutable(resolvedExe);
            if (exeScoopRoot is not null)
            {
                AddScoopCandidates(exeScoopRoot, AddCandidate);
            }
        }

        // 5. Well-known Scoop roots when packaged MSIX processes lack SCOOP/PATH env vars.
        foreach (var fallbackRoot in _getFallbackScoopRoots())
        {
            var normalized = NormalizeEnvPath(fallbackRoot);
            if (normalized is not null)
            {
                AddScoopCandidates(normalized, AddCandidate);
            }
        }

        // 6. %APPDATA%\espanso.
        var appData = NormalizeEnvPath(_getEnvironmentVariable("APPDATA")) ?? NormalizeEnvPath(_getAppDataFolder());
        if (appData is not null)
        {
            AddCandidate(new EspansoPaths(
                Path.Combine(appData, "espanso"),
                PackagesDirectory: null,
                RuntimeDirectory: null,
                EspansoPathSource.AppDataFallback));
        }

        // 7. %USERPROFILE%\.espanso.
        var userProfile = NormalizeEnvPath(_getEnvironmentVariable("USERPROFILE")) ?? NormalizeEnvPath(_getUserProfileFolder());
        if (userProfile is not null)
        {
            AddCandidate(new EspansoPaths(
                Path.Combine(userProfile, ".espanso"),
                PackagesDirectory: null,
                RuntimeDirectory: null,
                EspansoPathSource.UserProfileFallback));
        }

        return candidates;
    }

    private static void AddScoopCandidates(string scoopRoot, Action<EspansoPaths> addCandidate)
    {
        addCandidate(new EspansoPaths(
            Path.Combine(scoopRoot, "apps", "espanso", "current", ".espanso"),
            PackagesDirectory: null,
            RuntimeDirectory: null,
            EspansoPathSource.ScoopFallback));

        addCandidate(new EspansoPaths(
            Path.Combine(scoopRoot, "persist", "espanso"),
            PackagesDirectory: null,
            RuntimeDirectory: null,
            EspansoPathSource.ScoopFallback));
    }

    internal static string? TryDeriveScoopRootFromExecutable(string executablePath)
    {
        var trimmed = executablePath.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        var directory = Path.GetDirectoryName(trimmed);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        var current = new DirectoryInfo(directory);
        while (current is not null)
        {
            if (current.Name.Equals("shims", StringComparison.OrdinalIgnoreCase) && current.Parent is not null)
            {
                return current.Parent.FullName;
            }

            if (current.Name.Equals("espanso", StringComparison.OrdinalIgnoreCase)
                && current.Parent is { } parent
                && (parent.Name.Equals("apps", StringComparison.OrdinalIgnoreCase)
                    || parent.Name.Equals("persist", StringComparison.OrdinalIgnoreCase))
                && parent.Parent is not null)
            {
                return parent.Parent.FullName;
            }

            current = current.Parent;
        }

        return null;
    }

    private async Task<(EspansoPaths? Paths, string? Diagnostic)> TryResolveFromCliAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var diagnostics = new List<string>(2);

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_cliTimeout);

            var allPathsResult = await _cli.GetPathsAsync(timeoutCts.Token).ConfigureAwait(false);
            if (allPathsResult.Succeeded)
            {
                var parsed = ParsePathsOutput(allPathsResult.StandardOutput);
                if (parsed is not null)
                {
                    return (parsed, null);
                }

                diagnostics.Add(string.IsNullOrWhiteSpace(allPathsResult.StandardOutput)
                    ? "espanso path returned empty stdout"
                    : $"espanso path output had no valid Config line: {Truncate(allPathsResult.StandardOutput)}");
            }
            else
            {
                diagnostics.Add($"espanso path exited with code {allPathsResult.ExitCode}: {FormatFailureOutput(allPathsResult)}");
            }

            var configResult = await _cli.GetConfigPathAsync(timeoutCts.Token).ConfigureAwait(false);
            if (configResult.Succeeded)
            {
                var parsedSingle = ParseSingleConfigOutput(configResult.StandardOutput);
                if (parsedSingle is not null)
                {
                    return (parsedSingle, null);
                }

                diagnostics.Add(string.IsNullOrWhiteSpace(configResult.StandardOutput)
                    ? "espanso path config returned empty stdout"
                    : $"espanso path config output was not a valid path: {Truncate(configResult.StandardOutput)}");
            }
            else
            {
                diagnostics.Add($"espanso path config exited with code {configResult.ExitCode}: {FormatFailureOutput(configResult)}");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            diagnostics.Add($"espanso CLI timed out after {_cliTimeout.TotalSeconds:0.#}s");
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or TimeoutException)
        {
            diagnostics.Add($"espanso CLI failed ({ex.GetType().Name}): {ex.Message}");
        }

        return (null, diagnostics.Count > 0 ? string.Join("; ", diagnostics) : "espanso CLI returned no valid config path");
    }

    private static string? DefaultGetEnvironmentVariable(string name)
    {
        if (name.Equals("PATH", StringComparison.OrdinalIgnoreCase))
        {
            // Packaged MSIX processes can inherit a stale or stripped PATH; merge User/Machine PATH too.
            var parts = new List<string>(3);
            foreach (var raw in new[]
            {
                Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Process),
                OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) : null,
                OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine) : null
            })
            {
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    parts.Add(raw);
                }
            }

            return parts.Count > 0 ? string.Join(Path.PathSeparator, parts) : null;
        }

        var value = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process);
        if (!string.IsNullOrWhiteSpace(value) || !OperatingSystem.IsWindows())
        {
            return value;
        }

        value = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
        if (!string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine);
    }

    private IReadOnlyList<string> DefaultGetFallbackScoopRoots()
    {
        var roots = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddIfEspansoPresent(string root)
        {
            if (seen.Add(root)
                && (_directoryExists(Path.Combine(root, "apps", "espanso"))
                    || _directoryExists(Path.Combine(root, "persist", "espanso"))))
            {
                roots.Add(root);
            }
        }

        var userProfile = NormalizeEnvPath(_getEnvironmentVariable("USERPROFILE")) ?? NormalizeEnvPath(_getUserProfileFolder());
        if (userProfile is not null)
        {
            AddIfEspansoPresent(Path.Combine(userProfile, "scoop"));
        }

        if (OperatingSystem.IsWindows())
        {
            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                    {
                        AddIfEspansoPresent(Path.Combine(drive.RootDirectory.FullName, "Scoop"));
                    }
                }
            }
            catch (IOException)
            {
                // Ignore drive enumeration failures.
            }
        }

        return roots;
    }

    private static string FormatFailureOutput(ProcessResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.StandardError))
        {
            return Truncate(result.StandardError);
        }

        if (!string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            return Truncate(result.StandardOutput);
        }

        return "no output";
    }

    private static string Truncate(string raw)
    {
        var collapsed = raw.Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Trim();

        const int maxLength = 120;
        return collapsed.Length > maxLength
            ? string.Concat(collapsed.AsSpan(0, maxLength - 1), "…")
            : collapsed;
    }

    private static EspansoPaths? ParseSingleConfigOutput(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var labeled = ParsePathsOutput(output);
        if (labeled is not null)
        {
            return labeled;
        }

        var lines = output.Split(["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var line in lines)
        {
            var candidate = NormalizePathCandidate(line);
            if (candidate is not null)
            {
                return new EspansoPaths(candidate, PackagesDirectory: null, RuntimeDirectory: null, EspansoPathSource.Cli);
            }
        }

        return null;
    }

    private string? ResolveEspansoExecutableFromPath()
    {
        var pathEnv = _getEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv))
        {
            return null;
        }

        string[] extensions = OperatingSystem.IsWindows() ? [".exe", ".cmd", ".bat"] : [string.Empty];
        var directories = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var extension in extensions)
        {
            foreach (var dir in directories)
            {
                var trimmedDir = dir.Trim().Trim('"');
                if (string.IsNullOrWhiteSpace(trimmedDir))
                {
                    continue;
                }

                var candidate = Path.Combine(trimmedDir, "espanso" + extension);
                if (_fileExists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static bool DefaultDirectoryHasMatchFiles(string matchDirectory)
    {
        try
        {
            return Directory.EnumerateFiles(matchDirectory, "*", SearchOption.AllDirectories)
                .Any(path =>
                    path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) ||
                    path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string? NormalizeEnvPath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim().Trim('"').Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    private static string? NormalizePathCandidate(string raw)
    {
        var trimmed = raw.Trim().TrimStart('\uFEFF').Trim('"').Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        if (trimmed.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            return null;
        }

        return Path.IsPathFullyQualified(trimmed) ? trimmed : null;
    }
}
