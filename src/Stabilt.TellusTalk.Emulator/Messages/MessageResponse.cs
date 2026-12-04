using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Parts;
using Stabilt.TellusTalk.Emulator.Replies;
using Stabilt.TellusTalk.Emulator.Reports;
using Stabilt.TellusTalk.Emulator.Requests;
using Stabilt.TellusTalk.Emulator.Senders;

namespace Stabilt.TellusTalk.Emulator.Messages;

/// <summary>A message as the read API serves it; tests in other repositories depend on this shape.</summary>
internal sealed record MessageResponse(
    string Id,
    string JobId,
    MessageState State,
    string? DuplicateOf,
    BlockedReason? BlockedReason,
    MessageChannel Channel,
    string To,
    string ToAsSent,
    string User,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? DueAt,
    SenderResponse? Sender,
    string Text,
    PartsResponse? Parts,
    IReadOnlyList<AddressResponse> ReportTo,
    IReadOnlyList<AddressResponse> ReplyTo,
    IReadOnlyDictionary<string, JsonElement> Fields,
    IReadOnlyList<WarningResponse> Warnings,
    IReadOnlyList<ReportAttemptResponse> Reports,
    IReadOnlyList<ReplyResponse> Replies,
    string Request,
    string RequestContentType)
{
    public static MessageResponse From(
        Message message,
        DateTimeOffset now,
        IReadOnlyList<ReportAttempt> reports,
        IReadOnlyList<Reply> replies)
    {
        var sms = message.Sms;

        return new(
            message.Id,
            message.JobId,
            message.StateAt(now),
            message.DuplicateOf,
            message.BlockedReason,
            message.To.Channel,
            message.To.Address,
            message.To.AsSent,
            message.UserName,
            message.ReceivedAt,
            message.DueAt,
            sms is null ? null : SenderResponse.From(sms.Sender),
            message.Text,
            sms is null ? null : PartsResponse.From(sms.Parts, sms.MaxParts),
            [.. message.Request.ReportTo.Select(AddressResponse.From)],
            [.. message.Request.ReplyTo.Select(AddressResponse.From)],
            message.Request.Fields,
            [.. message.Warnings.Select(WarningResponse.From)],
            [.. reports.Select(ReportAttemptResponse.From)],
            [.. replies.Select(ReplyResponse.Of)],
            message.RawRequest,
            message.RequestContentType);
    }
}

internal sealed record SenderResponse(string Shown, SenderKind Kind, string Source, bool FromAccount)
{
    public static SenderResponse From(ShownSender sender) => new(sender.Display, sender.Kind, sender.Source, sender.FromAccount);
}

internal sealed record PartsResponse(
    SmsCharacterSet CharacterSet,
    int Count,
    int Length,
    IReadOnlyList<int> Starts,
    int LeftInLastPart,
    int MaxParts)
{
    public static PartsResponse From(SmsParts parts, int maxParts) =>
        new(parts.CharacterSet, parts.Count, parts.Length, parts.Starts, parts.LeftInLastPart, maxParts);
}

internal sealed record AddressResponse(
    ReportAddressKind Kind,
    string Target,
    string? ContentType,
    IReadOnlyDictionary<string, string> Headers)
{
    public static AddressResponse From(ReportAddress address) =>
        new(address.Kind, address.Target, address.ContentType, address.Headers);
}

internal sealed record WarningResponse(string Code, string? Field, string Text)
{
    public static WarningResponse From(Warning warning) => new(warning.Code, warning.Field, warning.Text);
}

internal sealed record ReplyResponse(
    string Id,
    string MessageId,
    DateTimeOffset ReceivedAt,
    string From,
    string Text,
    IReadOnlyList<ReplyPostResponse> Posts)
{
    public static ReplyResponse Of(Reply reply) =>
        new(reply.Id, reply.MessageId, reply.ReceivedAt, reply.From, reply.Text, [.. reply.Posts.Select(ReplyPostResponse.From)]);
}

internal sealed record ReplyPostResponse(
    DateTimeOffset At,
    string Target,
    bool Sent,
    string Outcome,
    string? FailedReason,
    string? Body)
{
    public static ReplyPostResponse From(ReplyPost post) =>
        new(post.At, post.Target, post.Sent, post.Outcome, post.FailedReason, post.Body);
}

internal sealed record ReportAttemptResponse(
    DateTimeOffset At,
    ReportStatus Status,
    string Target,
    bool Sent,
    string Outcome,
    string? FailedReason)
{
    public static ReportAttemptResponse From(ReportAttempt attempt) =>
        new(attempt.At, attempt.Status, attempt.Target, attempt.Sent, attempt.Outcome, attempt.FailedReason);
}
