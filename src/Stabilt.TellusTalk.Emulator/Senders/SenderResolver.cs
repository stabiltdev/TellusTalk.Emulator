using Stabilt.TellusTalk.Emulator.Requests;

namespace Stabilt.TellusTalk.Emulator.Senders;

internal static class SenderResolver
{
    private const string AccountSource = "account";
    private const string ReplySmsSource = "replysms";
    private const string SubjectSource = "subject";
    private const string TextSource = "text";
    private const string NumberSource = "number";

    /// <summary>
    /// The source the request decides: the one it names, else the first of <c>subject</c>, <c>sms_originator_text</c> and
    /// <c>sms_originator_number</c> it holds, empty or not. Null when it holds none, so the user's Sender setting decides.
    /// </summary>
    public static string? RequestSource(SendRequest request)
    {
        if (request.OriginatorSource is { } named)
        {
            return named;
        }

        if (request.Subject is not null)
        {
            return SubjectSource;
        }

        if (request.OriginatorText is not null)
        {
            return TextSource;
        }

        return request.OriginatorNumber is not null ? NumberSource : null;
    }

    /// <summary>
    /// <c>replysms</c> shows the account's reply number whatever the user's Sender setting says. <c>text</c>, <c>number</c>
    /// and <c>subject</c> show their field, which a request that gets here holds as a string, and non-empty when it named
    /// the source; an empty one that TellusTalk chose shows the reply number instead. So does a <c>number</c> that
    /// is not <c>+</c> and digits: K8 sent the reply number for <c>Acme</c>. A name is shown as <see cref="SenderName"/>
    /// cuts it.
    /// </summary>
    public static ShownSender Resolve(SendRequest request, SenderSettings settings)
    {
        var source = RequestSource(request);
        return source switch
        {
            null => FromSetting(settings),
            ReplySmsSource => ReplyNumber(settings, ReplySmsSource),
            SubjectSource => FromField(request.Subject!, source, settings),
            TextSource => FromField(request.OriginatorText!, source, settings),
            NumberSource => PhoneNumbers.IsPlusDigits(request.OriginatorNumber!)
                ? Shown(request.OriginatorNumber!, source, fromAccount: false)
                : ReplyNumber(settings, source),
            _ => throw new InvalidOperationException($"The reader refuses the sender source '{source}'."),
        };
    }

    private static ShownSender FromSetting(SenderSettings settings) => settings.Sender switch
    {
        { Kind: SmsSenderKind.Text, Value: { } text } => Named(text, AccountSource, fromAccount: true),
        { Kind: SmsSenderKind.Number, Value: { } number } => Shown(number, AccountSource, fromAccount: true),
        { Kind: SmsSenderKind.ReplySms or SmsSenderKind.Subject } => ReplyNumber(settings, AccountSource),
        var other => throw new InvalidOperationException($"The Sender setting '{other.Kind}' has no way to be shown."),
    };

    private static ShownSender FromField(string shown, string source, SenderSettings settings) =>
        shown.Length == 0 ? ReplyNumber(settings, source) : Named(shown, source, fromAccount: false);

    /// <summary>
    /// Only a name is cut, never a number. The kind is the whole text's, so a name whose first 11 characters are
    /// <c>+</c> and digits stays a name.
    /// </summary>
    private static ShownSender Named(string text, string source, bool fromAccount) => PhoneNumbers.IsPlusDigits(text)
        ? new(text, SenderKind.Number, source, fromAccount)
        : new(SenderName.Shown(text), SenderKind.Name, source, fromAccount);

    private static ShownSender ReplyNumber(SenderSettings settings, string source) =>
        Shown(settings.ReplyNumber, source, fromAccount: true) with { IsReplyNumber = true };

    private static ShownSender Shown(string shown, string source, bool fromAccount) =>
        new(shown, PhoneNumbers.IsPlusDigits(shown) ? SenderKind.Number : SenderKind.Name, source, fromAccount);
}
