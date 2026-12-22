using EspansoCmdPal.Core.Models;

namespace EspansoCmdPal.Core.Config;

/// <summary>
/// Resolves Espanso configuration, packages, and runtime directory paths.
/// </summary>
public interface IEspansoPathResolver
{
    Task<EspansoPaths> ResolveAsync(CancellationToken cancellationToken = default);
}
