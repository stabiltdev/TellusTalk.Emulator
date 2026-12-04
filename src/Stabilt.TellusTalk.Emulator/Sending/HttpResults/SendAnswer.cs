using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Reports;

namespace Stabilt.TellusTalk.Emulator.Sending.HttpResults;

/// <summary>
/// K8 was seen to write a list of one object as one element holding its fields in XML, and as one pair of its
/// <c>json.dumps</c> in a form; how it writes a list of several was not seen, so each object gets an element or a pair.
/// </summary>
internal static class SendAnswer
{
    /// <summary>
    /// K8 writes the <c>+</c> of a number as it is, which the default encoder escapes as HTML-sensitive; a JSON
    /// answer is never read as HTML.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Write(SendResponse response, AnswerFormat format) => format switch
    {
        AnswerFormat.Json => JsonSerializer.Serialize(response, Options),
        AnswerFormat.Xml => Xml(JsonSerializer.SerializeToElement(response, Options)),
        AnswerFormat.Form => Form(JsonSerializer.SerializeToElement(response, Options)),
        _ => throw new InvalidOperationException($"No writer for the answer format '{format}'."),
    };

    private static string Xml(JsonElement answer)
    {
        var xml = new StringBuilder("<root>");
        foreach (var member in answer.EnumerateObject())
        {
            foreach (var item in Items(member.Value))
            {
                Element(xml, member.Name, item);
            }
        }

        return ReportXml.Ascii(xml
            .Append("</root>")
            .ToString());
    }

    private static void Element(StringBuilder xml, string name, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            ReportXml.Text(xml, name, value.ValueKind == JsonValueKind.Number ? value.GetRawText() : value.GetString());
            return;
        }

        xml.Append(CultureInfo.InvariantCulture, $"<{name}>");
        foreach (var field in value.EnumerateObject())
        {
            Element(xml, field.Name, field.Value);
        }

        xml.Append(CultureInfo.InvariantCulture, $"</{name}>");
    }

    private static string Form(JsonElement answer)
    {
        var pairs = answer
            .EnumerateObject()
            .OrderBy(member => member.Name, StringComparer.Ordinal)
            .SelectMany(member => Items(member.Value), (member, item) => (member.Name, Value: FormText(item)))
            .Select(pair => $"{ReportForm.QuotePlus(pair.Name)}={ReportForm.QuotePlus(pair.Value)}");

        return string.Join('&', pairs);
    }

    private static string FormText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => PythonJson.Dumps(value),
        JsonValueKind.Number => value.GetRawText(),
        _ => value.GetString()!,
    };

    private static IEnumerable<JsonElement> Items(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => value.EnumerateArray(),
        _ => [value],
    };
}
