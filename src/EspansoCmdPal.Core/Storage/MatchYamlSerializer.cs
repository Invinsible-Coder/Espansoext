using System.Globalization;
using EspansoCmdPal.Core.Models;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;

namespace EspansoCmdPal.Core.Storage;

/// <summary>
/// Serializes and deserializes Espanso YAML match files using YamlDotNet's representation model
/// so unknown top-level and per-match fields survive round-tripping with their types preserved.
/// </summary>
public sealed class MatchYamlSerializer : IMatchYamlSerializer
{
    private static readonly HashSet<string> ReservedPlainLiterals = new(StringComparer.OrdinalIgnoreCase)
    {
        "true", "false", "null", "~", "y", "n", "yes", "no", "on", "off", ".nan", ".inf", "+.inf", "-.inf"
    };

    private static readonly char[] LeadingIndicatorChars =
    [
        '-', '?', ':', ',', '[', ']', '{', '}', '#', '&', '*', '!', '|', '>', '\'', '"', '%', '@', '`'
    ];

    public EspansoMatchFile Deserialize(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);

        if (string.IsNullOrWhiteSpace(yaml.TrimStart('\uFEFF')))
        {
            return new EspansoMatchFile();
        }

        var stream = new YamlStream();
        try
        {
            using var reader = new StringReader(yaml);
            stream.Load(reader);
        }
        catch (YamlException ex)
        {
            throw new InvalidDataException($"Failed to parse Espanso match YAML: {ex.Message}", ex);
        }

        if (stream.Documents.Count == 0)
        {
            return new EspansoMatchFile();
        }

        var rootNode = stream.Documents[0].RootNode;
        if (rootNode is YamlScalarNode scalar && IsNullPlainScalar(scalar))
        {
            return new EspansoMatchFile();
        }

        if (rootNode is not YamlMappingNode rootMapping)
        {
            throw new InvalidDataException("Espanso match file root must be a YAML mapping.");
        }

        var result = new EspansoMatchFile();

        foreach (var (keyNode, valueNode) in rootMapping.Children)
        {
            var key = ReadKey(keyNode);
            if (key.Equals("matches", StringComparison.Ordinal))
            {
                result.Matches = ParseMatchesSequence(valueNode);
            }
            else
            {
                result.ExtraProperties[key] = ConvertFromYamlNode(valueNode);
            }
        }

