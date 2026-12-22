namespace EspansoCmdPal.Core.Models;

/// <summary>
/// Represents a single entry in an Espanso match file's <c>matches</c> sequence.
/// Unmodeled keys (such as <c>vars</c>, <c>form</c>, <c>markdown</c>, or <c>force_mode</c>)
/// are preserved in <see cref="ExtraProperties"/> during round-trip serialization.
/// </summary>
public sealed class EspansoMatch
{
    public string? Trigger { get; set; }

    public List<string>? Triggers { get; set; }

    public string? Regex { get; set; }

    public string? Replace { get; set; }

    public string? Label { get; set; }

    public bool? Word { get; set; }

    public bool? PropagateCase { get; set; }

    public List<string>? SearchTerms { get; set; }

    public Dictionary<string, object?> ExtraProperties { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Returns all explicit text triggers defined for this match.
    /// </summary>
    public IReadOnlyList<string> GetAllTriggers()
    {
        if (Triggers is { Count: > 0 })
        {
            return Triggers;
        }

        if (!string.IsNullOrEmpty(Trigger))
        {
            return [Trigger];
        }

        return Array.Empty<string>();
    }
}
