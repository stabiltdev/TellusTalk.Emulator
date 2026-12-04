using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>
/// K8 validates a body as an object or a list of objects before it reads a send from it, and refuses any other with
/// errors in the form of pydantic, a Python validator, as K8 was seen to write them: one for each of the two it tried,
/// and in place of the list's, one for each item that is no object.
/// </summary>
internal static class BodyValidation
{
    private const string Dictionary = "dict[any,any]";
    private const string List = "list[dict[any,any]]";

    /// <summary>K8 writes the <c>+</c> of a number and the <c>&lt;</c> of an excluded input as they are.</summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,

        // The errors' list and an error hold the body as an input: two levels deeper than the body.
        MaxDepth = SendRequestReader.MaxDepth + 2,
    };

    /// <summary>The errors, or null for an object or a list of objects only, which K8 takes.</summary>
    public static string? Errors(JsonElement body)
    {
        if (body.ValueKind == JsonValueKind.Object)
        {
            return null;
        }

        if (body.ValueKind != JsonValueKind.Array)
        {
            return Write([NotADictionary([Dictionary], body), NotAList(body)]);
        }

        var items = body
            .EnumerateArray()
            .Select((item, index) => (Item: item, Index: index))
            .Where(entry => entry.Item.ValueKind != JsonValueKind.Object)
            .Select(entry => NotADictionary([List, entry.Index], entry.Item))
            .ToList();

        return items.Count == 0 ? null : Write([NotADictionary([Dictionary], body), .. items]);
    }

    /// <summary>K8 hands the validator the bytes of a body it does not parse, and leaves them out of the errors.</summary>
    public static string Bytes(int length)
    {
        var excluded = $"<Excluded bytes:len={length}>";

        return Write([NotADictionary([Dictionary], excluded), NotAList(excluded)]);
    }

    private static Error NotADictionary(object[] location, object input) =>
        new("dict_type", location, "Input should be a valid dictionary", input);

    private static Error NotAList(object input) => new("list_type", [List], "Input should be a valid list", input);

    private static string Write(List<Error> errors) => JsonSerializer.Serialize(errors, Options);

    private sealed record Error(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("loc")] object[] Location,
        [property: JsonPropertyName("msg")] string Message,
        [property: JsonPropertyName("input")] object Input);
}
