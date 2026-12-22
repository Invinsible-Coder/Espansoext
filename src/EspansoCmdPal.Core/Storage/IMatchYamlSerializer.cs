using EspansoCmdPal.Core.Models;

namespace EspansoCmdPal.Core.Storage;

/// <summary>
/// Parses and serializes Espanso YAML match files.
/// </summary>
public interface IMatchYamlSerializer
{
    EspansoMatchFile Deserialize(string yaml);

    string Serialize(EspansoMatchFile matchFile);
}
