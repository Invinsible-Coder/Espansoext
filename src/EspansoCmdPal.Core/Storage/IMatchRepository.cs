using EspansoCmdPal.Core.Models;

namespace EspansoCmdPal.Core.Storage;

/// <summary>
/// Reads and atomically writes Espanso YAML match files on disk.
/// </summary>
public interface IMatchRepository
{
    Task<EspansoMatchFile> LoadAsync(string filePath, CancellationToken cancellationToken = default);

    Task SaveAsync(string filePath, EspansoMatchFile matchFile, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, EspansoMatchFile>> LoadAllFromDirectoryAsync(
        string matchDirectory,
        CancellationToken cancellationToken = default);

    Task<MatchLoadResult> LoadAllWithDiagnosticsAsync(
        string matchDirectory,
        CancellationToken cancellationToken = default);
}
