namespace Stabilt.TellusTalk.Emulator.Replies;

/// <summary>A reply a recipient sent to a message, and what the emulator did with it.</summary>
/// <param name="MessageId">The message the reply joined.</param>
/// <param name="From">The recipient's number, as the phone sent the reply from it.</param>
/// <param name="Posts">One for each address the reply was posted to, or not posted to.</param>
internal sealed record Reply(
    string Id,
    string MessageId,
    DateTimeOffset ReceivedAt,
    string From,
    string Text,
    IReadOnlyList<ReplyPost> Posts);

/// <summary>One reply the emulator tried to post to one address.</summary>
/// <param name="Sent">Whether the reply reached the address's receiver, whatever it answered.</param>
/// <param name="Outcome">The receiver's status, or why the reply was not sent.</param>
/// <param name="FailedReason">The text a report's failure carries, applied to a post it fails, since TellusTalk's log for a failed reply post has not been seen; <c>null</c> otherwise.</param>
/// <param name="Body">What was posted, also when the receiver failed; <c>null</c> when nothing was.</param>
internal sealed record ReplyPost(
    DateTimeOffset At,
    string Target,
    bool Sent,
    string Outcome,
    string? FailedReason,
    string? Body);