        return result;
    }

    public string Serialize(EspansoMatchFile matchFile)
    {
        ArgumentNullException.ThrowIfNull(matchFile);

        var root = new YamlMappingNode();

        foreach (var (key, value) in matchFile.ExtraProperties)
        {
            if (key.Equals("matches", StringComparison.Ordinal))
            {
                continue;
            }

            root.Add(CreateKeyNode(key), ConvertToYamlNode(value));
        }

        var matchesNode = new YamlSequenceNode();
        foreach (var match in matchFile.Matches)
        {
            matchesNode.Add(BuildMatchNode(match));
        }

        root.Add(CreateKeyNode("matches"), matchesNode);

        using var writer = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        var emitter = new Emitter(writer);
        emitter.Emit(new StreamStart());
        emitter.Emit(new DocumentStart(version: null, tags: null, isImplicit: true));
        EmitNode(emitter, root);
        emitter.Emit(new DocumentEnd(isImplicit: true));
        emitter.Emit(new StreamEnd());

        return writer.ToString();
    }

    private static List<EspansoMatch> ParseMatchesSequence(YamlNode node)
    {
        if (node is YamlScalarNode scalar && IsNullPlainScalar(scalar))
        {
            return [];
        }

        if (node is not YamlSequenceNode sequence)
        {
            throw new InvalidDataException("The 'matches' property must be a YAML sequence.");
        }

        var matches = new List<EspansoMatch>(sequence.Children.Count);
        foreach (var item in sequence.Children)
        {
            if (item is not YamlMappingNode mapping)
            {
                throw new InvalidDataException("Each entry in 'matches' must be a YAML mapping.");
            }

            matches.Add(ParseMatch(mapping));
        }

        return matches;
    }

    private static EspansoMatch ParseMatch(YamlMappingNode mapping)
    {
        var match = new EspansoMatch();

        foreach (var (keyNode, valueNode) in mapping.Children)
        {
            var key = ReadKey(keyNode);
            switch (key)
            {
                case "trigger":
                    match.Trigger = ReadString(valueNode, key);
                    break;
                case "triggers":
                    match.Triggers = ReadStringList(valueNode, key);
                    break;
                case "regex":
                    match.Regex = ReadString(valueNode, key);
                    break;
                case "replace":
                    match.Replace = ReadString(valueNode, key);
                    break;
                case "label":
                    match.Label = ReadString(valueNode, key);
                    break;
                case "word":
                    match.Word = ReadBoolean(valueNode, key);
                    break;
                case "propagate_case":
                    match.PropagateCase = ReadBoolean(valueNode, key);
                    break;
                case "search_terms":
                    match.SearchTerms = ReadStringList(valueNode, key);
                    break;
                default:
                    match.ExtraProperties[key] = ConvertFromYamlNode(valueNode);
                    break;
            }
        }

        return match;
    }

    private static YamlMappingNode BuildMatchNode(EspansoMatch match)
    {
        var node = new YamlMappingNode();

        if (match.Trigger is not null)
        {
            node.Add(CreateKeyNode("trigger"), CreateStringNode(match.Trigger));
        }

        if (match.Triggers is not null)
        {
            var triggersNode = new YamlSequenceNode();
            foreach (var trigger in match.Triggers)
            {
                triggersNode.Add(CreateStringNode(trigger));
            }

            node.Add(CreateKeyNode("triggers"), triggersNode);
        }

        if (match.Regex is not null)
        {
            node.Add(CreateKeyNode("regex"), CreateStringNode(match.Regex));
        }

        if (match.Replace is not null)
        {
            node.Add(CreateKeyNode("replace"), CreateStringNode(match.Replace));
        }

        if (match.Label is not null)
        {
            node.Add(CreateKeyNode("label"), CreateStringNode(match.Label));
        }

        if (match.Word.HasValue)
        {
            node.Add(CreateKeyNode("word"), CreateBooleanNode(match.Word.Value));
        }

        if (match.PropagateCase.HasValue)
        {
            node.Add(CreateKeyNode("propagate_case"), CreateBooleanNode(match.PropagateCase.Value));
        }

        if (match.SearchTerms is not null)
        {
            var termsNode = new YamlSequenceNode();
            foreach (var term in match.SearchTerms)
            {
                termsNode.Add(CreateStringNode(term));
            }

            node.Add(CreateKeyNode("search_terms"), termsNode);
        }

        foreach (var (key, value) in match.ExtraProperties)
        {
            node.Add(CreateKeyNode(key), ConvertToYamlNode(value));
        }

        return node;
    }

    private static string ReadKey(YamlNode keyNode)
    {
        if (keyNode is YamlScalarNode scalar && scalar.Value is not null)
        {
            return scalar.Value;
        }

        throw new InvalidDataException("YAML mapping keys must be non-null scalars.");
    }

    private static string? ReadString(YamlNode node, string fieldName)
    {
        if (node is YamlScalarNode scalar)
        {
            return IsNullPlainScalar(scalar) ? null : scalar.Value ?? string.Empty;
        }

        throw new InvalidDataException($"Field '{fieldName}' must be a scalar string.");
    }

    private static List<string>? ReadStringList(YamlNode node, string fieldName)
    {
        if (node is YamlScalarNode scalar && IsNullPlainScalar(scalar))
        {
            return null;
        }

        if (node is not YamlSequenceNode sequence)
        {
            throw new InvalidDataException($"Field '{fieldName}' must be a sequence of strings.");
        }

        var items = new List<string>(sequence.Children.Count);
        foreach (var item in sequence.Children)
        {
            if (item is not YamlScalarNode itemScalar)
            {
                throw new InvalidDataException($"Items in '{fieldName}' must be scalar strings.");
            }

            items.Add(itemScalar.Value ?? string.Empty);
        }

        return items;
    }

    private static bool? ReadBoolean(YamlNode node, string fieldName)
    {
        if (node is YamlScalarNode scalar)
        {
            if (IsNullPlainScalar(scalar))
            {
                return null;
            }

            if (bool.TryParse(scalar.Value, out var value))
            {
                return value;
            }
        }

        throw new InvalidDataException($"Field '{fieldName}' must be a boolean.");
    }

    private static object? ConvertFromYamlNode(YamlNode node) => node switch
    {
        YamlScalarNode scalar => ConvertScalar(scalar),
        YamlSequenceNode sequence => sequence.Children.Select(ConvertFromYamlNode).ToList(),
        YamlMappingNode mapping => ConvertMapping(mapping),
        _ => throw new InvalidDataException($"Unsupported YAML node type: {node.GetType().Name}.")
    };

    private static Dictionary<string, object?> ConvertMapping(YamlMappingNode mapping)
    {
        var dictionary = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (keyNode, valueNode) in mapping.Children)
        {
            dictionary[ReadKey(keyNode)] = ConvertFromYamlNode(valueNode);
        }

        return dictionary;
    }

    private static object? ConvertScalar(YamlScalarNode scalar)
    {
        if (scalar.Style != ScalarStyle.Plain)
        {
            return scalar.Value ?? string.Empty;
        }

        var value = scalar.Value;
        if (IsNullPlainScalar(scalar))
        {
            return null;
        }

        if (value is "true" or "True" or "TRUE")
        {
            return true;
        }

        if (value is "false" or "False" or "FALSE")
        {
            return false;
        }

        if (long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var intValue))
        {
            return intValue;
        }

        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var doubleValue)
            && !double.IsNaN(doubleValue)
            && !double.IsInfinity(doubleValue))
        {
            return doubleValue;
        }

        return value ?? string.Empty;
    }

    private static YamlNode ConvertToYamlNode(object? value) => value switch
    {
        null => new YamlScalarNode("null") { Style = ScalarStyle.Plain },
        bool b => CreateBooleanNode(b),
        sbyte or byte or short or ushort or int or uint or long or ulong =>
            new YamlScalarNode(Convert.ToString(value, CultureInfo.InvariantCulture)) { Style = ScalarStyle.Plain },
        float or double or decimal =>
            new YamlScalarNode(Convert.ToString(value, CultureInfo.InvariantCulture)) { Style = ScalarStyle.Plain },
        string s => CreateStringNode(s),
        IDictionary<string, object?> dict => CreateMappingNode(dict),
        System.Collections.IDictionary nonGenericDict => CreateMappingNodeFromNonGeneric(nonGenericDict),
        IEnumerable<object?> list => CreateSequenceNode(list),
        System.Collections.IEnumerable nonGenericList => CreateSequenceNodeFromNonGeneric(nonGenericList),
        _ => CreateStringNode(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty)
    };

    private static YamlMappingNode CreateMappingNode(IDictionary<string, object?> dict)
    {
        var mapping = new YamlMappingNode();
        foreach (var (k, v) in dict)
        {
            mapping.Add(CreateKeyNode(k), ConvertToYamlNode(v));
        }

        return mapping;
    }

    private static YamlMappingNode CreateMappingNodeFromNonGeneric(System.Collections.IDictionary dict)
    {
        var mapping = new YamlMappingNode();
        foreach (System.Collections.DictionaryEntry entry in dict)
        {
            var key = Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? string.Empty;
            mapping.Add(CreateKeyNode(key), ConvertToYamlNode(entry.Value));
        }

        return mapping;
    }

    private static YamlSequenceNode CreateSequenceNode(IEnumerable<object?> items)
    {
        var sequence = new YamlSequenceNode();
        foreach (var item in items)
        {
            sequence.Add(ConvertToYamlNode(item));
        }

        return sequence;
    }

    private static YamlSequenceNode CreateSequenceNodeFromNonGeneric(System.Collections.IEnumerable items)
    {
        var sequence = new YamlSequenceNode();
        foreach (var item in items)
        {
            sequence.Add(ConvertToYamlNode(item));
        }

        return sequence;
    }

    private static YamlScalarNode CreateKeyNode(string key) =>
        new(key) { Style = NeedsQuoting(key) ? ScalarStyle.DoubleQuoted : ScalarStyle.Plain };

    private static YamlScalarNode CreateBooleanNode(bool value) =>
        new(value ? "true" : "false") { Style = ScalarStyle.Plain };

    private static YamlScalarNode CreateStringNode(string value)
    {
        if (value.Contains('\n'))
        {
            var style = !value.Contains('\r') && !char.IsWhiteSpace(value[0])
                ? ScalarStyle.Literal
                : ScalarStyle.DoubleQuoted;
            return new YamlScalarNode(value) { Style = style };
        }

        return new YamlScalarNode(value)
        {
            Style = NeedsQuoting(value) ? ScalarStyle.DoubleQuoted : ScalarStyle.Plain
        };
    }

    private static bool NeedsQuoting(string value)
    {
        if (value.Length == 0)
        {
            return true;
        }

        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]))
        {
            return true;
        }

        if (ReservedPlainLiterals.Contains(value))
        {
            return true;
        }

        if (Array.IndexOf(LeadingIndicatorChars, value[0]) >= 0)
        {
            return true;
        }

        if (value.Contains(": ", StringComparison.Ordinal) ||
            value.Contains(" #", StringComparison.Ordinal) ||
            value.EndsWith(':'))
        {
            return true;
        }

        if (long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _) ||
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
        {
            return true;
        }

        return false;
    }

    private static bool IsNullPlainScalar(YamlScalarNode scalar) =>
        scalar.Style == ScalarStyle.Plain &&
        (string.IsNullOrEmpty(scalar.Value) ||
         scalar.Value.Equals("null", StringComparison.OrdinalIgnoreCase) ||
         scalar.Value == "~");

    private static void EmitNode(IEmitter emitter, YamlNode node)
    {
        switch (node)
        {
            case YamlScalarNode scalar:
                var style = scalar.Style == ScalarStyle.Any ? ScalarStyle.Plain : scalar.Style;
                var isPlain = style == ScalarStyle.Plain;
                emitter.Emit(new Scalar(
                    AnchorName.Empty,
                    TagName.Empty,
                    scalar.Value ?? string.Empty,
                    style,
                    isPlainImplicit: isPlain,
                    isQuotedImplicit: !isPlain));
                break;

            case YamlSequenceNode sequence:
                emitter.Emit(new SequenceStart(AnchorName.Empty, TagName.Empty, isImplicit: true, sequence.Style));
                foreach (var child in sequence.Children)
                {
                    EmitNode(emitter, child);
                }

                emitter.Emit(new SequenceEnd());
                break;

            case YamlMappingNode mapping:
                emitter.Emit(new MappingStart(AnchorName.Empty, TagName.Empty, isImplicit: true, mapping.Style));
                foreach (var (key, value) in mapping.Children)
                {
                    EmitNode(emitter, key);
                    EmitNode(emitter, value);
                }

                emitter.Emit(new MappingEnd());
                break;

            default:
                throw new InvalidDataException($"Unsupported YAML node type during emission: {node.GetType().Name}.");
        }
    }
}
