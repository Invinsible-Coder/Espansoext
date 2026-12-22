using EspansoCmdPal.Core.Models;
using EspansoCmdPal.Core.Storage;
using Xunit;

namespace EspansoCmdPal.Core.Tests;

public sealed class MatchRepositoryTests
{
    [Fact]
    public async Task SaveAndLoadAsync_RoundTripsMatchFileInTempDirectory()
    {
        using var temp = new TestTempDirectory();
        var filePath = temp.Combine("match", "custom.yml");
        var repository = new MatchRepository();

        var file = new EspansoMatchFile
        {
            Matches =
            [
                new EspansoMatch
                {
                    Trigger = ":sig",
                    Replace = "Best regards,\nAlice",
                    Label = "Signature"
                }
            ]
        };

        await repository.SaveAsync(filePath, file);
        var loaded = await repository.LoadAsync(filePath);

        Assert.Single(loaded.Matches);
        Assert.Equal(":sig", loaded.Matches[0].Trigger);
        Assert.Equal("Best regards,\nAlice", loaded.Matches[0].Replace);
        Assert.Equal("Signature", loaded.Matches[0].Label);
    }

    [Fact]
    public async Task LoadAllFromDirectoryAsync_LoadsOnlyYamlFilesRecursively()
    {
        using var temp = new TestTempDirectory();
        var matchDir = temp.Combine("match");
        var subDir = Path.Combine(matchDir, "packages");
        Directory.CreateDirectory(subDir);

        await File.WriteAllTextAsync(
            Path.Combine(matchDir, "base.yml"),
            "matches:\n  - trigger: \":a\"\n    replace: \"alpha\"\n");
        await File.WriteAllTextAsync(
            Path.Combine(subDir, "extra.yaml"),
            "matches:\n  - trigger: \":b\"\n    replace: \"beta\"\n");
        await File.WriteAllTextAsync(
            Path.Combine(matchDir, "README.txt"),
            "ignored");

        var repository = new MatchRepository();
        var loaded = await repository.LoadAllFromDirectoryAsync(matchDir);

        Assert.Equal(2, loaded.Count);
        Assert.True(loaded.ContainsKey(Path.Combine(matchDir, "base.yml")));
        Assert.True(loaded.ContainsKey(Path.Combine(subDir, "extra.yaml")));
    }

    [Fact]
    public async Task LoadAllFromDirectoryAsync_ReturnsEmptyForMissingDirectory()
    {
        using var temp = new TestTempDirectory();
        var repository = new MatchRepository();

        var loaded = await repository.LoadAllFromDirectoryAsync(temp.Combine("does-not-exist"));

        Assert.Empty(loaded);
    }

    [Fact]
    public async Task LoadAllWithDiagnosticsAsync_SkipsUnderscoreMetadataFiles()
    {
        using var temp = new TestTempDirectory();
        var matchDir = temp.Combine("match");
        var pkgDir = Path.Combine(matchDir, "packages", "demo");
        Directory.CreateDirectory(pkgDir);

        await File.WriteAllTextAsync(
            Path.Combine(matchDir, "_shared.yml"),
            "matches:\n  - trigger: \":ignored\"\n    replace: \"no\"\n");
        await File.WriteAllTextAsync(
            Path.Combine(pkgDir, "_manifest.yml"),
            "name: demo\n");
        await File.WriteAllTextAsync(
            Path.Combine(matchDir, "base.yml"),
            "matches:\n  - trigger: \":ok\"\n    replace: \"yes\"\n");

        var repository = new MatchRepository();
        var result = await repository.LoadAllWithDiagnosticsAsync(matchDir);

        Assert.Single(result.Files);
        Assert.True(result.Files.ContainsKey(Path.Combine(matchDir, "base.yml")));
        Assert.Equal(2, result.Diagnostics.Count);
        Assert.All(result.Diagnostics, d => Assert.False(d.IsError));
    }

    [Fact]
    public async Task LoadAllWithDiagnosticsAsync_AllowsEmptyAndCommentOnlyYamlFiles()
    {
        using var temp = new TestTempDirectory();
        var matchDir = temp.Combine("match");
        Directory.CreateDirectory(matchDir);

        var emptyPath = Path.Combine(matchDir, "empty.yml");
        var commentPath = Path.Combine(matchDir, "comments.yaml");
        var bomEmptyPath = Path.Combine(matchDir, "bom-empty.yml");
        await File.WriteAllTextAsync(emptyPath, string.Empty);
        await File.WriteAllTextAsync(commentPath, "# just a comment\n   \n");
        await File.WriteAllTextAsync(bomEmptyPath, "\uFEFF   \r\n");

        var repository = new MatchRepository();
        var result = await repository.LoadAllWithDiagnosticsAsync(matchDir);

        Assert.Equal(3, result.Files.Count);
        Assert.Empty(result.Diagnostics);
        Assert.All(result.Files.Values, file => Assert.Empty(file.Matches));
    }

    [Fact]
    public async Task LoadAllWithDiagnosticsAsync_IsolatesPerFileParseErrors()
    {
        using var temp = new TestTempDirectory();
        var matchDir = temp.Combine("match");
        Directory.CreateDirectory(matchDir);

        var invalidPath = Path.Combine(matchDir, "broken.yml");
        var validPath = Path.Combine(matchDir, "valid.yml");
        await File.WriteAllTextAsync(invalidPath, "matches:\n  - [unclosed\n");
        await File.WriteAllTextAsync(
            validPath,
            "matches:\n  - trigger: \":good\"\n    replace: \"works\"\n");

        var repository = new MatchRepository();
        var result = await repository.LoadAllWithDiagnosticsAsync(matchDir);

        Assert.Single(result.Files);
        Assert.True(result.Files.ContainsKey(validPath));
        Assert.Equal(":good", result.Files[validPath].Matches[0].Trigger);

        var diag = Assert.Single(result.Diagnostics);
        Assert.True(diag.IsError);
        Assert.Equal(invalidPath, diag.FilePath);
        Assert.False(string.IsNullOrWhiteSpace(diag.Reason));
    }
}
