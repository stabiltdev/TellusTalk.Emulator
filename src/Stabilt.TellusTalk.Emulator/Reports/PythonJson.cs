using System.Globalization;
using System.Text;
using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Reports;

/// <summary>
/// A parsed JSON value as Python's <c>json.dumps</c> writes it with its defaults: <c>", "</c> and <c>": "</c> between
/// items, and every character outside printable ASCII escaped. K8 was seen to write its JSON reports and replies so, and
/// <c>echo</c> in its form report.
/// </summary>
internal static class PythonJson
{
    public static string Dumps(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => Object(value),
        JsonValueKind.Array => Array(value),
        JsonValueKind.String => Quoted(value.GetString()!),
        JsonValueKind.Number => Number(value.GetRawText()),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => "null",
    };

    private static string Object(JsonElement value)
    {
        var entries = PythonText
            .Entries(value)
            .Select(entry => Quoted(entry.Key) + ": " + Dumps(entry.Value));

        return "{" + string.Join(", ", entries) + "}";
    }

    private static string Array(JsonElement value)
    {
        var items = value
            .EnumerateArray()
            .Select(Dumps);

        return "[" + string.Join(", ", items) + "]";
    }

    /// <summary>Python's <c>json</c> reads a number too large for a double as infinity, which <c>json.dumps</c> writes as <c>Infinity</c>.</summary>
    private static string Number(string raw) => PythonText.Number(raw) switch
    {
        "inf" => "Infinity",
        "-inf" => "-Infinity",
        var number => number,
    };

    /// <summary>Each UTF-16 unit is escaped alone, so a character outside the BMP comes out as its surrogate pair, as in Python.</summary>
    private static string Quoted(string value)
    {
        var json = new StringBuilder("\"");
        foreach (var c in value)
        {
            var escaped = c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\b' => "\\b",
                '\f' => "\\f",
                >= ' ' and <= '~' => null,
                _ => string.Create(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}"),
            };

            if (escaped is null)
            {
                json.Append(c);
            }
            else
            {
                json.Append(escaped);
            }
        }

        return json
            .Append('"')
            .ToString();
    }
}
