using System.ComponentModel;
using EspansoCmdPal.Core.Cli;
using EspansoCmdPal.Core.Config;
using EspansoCmdPal.Core.Models;
using Xunit;

namespace EspansoCmdPal.Core.Tests;

public sealed class EspansoPathResolverTests
{
    [Fact]
    public async Task ResolveAsync_ParsesLabeledPathsOutput()
    {
        var configDir = OperatingSystem.IsWindows()
            ? @"C:\Users\Alice\AppData\Roaming\espanso"
            : "/home/alice/.config/espanso";
        var packagesDir = Path.Combine(configDir, "match", "packages");
        var runtimeDir = OperatingSystem.IsWindows()
            ? @"C:\Users\Alice\AppData\Local\espanso"
            : "/tmp/espanso-runtime";

        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(
                0,
                $"Config: {configDir}\r\nPackages: {packagesDir}\r\nRuntime: {runtimeDir}\r\n",
                string.Empty))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: _ => null,
            getAppDataFolder: () => string.Empty);
        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.Cli, result.Source);
        Assert.Equal(configDir, result.ConfigDirectory);
        Assert.Equal(packagesDir, result.PackagesDirectory);
        Assert.Equal(runtimeDir, result.RuntimeDirectory);
        Assert.Equal(Path.Combine(configDir, "match", "base.yml"), result.BaseMatchFile);
    }

    [Fact]
    public async Task ResolveAsync_FallsBackToConfigSubcommandWhenPathOutputEmpty()
    {
        var configDir = OperatingSystem.IsWindows()
            ? @"D:\Portable\espanso"
            : "/opt/espanso";

        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(0, string.Empty, string.Empty)),
            OnGetConfigPath = _ => Task.FromResult(new ProcessResult(0, configDir + Environment.NewLine, string.Empty))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: _ => null,
            getAppDataFolder: () => string.Empty);
        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.Cli, result.Source);
        Assert.Equal(configDir, result.ConfigDirectory);
        Assert.Null(result.PackagesDirectory);
        Assert.Null(result.RuntimeDirectory);
    }

    [Fact]
    public async Task ResolveAsync_FallsBackToAppDataWhenCliReturnsEmptyOutput()
    {
        var appData = OperatingSystem.IsWindows()
            ? @"C:\Users\Alice\AppData\Roaming"
            : "/home/alice/.config";

        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(0, string.Empty, string.Empty)),
            OnGetConfigPath = _ => Task.FromResult(new ProcessResult(0, "   \r\n", string.Empty))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: name => name == "APPDATA" ? appData : null,
            getAppDataFolder: () => string.Empty);

        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.AppDataFallback, result.Source);
        Assert.Equal(Path.Combine(appData, "espanso"), result.ConfigDirectory);
    }

    [Theory]
    [InlineData("win32")]
    [InlineData("notfound")]
    [InlineData("timeout")]
    [InlineData("nonzero")]
    public async Task ResolveAsync_FallsBackToAppDataOnCliFailure(string mode)
    {
        var appData = OperatingSystem.IsWindows()
            ? @"C:\Users\Bob\AppData\Roaming"
            : "/home/bob/.config";

        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => mode switch
            {
                "win32" => throw new Win32Exception("not found"),
                "notfound" => throw new FileNotFoundException("missing"),
                "timeout" => throw new TimeoutException("timed out"),
                _ => Task.FromResult(new ProcessResult(1, string.Empty, "error"))
            },
            OnGetConfigPath = _ => Task.FromResult(new ProcessResult(1, string.Empty, "error"))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: name => name == "APPDATA" ? appData : null,
            getAppDataFolder: () => string.Empty);

        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.AppDataFallback, result.Source);
        Assert.Equal(Path.Combine(appData, "espanso"), result.ConfigDirectory);
    }

    [Fact]
    public async Task ResolveAsync_IgnoresRelativePathInCliOutput()
    {
        var appData = OperatingSystem.IsWindows()
            ? @"C:\Users\Carol\AppData\Roaming"
            : "/home/carol/.config";

        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(0, "Config: relative/path\n", string.Empty)),
            OnGetConfigPath = _ => Task.FromResult(new ProcessResult(0, "relative/path\n", string.Empty))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: name => name == "APPDATA" ? appData : null,
            getAppDataFolder: () => string.Empty);

        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.AppDataFallback, result.Source);
        Assert.Equal(Path.Combine(appData, "espanso"), result.ConfigDirectory);
    }

    [Fact]
    public async Task ResolveAsync_PropagatesCallerCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cli = new FakeEspansoCli
        {
            OnGetPaths = ct => throw new OperationCanceledException(ct)
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: _ => @"C:\Users\Alice\AppData\Roaming");

        await Assert.ThrowsAsync<OperationCanceledException>(() => resolver.ResolveAsync(cts.Token));
    }

    [Fact]
    public async Task ResolveAsync_ThrowsWhenCliAndAppDataAreUnavailable()
    {
        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(1, string.Empty, "error")),
            OnGetConfigPath = _ => Task.FromResult(new ProcessResult(1, string.Empty, "error"))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: _ => null,
            getAppDataFolder: () => string.Empty);

        await Assert.ThrowsAsync<InvalidOperationException>(() => resolver.ResolveAsync());
    }

    [Fact]
    public async Task ResolveAsync_ParsesPortableScoopPathOnDDriveWithWhitespace()
    {
        const string expectedConfig = @"D:\Scoop\apps\espanso\current\.espanso";
        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(
                0,
                "\uFEFFConfig:   D:\\Scoop\\apps\\espanso\\current\\.espanso   \r\nPackages:   D:\\Scoop\\apps\\espanso\\current\\.espanso\\match\\packages  \r\n",
                string.Empty))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: _ => null,
            getAppDataFolder: () => string.Empty);

        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.Cli, result.Source);
        Assert.Equal(expectedConfig, result.ConfigDirectory);
        Assert.Equal(@"D:\Scoop\apps\espanso\current\.espanso\match", result.MatchDirectory);
        Assert.Contains(@"D:\Scoop\apps\espanso\current\.espanso\match", result.CheckedMatchDirectories);
    }

    [Fact]
    public async Task ResolveAsync_PrefersPopulatedCandidateOverEmptyCliMatchDirectory()
    {
        using var temp = new TestTempDirectory();
        var cliConfig = temp.Combine("cli-espanso");
        var cliMatch = Path.Combine(cliConfig, "match");
        Directory.CreateDirectory(cliMatch);

        var scoopRoot = temp.Combine("scoop");
        var scoopCurrentMatch = Path.Combine(scoopRoot, "apps", "espanso", "current", ".espanso", "match");
        var scoopPersistMatch = Path.Combine(scoopRoot, "persist", "espanso", "match");
        Directory.CreateDirectory(scoopCurrentMatch);
        Directory.CreateDirectory(scoopPersistMatch);
        File.WriteAllText(Path.Combine(scoopPersistMatch, "base.yml"), "matches: []\n");

        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(0, $"Config: {cliConfig}\r\n", string.Empty))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: name => name == "SCOOP" ? scoopRoot : null,
            getAppDataFolder: () => string.Empty);

        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.ScoopFallback, result.Source);
        Assert.Equal(scoopPersistMatch, result.MatchDirectory);
        Assert.Equal(
            [cliMatch, scoopCurrentMatch, scoopPersistMatch],
            result.CheckedMatchDirectories);
    }

    [Fact]
    public async Task ResolveAsync_PrefersCliMatchDirectoryWhenPopulated()
    {
        using var temp = new TestTempDirectory();
        var cliConfig = temp.Combine("cli-espanso");
        var cliMatch = Path.Combine(cliConfig, "match");
        Directory.CreateDirectory(cliMatch);
        File.WriteAllText(Path.Combine(cliMatch, "base.yaml"), "matches: []\n");

        var scoopRoot = temp.Combine("scoop");
        var scoopPersistMatch = Path.Combine(scoopRoot, "persist", "espanso", "match");
        Directory.CreateDirectory(scoopPersistMatch);
        File.WriteAllText(Path.Combine(scoopPersistMatch, "base.yml"), "matches: []\n");

        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(0, $"Config: {cliConfig}\r\n", string.Empty))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: name => name == "SCOOP" ? scoopRoot : null,
            getAppDataFolder: () => string.Empty);

        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.Cli, result.Source);
        Assert.Equal(cliMatch, result.MatchDirectory);
    }

    [Fact]
    public async Task ResolveAsync_FollowsFallbackOrderAndRecordsAllCheckedPaths()
    {
        using var temp = new TestTempDirectory();
        var scoopRoot = temp.Combine("scoop");
        var scoopPersistEnv = temp.Combine("custom-persist");
        var exeScoopRoot = temp.Combine("exe-scoop");
        var appData = temp.Combine("appdata");
        var userProfile = temp.Combine("userprofile");

        var expectedOrder = new[]
        {
            Path.Combine(scoopRoot, "apps", "espanso", "current", ".espanso", "match"),
            Path.Combine(scoopRoot, "persist", "espanso", "match"),
            Path.Combine(scoopPersistEnv, "espanso", "match"),
            Path.Combine(exeScoopRoot, "apps", "espanso", "current", ".espanso", "match"),
            Path.Combine(exeScoopRoot, "persist", "espanso", "match"),
            Path.Combine(appData, "espanso", "match"),
            Path.Combine(userProfile, ".espanso", "match")
        };

        foreach (var dir in expectedOrder)
        {
            Directory.CreateDirectory(dir);
        }

        // Populate only the lowest-priority directory to verify full ordered scan.
        var userProfileMatchFile = Path.Combine(expectedOrder[^1], "base.yml");
        File.WriteAllText(userProfileMatchFile, "matches: []\n");

        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(1, string.Empty, "error")),
            OnGetConfigPath = _ => Task.FromResult(new ProcessResult(1, string.Empty, "error"))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: name => name switch
            {
                "SCOOP" => scoopRoot,
                "SCOOP_PERSIST" => scoopPersistEnv,
                "APPDATA" => appData,
                "USERPROFILE" => userProfile,
                _ => null
            },
            getAppDataFolder: () => string.Empty,
            resolveEspansoExecutable: () => Path.Combine(exeScoopRoot, "shims", "espanso.exe"));

        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.UserProfileFallback, result.Source);
        Assert.Equal(expectedOrder[^1], result.MatchDirectory);
        Assert.Equal(expectedOrder, result.CheckedMatchDirectories);
    }

    [Fact]
    public async Task ResolveAsync_DerivesScoopPathsFromResolvedExecutableInAppsFolder()
    {
        using var temp = new TestTempDirectory();
        var exeScoopRoot = temp.Combine("portable-scoop");
        var exePath = Path.Combine(exeScoopRoot, "apps", "espanso", "current", "espansod.exe");
        var expectedMatchDir = Path.Combine(exeScoopRoot, "apps", "espanso", "current", ".espanso", "match");
        Directory.CreateDirectory(expectedMatchDir);
        File.WriteAllText(Path.Combine(expectedMatchDir, "base.yml"), "matches: []\n");

        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(0, string.Empty, string.Empty)),
            OnGetConfigPath = _ => Task.FromResult(new ProcessResult(0, string.Empty, string.Empty))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: _ => null,
            getAppDataFolder: () => string.Empty,
            resolveEspansoExecutable: () => exePath);

        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.ScoopFallback, result.Source);
        Assert.Equal(expectedMatchDir, result.MatchDirectory);
        Assert.Equal(
            [
                expectedMatchDir,
                Path.Combine(exeScoopRoot, "persist", "espanso", "match")
            ],
            result.CheckedMatchDirectories);
    }

    [Fact]
    public async Task ResolveAsync_FallsBackWhenEmptyDirsExistAcrossCandidates()
    {
        using var temp = new TestTempDirectory();
        var scoopRoot = temp.Combine("scoop");
        var appData = temp.Combine("appdata");
        var appDataMatch = Path.Combine(appData, "espanso", "match");
        Directory.CreateDirectory(appDataMatch);

        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(1, string.Empty, "error")),
            OnGetConfigPath = _ => Task.FromResult(new ProcessResult(1, string.Empty, "error"))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: name => name switch
            {
                "SCOOP" => scoopRoot,
                "APPDATA" => appData,
                _ => null
            },
            getAppDataFolder: () => string.Empty);

        var result = await resolver.ResolveAsync();

        // SCOOP dirs do not exist; AppData match dir exists (even though empty), so Pass 2 selects it.
        Assert.Equal(EspansoPathSource.AppDataFallback, result.Source);
        Assert.Equal(appDataMatch, result.MatchDirectory);
        Assert.Equal(
            [
                Path.Combine(scoopRoot, "apps", "espanso", "current", ".espanso", "match"),
                Path.Combine(scoopRoot, "persist", "espanso", "match"),
                appDataMatch
            ],
            result.CheckedMatchDirectories);
    }

    [Fact]
    public async Task ResolveAsync_TreatsCliTimeoutAsFallback()
    {
        var appData = @"C:\Users\Dana\AppData\Roaming";
        var cli = new FakeEspansoCli
        {
            OnGetPaths = async ct =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                return new ProcessResult(0, @"Config: C:\should-not-use", string.Empty);
            }
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: name => name == "APPDATA" ? appData : null,
            getAppDataFolder: () => string.Empty,
            cliTimeout: TimeSpan.FromMilliseconds(50));

        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.AppDataFallback, result.Source);
        Assert.Equal(Path.Combine(appData, "espanso"), result.ConfigDirectory);
        Assert.NotNull(result.CliDiagnostic);
        Assert.Contains("timed out", result.CliDiagnostic, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolveAsync_RecordsCliDiagnosticForEmptyStdoutAndNonZeroExit()
    {
        var appData = @"C:\Users\Eve\AppData\Roaming";
        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => Task.FromResult(new ProcessResult(0, string.Empty, string.Empty)),
            OnGetConfigPath = _ => Task.FromResult(new ProcessResult(1, string.Empty, "espanso not running"))
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: name => name == "APPDATA" ? appData : null,
            getAppDataFolder: () => string.Empty);

        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.AppDataFallback, result.Source);
        Assert.NotNull(result.CliDiagnostic);
        Assert.Contains("empty stdout", result.CliDiagnostic, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("espanso not running", result.CliDiagnostic, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolveAsync_FindsScoopMatchDirectoryViaFallbackRootsWhenEnvAndPathMissing()
    {
        using var temp = new TestTempDirectory();
        var scoopRoot = temp.Combine("Scoop");
        var scoopMatchDir = Path.Combine(scoopRoot, "apps", "espanso", "current", ".espanso", "match");
        Directory.CreateDirectory(scoopMatchDir);
        File.WriteAllText(Path.Combine(scoopMatchDir, "base.yml"), "matches: []\n");

        var appData = temp.Combine("appdata");
        Directory.CreateDirectory(Path.Combine(appData, "espanso", "match"));

        var cli = new FakeEspansoCli
        {
            OnGetPaths = _ => throw new Win32Exception("The system cannot find the file specified.")
        };

        var resolver = new EspansoPathResolver(
            cli,
            getEnvironmentVariable: name => name == "APPDATA" ? appData : null,
            getAppDataFolder: () => string.Empty,
            getFallbackScoopRoots: () => [scoopRoot]);

        var result = await resolver.ResolveAsync();

        Assert.Equal(EspansoPathSource.ScoopFallback, result.Source);
        Assert.Equal(scoopMatchDir, result.MatchDirectory);
        Assert.NotNull(result.CliDiagnostic);
        Assert.Contains("Win32Exception", result.CliDiagnostic, StringComparison.Ordinal);
        Assert.Equal(
            [
                scoopMatchDir,
                Path.Combine(scoopRoot, "persist", "espanso", "match"),
                Path.Combine(appData, "espanso", "match")
            ],
            result.CheckedMatchDirectories);
    }

    private sealed class FakeEspansoCli : IEspansoCli
    {
        public Func<CancellationToken, Task<ProcessResult>> OnGetPaths { get; init; } =
            _ => Task.FromResult(new ProcessResult(0, string.Empty, string.Empty));

        public Func<CancellationToken, Task<ProcessResult>> OnGetConfigPath { get; init; } =
            _ => Task.FromResult(new ProcessResult(0, string.Empty, string.Empty));

        public Task<ProcessResult> RunAsync(IReadOnlyList<string> arguments, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProcessResult> GetPathsAsync(CancellationToken cancellationToken = default) => OnGetPaths(cancellationToken);

        public Task<ProcessResult> GetConfigPathAsync(CancellationToken cancellationToken = default) => OnGetConfigPath(cancellationToken);

        public Task<ProcessResult> GetStatusAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<ProcessResult> RestartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<ProcessResult> OpenSearchAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<ProcessResult> ListMatchesAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<ProcessResult> ExecuteMatchAsync(string trigger, IReadOnlyDictionary<string, string>? args = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
