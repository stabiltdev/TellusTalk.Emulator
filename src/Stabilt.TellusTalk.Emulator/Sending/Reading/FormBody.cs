using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>
/// A form send body as K8 reads one. K8 turns the names that begin <c>echo_</c> into the members of <c>echo</c>, and the
/// body is decoded as the Python web framework Quart 0.19 decodes a form, with <c>urllib.parse.parse_qsl</c> over the body
/// read as UTF-8, or a multipart one with Werkzeug's decoder, and not as ASP.NET's form reader would: that reading gives
/// every answer K8 was seen to give a form.
/// </summary>
internal static class FormBody
{
    private const string EchoPrefix = "echo_";
    private const string Echo = "echo";

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static readonly Encoding Ascii = Encoding.GetEncoding(
        "us-ascii",
        EncoderFallback.ReplacementFallback,
        new DecoderReplacementFallback(Rune.ReplacementChar.ToString()));

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The fields, or null for a body K8 reads no field from, such as one that is not UTF-8.</summary>
    public static ConvertedForm? Convert(byte[] body)
    {
        string text;
        try
        {
            text = StrictUtf8.GetString(body);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }

        var pairs = text
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(Pair)
            .ToList();

        return pairs.Count == 0 ? null : new ConvertedForm(Fields(pairs), text);
    }

    /// <summary>
    /// The fields of a multipart form, or null for one K8 reads no field from. A part with a file name is no field, and
    /// Werkzeug's decoder fails a body without a boundary, one that does not end and one with a part without
    /// <c>Content-Disposition</c>, so they have none at all.
    /// </summary>
    public static async Task<ConvertedForm?> ConvertMultipart(
        byte[] body,
        string? contentType,
        CancellationToken cancellationToken)
    {
        if (!MediaTypeHeaderValue.TryParse(contentType, out var mediaType) ||
            HeaderUtilities.RemoveQuotes(mediaType.Boundary) is not { Length: > 0 } boundary)
        {
            return null;
        }

        using var stream = new MemoryStream(body);

        // Werkzeug sets no limit on a part's headers.
        var reader = new MultipartReader(boundary.ToString(), stream)
        {
            HeadersCountLimit = int.MaxValue,
            HeadersLengthLimit = int.MaxValue,
        };

        var pairs = new List<FormPair>();
        try
        {
            while (await reader.ReadNextSectionAsync(cancellationToken) is { } section)
            {
                if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition))
                {
                    return null;
                }

                if (!disposition.Name.HasValue || disposition.FileName.HasValue || disposition.FileNameStar.HasValue)
                {
                    continue;
                }

                using var value = new MemoryStream();
                await section.Body.CopyToAsync(value, cancellationToken);
                pairs.Add(Field(
                    HeaderUtilities.UnescapeAsQuotedString(disposition.Name).ToString(),
                    PartEncoding(section.ContentType).GetString(value.ToArray())));
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            return null;
        }

        return pairs.Count == 0 ? null : new ConvertedForm(Fields(pairs), Encoding.UTF8.GetString(body));
    }

    /// <summary>
    /// Werkzeug decodes a part in the charset its type names when that is one of the four it trusts, and as UTF-8
    /// otherwise, each sequence that does not decode a U+FFFD.
    /// </summary>
    private static Encoding PartEncoding(string? contentType)
    {
        var charset = MediaTypeHeaderValue.TryParse(contentType, out var type)
            ? HeaderUtilities.RemoveQuotes(type.Charset).ToString()
            : string.Empty;

        if (string.Equals(charset, "ascii", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(charset, "us-ascii", StringComparison.OrdinalIgnoreCase))
        {
            return Ascii;
        }

        return string.Equals(charset, "iso-8859-1", StringComparison.OrdinalIgnoreCase) ? Encoding.Latin1 : Encoding.UTF8;
    }

    private static FormPair Pair(string pair)
    {
        var equals = pair.IndexOf('=', StringComparison.Ordinal);
        var name = Decode(equals < 0 ? pair : pair[..equals]);
        var value = equals < 0 ? string.Empty : Decode(pair[(equals + 1)..]);

        return Field(name, value);
    }

    private static FormPair Field(string name, string value) => name.StartsWith(EchoPrefix, StringComparison.Ordinal)
        ? new FormPair(Echo, name[EchoPrefix.Length..], value)
        : new FormPair(name, null, value);

    /// <summary>
    /// A plus is a space and a percent sign with two hex digits is a byte; a run of such bytes is read as UTF-8, each
    /// sequence that does not decode a U+FFFD, as Python's <c>bytes.decode</c> with <c>errors="replace"</c> reads it. A
    /// percent sign without two hex digits stays.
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

    /// <summary>
    /// .NET's UTF-8 decoder replaces the same sequences Python's does, one U+FFFD for each longest part of a sequence
    /// that could have begun a character, as the Unicode Standard recommends.
    /// </summary>
    private static void Flush(List<byte> run, StringBuilder result)
    {
        result.Append(Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(run)));
        run.Clear();
    }

    private static JsonElement Fields(List<FormPair> pairs)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();

            // Every echo_ name is at the place of the first name that is echo or begins echo_.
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

    /// <summary>
    /// K8 made a list of <c>echo</c>'s value and the object of the <c>echo_</c> names, in that order whichever came
    /// first in the body; an <c>echo</c> given more than once lists each of its values before the object.
    /// </summary>
    private static void WriteEcho(Utf8JsonWriter writer, IGrouping<string, FormPair> pairs)
    {
        var values = pairs
            .Where(pair => pair.Member is null)
            .Select(pair => pair.Value)
            .ToList();
        if (values.Count == 0)
        {
            WriteEchoObject(writer, pairs);

            return;
        }

        writer.WriteStartArray();
        foreach (var value in values)
        {
            writer.WriteStringValue(value);
        }

        WriteEchoObject(writer, pairs);
        writer.WriteEndArray();
    }

    private static void WriteEchoObject(Utf8JsonWriter writer, IGrouping<string, FormPair> pairs)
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
