using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Stabilt.TellusTalk.Emulator.Messages;

namespace Stabilt.TellusTalk.Emulator.Reports;

/// <summary>
/// A delivery report as TellusTalk's K8 platform was seen posting one: its fields, their order and their values for a
/// delivered SMS, for one the operator could not route, for one held back as a duplicate and for a number K8 blocks.
/// TellusTalk publishes no format of its own.
/// </summary>
internal sealed record DeliveryReport(
    [property: JsonPropertyName("log_status")] string LogStatus,
    [property: JsonPropertyName("log_status_code")] int LogStatusCode,
    [property: JsonPropertyName("failed_reason")] string FailedReason,
    [property: JsonPropertyName("article_id")] string ArticleId,
    [property: JsonPropertyName("to_protocol")] string ToProtocol,
    [property: JsonPropertyName("to_address")] string? ToAddress,
    [property: JsonPropertyName("to_name")] string? ToName,
    [property: JsonPropertyName("from_address")] string FromAddress,
    [property: JsonPropertyName("from_name")] string FromName,
    [property: JsonPropertyName("subject")] string? Subject,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("html")] string Html,
    [property: JsonPropertyName("echo")] JsonElement? Echo,
    [property: JsonPropertyName("quantity")] int Quantity,
    [property: JsonPropertyName("log_uuid")] string LogUuid,
    [property: JsonPropertyName("conversation_uuid")] string ConversationUuid,
    [property: JsonPropertyName("job_uuid")] string JobUuid,
    [property: JsonPropertyName("report_time")] string? ReportTime,
    [property: JsonPropertyName("failed_details")] string? FailedDetails,
    [property: JsonPropertyName("text_linebreaksbr")] string TextLineBreaksBr,
    [property: JsonPropertyName("template_optional_line")] string TemplateOptionalLine)
{
    private static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    /// <summary>
    /// <c>quantity</c> is taken as the number of parts: TellusTalk's e-mail report for the same SMS listed
    /// "SMS Parts: 1" where the JSON report had a quantity of 1. A subject heads the report's text, and the SMS
    /// itself carries the message alone; the SMS's header is left out. An empty subject is taken as none, since K8 was
    /// not seen with one. <c>html</c>
    /// is the text as <c>text_linebreaksbr</c> writes it, also when the request has an <c>html</c> of its own. A number
    /// K8 blocks has no <c>to_address</c>, and its <c>failed_details</c> is the address as sent.
    /// </summary>
    public static DeliveryReport For(Message message, ReportStatus status, DateTimeOffset reportedAt)
    {
        var numberFault = NumberFault(message.BlockedReason);
        var details = numberFault is null
            ? $"Duplicate of message {message.DuplicateOf} sent within 5 minutes."
            : message.To.AsSent;
        var (logStatus, logStatusCode, failedReason) = status switch
        {
            ReportStatus.Delivered => ("txtDELIVERED", 22, string.Empty),
            ReportStatus.Failed => ("txtDELIVERY_FAILED", 21, "txtFAILED_REASON: txtOPERATOR_ROUTING_ERROR, None"),
            _ => ("txtBLOCKED", 1, $"txtFAILED_REASON: {numberFault ?? "txtDUPLICATE_MESSAGE"}, {details}"),
        };
        var blocked = status == ReportStatus.Blocked;
        var body = message.Request.Body;
        var sms = message.Sms!; // Only an SMS is ever reported.
        var text = string.IsNullOrEmpty(message.Request.Subject)
            ? sms.Body
            : $"{message.Request.Subject}\n\n{sms.Body}";
        var textLineBreaksBr = text.Replace("\n", "<br>\n", StringComparison.Ordinal);

        return new DeliveryReport(
            logStatus,
            logStatusCode,
            failedReason,
            "SMS_Sent",
            "SMS",
            blocked && numberFault is not null ? null : "sms:" + message.To.Address,
            null,
            "user_id:" + message.UserName,
            string.Empty,
            message.Request.Subject,
            text,
            textLineBreaksBr,
            body.Echo.ValueKind == JsonValueKind.Undefined ? null : body.Echo,
            sms.Parts.Count,
            message.Id,
            message.Id,
            message.JobId,
            blocked ? null : reportedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            blocked ? details : null,
            textLineBreaksBr,
            "--------------")
        {
            PythonReportTime = blocked
                ? null
                : reportedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'+00:00Z'", CultureInfo.InvariantCulture),
        };
    }

    /// <summary>
    /// <c>report_time</c> as K8's XML and form reports were seen to write it, Python's <c>isoformat</c> of a UTC time with
    /// a <c>Z</c> after it, where its JSON report writes the <c>Z</c> alone.
    /// </summary>
    [JsonIgnore]
    public string? PythonReportTime { get; init; }

    /// <summary>The JSON report as an element, for the other formats to write its fields in its order.</summary>
    public static JsonElement Fields(DeliveryReport report) => JsonSerializer.SerializeToElement(report, Options);

    /// <summary>K8's log code for a number it blocks, which its report names in <c>failed_reason</c>.</summary>
    private static string? NumberFault(BlockedReason? reason) => reason switch
    {
        BlockedReason.NumberNotNumeric => "txtNUMBER_NOT_NUMERIC",
        BlockedReason.NotANumber => "txtNOT_A_NUMBER",
        BlockedReason.MissingAddress => "txtMISSING_ADDRESS",
        _ => null,
    };

    public static string Json(DeliveryReport report) => JsonSerializer.Serialize(report, Options);
}
