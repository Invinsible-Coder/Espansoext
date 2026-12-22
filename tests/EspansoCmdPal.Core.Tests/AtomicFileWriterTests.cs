using System.Text;
using EspansoCmdPal.Core.Storage;
using Xunit;

namespace EspansoCmdPal.Core.Tests;

public sealed class AtomicFileWriterTests
{
    private readonly AtomicFileWriter _writer = new();

    [Fact]
    public async Task WriteAllTextAsync_CreatesParentDirectoryAndWritesUtf8WithoutBom()
    {
        using var temp = new TestTempDirectory();
        var target = temp.Combine("nested", "match", "base.yml");

        await _writer.WriteAllTextAsync(target, "matches:\n  - trigger: \":hi\"\n    replace: \"hello\"\n");

        var bytes = await File.ReadAllBytesAsync(target);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.Equal("matches:\n  - trigger: \":hi\"\n    replace: \"hello\"\n", Encoding.UTF8.GetString(bytes));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(target)!, "*.tmp"));
    }

    [Fact]
    public async Task WriteAllTextAsync_ReplacesExistingFileWithoutLeavingTempFiles()
    {
        using var temp = new TestTempDirectory();
        var target = temp.Combine("base.yml");
        await File.WriteAllTextAsync(target, "old content");

        await _writer.WriteAllTextAsync(target, "new content");

        Assert.Equal("new content", await File.ReadAllTextAsync(target));
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp"));
    }

    [Fact]
    public async Task WriteAllTextAsync_LeavesExistingFileIntactAndCleansUpTempWhenCanceled()
    {
        using var temp = new TestTempDirectory();
        var target = temp.Combine("base.yml");
        await File.WriteAllTextAsync(target, "original");

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _writer.WriteAllTextAsync(target, "replacement", cts.Token));

        Assert.Equal("original", await File.ReadAllTextAsync(target));
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp"));
    }
}
