using EspansoCmdPal.Core.Cli;
using EspansoCmdPal.Core.Models;
using Xunit;

namespace EspansoCmdPal.Core.Tests;

public sealed class EspansoCliTests
{
    [Fact]
    public async Task Subcommands_PassExpectedArgumentLists()
    {
        var runner = new RecordingProcessRunner();
        var cli = new EspansoCli(runner, executablePath: "/usr/bin/espanso", isWindows: false);

        await cli.GetPathsAsync();
        await cli.GetConfigPathAsync();
        await cli.GetStatusAsync();
        await cli.RestartAsync();
        await cli.OpenSearchAsync();
        await cli.ListMatchesAsync();
        await cli.ExecuteMatchAsync(":greet", new Dictionary<string, string> { ["name"] = "Alice" });

        Assert.Equal(7, runner.Calls.Count);
        Assert.Equal(new[] { "path" }, runner.Calls[0].Arguments);
        Assert.Equal(new[] { "path", "config" }, runner.Calls[1].Arguments);
        Assert.Equal(new[] { "status" }, runner.Calls[2].Arguments);
        Assert.Equal(new[] { "restart" }, runner.Calls[3].Arguments);
        Assert.Equal(new[] { "cmd", "search" }, runner.Calls[4].Arguments);
        Assert.Equal(new[] { "match", "list" }, runner.Calls[5].Arguments);
        Assert.Equal(new[] { "match", "exec", "--trigger", ":greet", "--arg", "name=Alice" }, runner.Calls[6].Arguments);
    }

    [Fact]
    public async Task WindowsResolution_PrefersExeOverCmd()
    {
        var runner = new RecordingProcessRunner();
        var exePath = Path.Combine(@"C:\Tools", "espanso.exe");
        var cmdPath = Path.Combine(@"D:\Scoop\shims", "espanso.cmd");

        var cli = new EspansoCli(
            runner,
            executablePath: "espanso",
            getEnvironmentVariable: name => name == "PATH" ? @"D:\Scoop\shims;C:\Tools" : null,
            fileExists: p => p.Equals(exePath, StringComparison.OrdinalIgnoreCase) || p.Equals(cmdPath, StringComparison.OrdinalIgnoreCase),
            isWindows: true);

        await cli.GetPathsAsync();

        var call = Assert.Single(runner.Calls);
        Assert.Equal(exePath, call.FileName);
        Assert.Equal(new[] { "path" }, call.Arguments);
    }

    [Fact]
    public async Task WindowsResolution_WrapsCmdShimWithCmdExe()
    {
        var runner = new RecordingProcessRunner();
        var cmdPath = Path.Combine(@"D:\Scoop\shims", "espanso.cmd");

        var cli = new EspansoCli(
            runner,
            executablePath: "espanso",
            getEnvironmentVariable: name => name == "PATH" ? @"D:\Scoop\shims" : null,
            fileExists: p => p.Equals(cmdPath, StringComparison.OrdinalIgnoreCase),
            isWindows: true);

        await cli.GetPathsAsync();

        var call = Assert.Single(runner.Calls);
        Assert.Equal("cmd.exe", call.FileName);
        Assert.Equal(new[] { "/d", "/c", cmdPath, "path" }, call.Arguments);
    }

    [Fact]
    public async Task RunAsync_RejectsControlCharacters()
    {
        var runner = new RecordingProcessRunner();
        var cli = new EspansoCli(runner, executablePath: "espanso", isWindows: false);

        await Assert.ThrowsAsync<ArgumentException>(() => cli.RunAsync(["match", "exec", "bad\narg"]));
        await Assert.ThrowsAsync<ArgumentException>(() => cli.RunAsync(["match", "exec", "bad\0arg"]));
    }

    [Fact]
    public async Task RunAsync_RejectsUnsafeCmdMetacharactersForWindowsBatchShim()
    {
        var runner = new RecordingProcessRunner();
        var cli = new EspansoCli(
            runner,
            executablePath: @"D:\Scoop\shims\espanso.cmd",
            isWindows: true);

        await Assert.ThrowsAsync<ArgumentException>(() => cli.ExecuteMatchAsync(":bad&calc"));
        await Assert.ThrowsAsync<ArgumentException>(() => cli.ExecuteMatchAsync(":bad%PATH%"));
    }

    private sealed class RecordingProcessRunner : IProcessRunner
    {
        public List<(string FileName, IReadOnlyList<string> Arguments)> Calls { get; } = [];

        public Task<ProcessResult> RunAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Calls.Add((fileName, arguments.ToArray()));
            return Task.FromResult(new ProcessResult(0, string.Empty, string.Empty));
        }
    }
}
