using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Reports;

/// <summary>
/// A report as K8 was seen to write one for <c>content_type: application/x-www-form-urlencoded</c>: the fields ordered by
/// name, as Python's <c>urlencode</c> writes them, with <c>echo</c> as <c>json.dumps</c> writes it. How K8 writes an
/// <c>echo</c> other than an object of strings has not been seen.
/// </summary>
internal static class ReportForm
{
    public static string Write(DeliveryReport report)
    {
        var pairs = DeliveryReport
            .Fields(report)
            .EnumerateObject()
            .Select(field => (
                field.Name,
                Value: field.NameEquals("report_time") ? report.PythonReportTime : Text(field.Value)))
            .OrderBy(pair => pair.Name, StringComparer.Ordinal)
            .Select(pair => $"{QuotePlus(pair.Name)}={QuotePlus(pair.Value ?? string.Empty)}");

        return string.Join('&', pairs);
    }

    /// <summary>An object or a list as <c>json.dumps</c> writes it, and any other value as Python's <c>str()</c>.</summary>
    private static string? Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.Object or JsonValueKind.Array => PythonJson.Dumps(value),
        _ => PythonText.Of(value),
    };

    /// <summary>Python's <c>quote_plus</c>: every character but letters, digits and <c>_.-~</c> escaped as UTF-8, and a space as <c>+</c>.</summary>
    private static string QuotePlus(string value) => Uri
        .EscapeDataString(value)
        .Replace("%20", "+", StringComparison.Ordinal);
}
