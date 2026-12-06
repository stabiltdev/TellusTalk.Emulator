using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>
/// A form send body as K8 reads one. K8 turns the names that begin <c>echo_</c> into the members of <c>echo</c>, and its
/// own answers are Werkzeug's, so the body is decoded as Werkzeug 3.1.9 decodes a form and not as ASP.NET's form reader
/// would.
/// </summary>
internal static class FormBody
{
    private const string EchoPrefix = "echo_";
    private const string Echo = "echo";

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static ConvertedForm Convert(byte[] body)
    {
        string text;
        try
        {
            text = StrictUtf8.GetString(body);
        }
        catch (DecoderFallbackException)
        {
            // Werkzeug cannot decode the body, so the form has no fields.
            return new ConvertedForm(JsonElement.Parse("{}"), string.Empty);
        }

        var pairs = text
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(Pair)
            .ToList();

        return new ConvertedForm(Fields(pairs), text);
    }

    private static FormPair Pair(string pair)
    {
        var equals = pair.IndexOf('=', StringComparison.Ordinal);
        var name = Decode(equals < 0 ? pair : pair[..equals]);
        var value = equals < 0 ? string.Empty : Decode(pair[(equals + 1)..]);

        return name.StartsWith(EchoPrefix, StringComparison.Ordinal)
            ? new FormPair(Echo, name[EchoPrefix.Length..], value)
            : new FormPair(name, null, value);
    }

    /// <summary>
    /// A plus is a space and a percent sign with two hex digits is a byte; a run of such bytes is read as UTF-8, and a
    /// byte that is not valid is written back as its escape in upper case. A percent sign without two hex digits stays.
    /// </summary>
    private static string Decode(string component)
    {
        var result = new StringBuilder(component.Length);
        var run = new List<byte>();
        for (var index = 0; index < component.Length; index++)
        {
            var character = component[index];
            if (character == '%' && EscapedByte(component, index) is { } escaped)
            {
                run.Add(escaped);
                index += 2;
                continue;
            }

            Flush(run, result);
            result.Append(character == '+' ? ' ' : character);
        }

        Flush(run, result);

        return result.ToString();
    }

    private static byte? EscapedByte(string component, int percent)
    {
        if (percent + 2 >= component.Length)
        {
            return null;
        }

        var digits = component.AsSpan(percent + 1, 2);

        return byte.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private static void Flush(List<byte> run, StringBuilder result)
    {
        var bytes = CollectionsMarshal.AsSpan(run);
        while (!bytes.IsEmpty)
        {
            var status = Rune.DecodeFromUtf8(bytes, out var rune, out var consumed);
            if (status == OperationStatus.Done)
            {
                result.Append(rune);
            }
            else
            {
                foreach (var invalid in bytes[..consumed])
                {
                    result.Append(CultureInfo.InvariantCulture, $"%{invalid:X2}");
                }
            }

            bytes = bytes[consumed..];
        }

        run.Clear();
    }

    private static JsonElement Fields(List<FormPair> pairs)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();

            // Every echo_ name is at the place of the first name that is echo or begins echo_, and replaces echo.
            foreach (var group in pairs.GroupBy(pair => pair.Name, StringComparer.Ordinal))
            {
                writer.WritePropertyName(group.Key);
                var isEcho = string.Equals(group.Key, Echo, StringComparison.Ordinal);
                if (isEcho && group.Any(pair => pair.Member is not null))
                {
                    WriteEcho(writer, group);
                }
                else
                {
                    var values = group
                        .Select(pair => pair.Value)
                        .ToList();
                    WriteValues(writer, values);
                }
            }

            writer.WriteEndObject();
        }

        using var json = JsonDocument.Parse(buffer.WrittenMemory);

        return json.RootElement.Clone();
    }

    private static void WriteEcho(Utf8JsonWriter writer, IEnumerable<FormPair> pairs)
    {
        writer.WriteStartObject();
        foreach (var member in pairs
            .Where(pair => pair.Member is not null)
            .GroupBy(pair => pair.Member!, StringComparer.Ordinal))
        {
            writer.WritePropertyName(member.Key);
            var values = member
                .Select(pair => pair.Value)
                .ToList();
            WriteValues(writer, values);
        }

        writer.WriteEndObject();
    }

    private static void WriteValues(Utf8JsonWriter writer, List<string> values)
    {
        if (values.Count == 1)
        {
            writer.WriteStringValue(values[0]);

            return;
        }

        writer.WriteStartArray();
        foreach (var value in values)
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }

    /// <summary>
    /// A pair of the body; an <c>echo_</c> name has <c>echo</c> as its <c>Name</c> and the rest as its <c>Member</c>.
    /// </summary>
    private sealed record FormPair(string Name, string? Member, string Value);
}

/// <summary>The fields K8 reads from a form body, as JSON text values, and the body as sent.</summary>
internal sealed record ConvertedForm(JsonElement Fields, string Text);
