using System.Text.Json;

namespace Stabilt.TellusTalk.Emulator.Client;

/// <summary>A message the emulator caught, as its read API serves it.</summary>
public sealed record CaughtMessage
{
    public string Id { get; init; } = string.Empty;

    public string JobId { get; init; } = string.Empty;

    public MessageState State { get; init; }

    public string? DuplicateOf { get; init; }

    /// <summary>Why the message was not sent; <c>null</c> for a message that went out.</summary>
    public BlockedReason? BlockedReason { get; init; }

    public MessageChannel Channel { get; init; }

    public string To { get; init; } = string.Empty;

    public string ToAsSent { get; init; } = string.Empty;

    public string User { get; init; } = string.Empty;

    public DateTimeOffset ReceivedAt { get; init; }

    public DateTimeOffset? DueAt { get; init; }

    /// <summary><c>null</c> for a message on another channel than SMS.</summary>
    public ShownSender? Sender { get; init; }

    public string Text { get; init; } = string.Empty;

    /// <summary><c>null</c> for a message on another channel than SMS.</summary>
    public SmsParts? Parts { get; init; }

    public IReadOnlyList<ReportAddress> ReportTo { get; init; } = [];

    public IReadOnlyList<ReportAddress> ReplyTo { get; init; } = [];

    /// <summary>
    /// The request's fields as TellusTalk read them: as they arrived in JSON, unknown ones and wrong JSON types
    /// included, and as strings, lists and objects from an XML or form body.
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement> Fields { get; init; } = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

    public IReadOnlyList<MessageWarning> Warnings { get; init; } = [];

    public IReadOnlyList<ReportAttempt> Reports { get; init; } = [];

    public IReadOnlyList<CaughtReply> Replies { get; init; } = [];

    /// <summary>The request's body as it arrived, an XML body decoded and a form with its escapes as written.</summary>
    public string Request { get; init; } = string.Empty;

    /// <summary>The request's Content-Type header as sent.</summary>
    public string RequestContentType { get; init; } = string.Empty;
}

/// <summary>The sender as the recipient's phone shows it.</summary>
public sealed record ShownSender
{
    public string Shown { get; init; } = string.Empty;

    public SenderKind Kind { get; init; }

    /// <summary>The request's field the sender came from, <c>replysms</c>, <c>text</c>, <c>number</c> or <c>subject</c>, or <c>account</c>.</summary>
    public string Source { get; init; } = string.Empty;

    public bool FromAccount { get; init; }
}

public sealed record SmsParts
{
    public SmsCharacterSet CharacterSet { get; init; }

    public int Count { get; init; }

    public int Length { get; init; }

    public IReadOnlyList<int> Starts { get; init; } = [];

    public int LeftInLastPart { get; init; }

    public int MaxParts { get; init; }
}

/// <summary>An address a request names for its delivery reports or its replies.</summary>
public sealed record ReportAddress
{
    public ReportAddressKind Kind { get; init; }

    public string Target { get; init; } = string.Empty;

    public string? ContentType { get; init; }

    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
}

public sealed record MessageWarning
{
    public string Code { get; init; } = string.Empty;

    public string? Field { get; init; }

    public string Text { get; init; } = string.Empty;
}

public sealed record ReportAttempt
{
    public DateTimeOffset At { get; init; }

    public ReportStatus Status { get; init; }

    public string Target { get; init; } = string.Empty;

    public bool Sent { get; init; }

    public string Outcome { get; init; } = string.Empty;

    /// <summary>
    /// The <c>failed_reason</c> TellusTalk's log gives a report it fails, where its text has been seen; <c>null</c>
    /// otherwise.
    /// </summary>
    public string? FailedReason { get; init; }
}

/// <summary>A reply a recipient sent to a message, and what the emulator did with it.</summary>
public sealed record CaughtReply
{
    public string Id { get; init; } = string.Empty;

    /// <summary>The message the reply joined.</summary>
    public string MessageId { get; init; } = string.Empty;

    public DateTimeOffset ReceivedAt { get; init; }

    /// <summary>The recipient's number, as the phone sent the reply from it.</summary>
    public string From { get; init; } = string.Empty;

    public string Text { get; init; } = string.Empty;

    /// <summary>One for each address the reply was posted to, or not posted to.</summary>
    public IReadOnlyList<ReplyPost> Posts { get; init; } = [];
}

public sealed record ReplyPost
{
    public DateTimeOffset At { get; init; }

    public string Target { get; init; } = string.Empty;

    /// <summary>Whether the reply reached the address's receiver, whatever it answered.</summary>
    public bool Sent { get; init; }

    /// <summary>The receiver's status, or why the reply was not sent.</summary>
    public string Outcome { get; init; } = string.Empty;

    /// <summary>
    /// The text a report's failure carries, applied to a post it fails, since TellusTalk's log for a failed reply post
    /// has not been seen; <c>null</c> otherwise.
    /// </summary>
    public string? FailedReason { get; init; }

    /// <summary>What was posted, also when the receiver failed; <c>null</c> when nothing was.</summary>
    public string? Body { get; init; }
}
