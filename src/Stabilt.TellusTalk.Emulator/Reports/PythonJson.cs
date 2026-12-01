using System.Globalization;
using System.Text;
using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Reports;

/// <summary>
/// A parsed JSON value as Python's <c>json.dumps</c> writes it with its defaults: <c>", "</c> and <c>": "</c> between
/// items, and every character outside printable ASCII escaped. K8's form report was seen to write <c>echo</c> so.
/// </summary>
internal static class PythonJson
{
    public static string Dumps(JsonElement value) => Dumps(value, ", ", ": ");

    /// <summary>
    /// <c>json.dumps</c> with <c>separators=(",", ":")</c>: no space after a comma or a colon, which is how the emulator
    /// writes a reply's body.
    /// </summary>
    public static string DumpsCompact(JsonElement value) => Dumps(value, ",", ":");

    private static string Dumps(JsonElement value, string itemSeparator, string keySeparator) => value.ValueKind switch
    {
        JsonValueKind.Object => Object(value, itemSeparator, keySeparator),
        JsonValueKind.Array => Array(value, itemSeparator, keySeparator),
        JsonValueKind.String => Quoted(value.GetString()!),
        JsonValueKind.Number => Number(value.GetRawText()),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => "null",
    };

    private static string Object(JsonElement value, string itemSeparator, string keySeparator)
    {
        var entries = PythonText
            .Entries(value)
            .Select(entry => Quoted(entry.Key) + keySeparator + Dumps(entry.Value, itemSeparator, keySeparator));

        return "{" + string.Join(itemSeparator, entries) + "}";
    }

    private static string Array(JsonElement value, string itemSeparator, string keySeparator)
    {
        var items = value
            .EnumerateArray()
            .Select(item => Dumps(item, itemSeparator, keySeparator));

        return "[" + string.Join(itemSeparator, items) + "]";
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
