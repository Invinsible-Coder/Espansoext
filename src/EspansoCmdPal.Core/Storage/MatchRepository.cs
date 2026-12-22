using System.Text;
using EspansoCmdPal.Core.Models;

namespace EspansoCmdPal.Core.Storage;

/// <summary>
/// High-level repository combining <see cref="IMatchYamlSerializer"/> and <see cref="IAtomicFileWriter"/>.
/// </summary>
public sealed class MatchRepository : IMatchRepository
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly IMatchYamlSerializer _serializer;
    private readonly IAtomicFileWriter _fileWriter;

    public MatchRepository(
        IMatchYamlSerializer? serializer = null,
        IAtomicFileWriter? fileWriter = null)
    {
        _serializer = serializer ?? new MatchYamlSerializer();
        _fileWriter = fileWriter ?? new AtomicFileWriter();
    }

    public async Task<EspansoMatchFile> LoadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var content = await File.ReadAllTextAsync(filePath, Utf8, cancellationToken).ConfigureAwait(false);
        return _serializer.Deserialize(content);
    }

    public Task SaveAsync(string filePath, EspansoMatchFile matchFile, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(matchFile);

        var yaml = _serializer.Serialize(matchFile);
        return _fileWriter.WriteAllTextAsync(filePath, yaml, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, EspansoMatchFile>> LoadAllFromDirectoryAsync(
        string matchDirectory,
        CancellationToken cancellationToken = default)
    {
        var result = await LoadAllWithDiagnosticsAsync(matchDirectory, cancellationToken).ConfigureAwait(false);
        return result.Files;
    }

    public async Task<MatchLoadResult> LoadAllWithDiagnosticsAsync(
        string matchDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(matchDirectory);

        var results = new Dictionary<string, EspansoMatchFile>(StringComparer.OrdinalIgnoreCase);
        var diagnostics = new List<MatchFileDiagnostic>();

        if (!Directory.Exists(matchDirectory))
        {
            return new MatchLoadResult(results, diagnostics);
        }

        var files = Directory.EnumerateFiles(matchDirectory, "*", SearchOption.AllDirectories)
            .Where(path =>
                path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var fileName = Path.GetFileName(file);
            if (fileName.StartsWith('_'))
            {
                diagnostics.Add(new MatchFileDiagnostic(
                    file,
                    "Skipped metadata file (filename starts with '_').",
                    IsError: false));
                continue;
            }

            try
            {
                results[file] = await LoadAsync(file, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                diagnostics.Add(new MatchFileDiagnostic(file, ex.Message, IsError: true));
            }
        }

        return new MatchLoadResult(results, diagnostics);
    }
}
