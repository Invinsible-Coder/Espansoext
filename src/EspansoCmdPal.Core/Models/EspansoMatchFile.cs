namespace EspansoCmdPal.Core.Models;

/// <summary>
/// Represents an Espanso YAML match file.
/// Top-level keys other than <c>matches</c> (such as <c>imports</c> and <c>global_vars</c>)
/// are preserved in <see cref="ExtraProperties"/> during round-trip serialization.
/// </summary>
public sealed class EspansoMatchFile
{
    public List<EspansoMatch> Matches { get; set; } = [];

    public Dictionary<string, object?> ExtraProperties { get; set; } = new(StringComparer.Ordinal);
}
