namespace EspansoCmdPal.Core.Tests;

internal sealed class TestTempDirectory : IDisposable
{
    public string Path { get; }

    public TestTempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "EspansoCmdPal.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Combine(params string[] segments)
    {
        var all = new string[segments.Length + 1];
        all[0] = Path;
        Array.Copy(segments, 0, all, 1, segments.Length);
        return System.IO.Path.Combine(all);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup failures in test teardown.
        }
    }
}
