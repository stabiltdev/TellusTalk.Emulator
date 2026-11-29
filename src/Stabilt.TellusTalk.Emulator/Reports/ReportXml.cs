using System.Globalization;
using System.Text;
using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Reports;

/// <summary>
/// A report as K8 was seen to write one for <c>content_type: application/xml</c>. Its empty element, <c>&lt;to_name /&gt;</c>
/// with a space, is how Python's ElementTree writes one, so the rest is written as ElementTree's <c>tostring</c> writes
/// it by default, characters outside ASCII as references such as <c>&amp;#229;</c> included. A value that is not a
/// string goes in as Python's <c>str()</c>, a choice of the emulator's own, since ElementTree takes text alone. How K8
/// writes an <c>echo</c> beyond an object of strings has not been seen.
/// </summary>
internal static class ReportXml
{
    public static string Write(DeliveryReport report)
    {
        var xml = new StringBuilder("<root>");
        foreach (var field in DeliveryReport.Fields(report).EnumerateObject())
        {
            if (field.NameEquals("report_time"))
            {
                Text(xml, field.Name, report.PythonReportTime);
            }
            else
            {
                Element(xml, field.Name, field.Value);
            }
        }

        return Ascii(xml
            .Append("</root>")
            .ToString());
    }

    /// <summary>
    /// ElementTree's default encoding is US-ASCII with each other character replaced by a decimal reference to its code
    /// point, names included. A lone surrogate, which Python's <c>json</c> can read from an escape, is referred to alone.
    /// </summary>
    private static string Ascii(string xml)
    {
        var ascii = new StringBuilder(xml.Length);
        for (var index = 0; index < xml.Length;)
        {
            if (char.IsAscii(xml[index]))
            {
                ascii.Append(xml[index]);
                index++;
            }
            else if (Rune.TryGetRuneAt(xml, index, out var rune))
            {
                ascii.Append(CultureInfo.InvariantCulture, $"&#{rune.Value};");
                index += rune.Utf16SequenceLength;
            }
            else
            {
                ascii.Append(CultureInfo.InvariantCulture, $"&#{(int)xml[index]};");
                index++;
            }
        }

        return ascii.ToString();
    }

    /// <summary>An object as elements of its own, and any other value as the text Python's <c>str()</c> gives it.</summary>
    private static void Element(StringBuilder xml, string name, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            Text(xml, name, null);
            return;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            Text(xml, name, PythonText.Of(value));
            return;
        }

        var entries = PythonText.Entries(value);
        if (entries.Count == 0)
        {
            Text(xml, name, null);
            return;
        }

        xml.Append(CultureInfo.InvariantCulture, $"<{name}>");
        foreach (var entry in entries)
        {
            Element(xml, entry.Key, entry.Value);
        }

        xml.Append(CultureInfo.InvariantCulture, $"</{name}>");
    }

    /// <summary>ElementTree escapes nothing but <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> in an element's text.</summary>
    private static void Text(StringBuilder xml, string name, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            xml.Append(CultureInfo.InvariantCulture, $"<{name} />");
            return;
        }

        var escaped = text
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);

        xml.Append(CultureInfo.InvariantCulture, $"<{name}>{escaped}</{name}>");
    }
}
