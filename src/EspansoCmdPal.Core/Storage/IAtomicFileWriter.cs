namespace EspansoCmdPal.Core.Storage;

/// <summary>
/// Writes file contents atomically using a temporary file in the target directory followed by a rename.
/// </summary>
public interface IAtomicFileWriter
{
    Task WriteAllTextAsync(string targetPath, string content, CancellationToken cancellationToken = default);
}
