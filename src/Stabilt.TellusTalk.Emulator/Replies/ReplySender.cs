using Stabilt.TellusTalk.Emulator.Ids;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Reports;
using Stabilt.TellusTalk.Emulator.Requests;

namespace Stabilt.TellusTalk.Emulator.Replies;

/// <summary>
/// Joins a reply to the newest SMS its sender got from the reply number it was sent to, and posts it to that message's
/// <c>reply_to</c>. The emulator sends no e-mail, so a message without a <c>reply_to</c> address, whose replies TellusTalk
/// e-mails to the user, is recorded as not sent.
/// </summary>
internal sealed class ReplySender(MessageStore store, AddressPoster poster, TimeProvider time)
{
    private const string NotEmailed =
        "Not sent: without reply_to, TellusTalk e-mails a reply to the user's own address, and the emulator sends no e-mail.";

    /// <summary>The recorded reply, or <c>null</c> when no message can be joined.</summary>
    public async Task<Reply?> Send(string from, string to, string text, CancellationToken cancellationToken)
    {
        if (store.NewestToReplyTo(from, to) is not { } message)
        {
            return null;
        }

        var now = time.GetUtcNow();
        var id = Guid.CreateVersion1(now).ToString("N");
        var posts = message.Request.ReplyTo.Count == 0
            ? [new ReplyPost(now, message.UserName, Sent: false, NotEmailed, FailedReason: null, Body: null)]
            : await Task.WhenAll(message.Request.ReplyTo
                .Select(address => PostTo(address, message, id, from, text, now, cancellationToken)));
        var reply = new Reply(id, message.Id, now, from, text, posts);
        store.AddReply(reply);

        return reply;
    }

    private async Task<ReplyPost> PostTo(
        ReportAddress address,
        Message message,
        string id,
        string from,
        string text,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var fields = ReplyBody.For(message, id, from, text, now);
        var result = await poster.Post(address, fields, "reply", cancellationToken);

        return new ReplyPost(now, result.Target, result.Sent, result.Outcome, result.FailedReason, result.Body);
    }
}
