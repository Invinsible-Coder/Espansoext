using System.Text;

namespace EspansoCmdPal.Core.Storage;

/// <summary>
/// Atomically persists UTF-8 (without BOM) text files by writing to a unique sibling
/// temporary file, flushing buffers to disk, and replacing the destination via <see cref="File.Move(string, string, bool)"/>.
/// </summary>
public sealed class AtomicFileWriter : IAtomicFileWriter
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public async Task WriteAllTextAsync(string targetPath, string content, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
        ArgumentNullException.ThrowIfNull(content);

        var fullTargetPath = Path.GetFullPath(targetPath);
        var directory = Path.GetDirectoryName(fullTargetPath)
            ?? throw new ArgumentException($"Target path '{targetPath}' does not have a parent directory.", nameof(targetPath));

        Directory.CreateDirectory(directory);

        var fileName = Path.GetFileName(fullTargetPath);
        var tempPath = Path.Combine(directory, $".{fileName}.{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var stream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                useAsync: true))
            {
                var bytes = Utf8NoBom.GetBytes(content);
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(tempPath, fullTargetPath, overwrite: true);
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch
        {
            // Best-effort cleanup; never mask the original write failure.
        }
    }
}
