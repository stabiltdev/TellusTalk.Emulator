using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stabilt.TellusTalk.Emulator.Client;

internal static class ClientJson
{
    /// <summary>
    /// The levels a body the emulator takes may nest, the send object being the first: System.Text.Json's default
    /// depth.
    /// </summary>
    private const int EmulatorBodyDepth = 64;

    /// <summary>
    /// The JSON as the emulator writes it, enums included. An unknown property is ignored, so an older package reads an
    /// emulator that has only added properties.
    /// </summary>
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },

        // A message's fields stand where the send object stood, and the message list serves them under the list, its
        // messages and the message: three levels deeper than the body.
        MaxDepth = EmulatorBodyDepth + 3,
    };
}
