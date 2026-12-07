using System.Text.Json;

namespace Stabilt.TellusTalk.Emulator.Requests;

internal sealed record SendRequest
{
    public required IReadOnlyList<Recipient> Recipients { get; init; }

    public string? Text { get; init; }

    public string? Subject { get; init; }

    public string? Header { get; init; }

    public string? OriginatorSource { get; init; }

    public string? OriginatorText { get; init; }

    public string? OriginatorNumber { get; init; }

    public string? CharacterSet { get; init; }

    public int? MaxParts { get; init; }

    /// <summary>How many seconds the SMS stays valid, as K8 reads <c>sms_validity_time</c>.</summary>
    public int? ValidityTime { get; init; }

    public string? Udh { get; init; }

    public bool SingleThread { get; init; }

    public bool Flash { get; init; }

    public string? ScheduledSendTime { get; init; }

    public IReadOnlyList<ReportAddress> ReportTo { get; init; } = [];

    /// <summary>Each <c>report_to</c> as sent that is none of the kinds <see cref="ReportAddress"/> reads.</summary>
    public IReadOnlyList<string> InvalidReportTo { get; init; } = [];

    public IReadOnlyList<ReportAddress> ReplyTo { get; init; } = [];

    /// <summary>Each <c>reply_to</c> as sent that is none of the kinds <see cref="ReportAddress"/> reads.</summary>
    public IReadOnlyList<string> InvalidReplyTo { get; init; } = [];

    public required SendRequestBody Body { get; init; }

    /// <summary>Every top-level member as sent and in the order it arrived, unknown ones included: what is shown as sent.</summary>
    public required IReadOnlyDictionary<string, JsonElement> Fields { get; init; }

    /// <summary>The warnings every message of the request carries.</summary>
    public required IReadOnlyList<Warning> Warnings { get; init; }

    /// <summary>The warnings about the request as an SMS, which only its SMS messages carry.</summary>
    public IReadOnlyList<Warning> SmsWarnings { get; init; } = [];
}
