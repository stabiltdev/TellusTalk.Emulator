using Microsoft.Extensions.Options;
using Stabilt.TellusTalk.Emulator.Ids;
using Stabilt.TellusTalk.Emulator.Parts;
using Stabilt.TellusTalk.Emulator.Requests;
using Stabilt.TellusTalk.Emulator.Senders;

namespace Stabilt.TellusTalk.Emulator.Messages;

internal sealed class MessageFactory(TimeProvider time, IOptions<EmulatorOptions> options)
{
    private readonly SenderSettings _senderSettings = SenderSettings.From(options.Value);

    /// <summary>K8 was seen to let a request's <c>sms_max_parts</c> hold over the user's setting either way.</summary>
    private readonly int _userMaxParts = options.Value.SmsMaxParts;

    /// <summary>One job for a body's requests: a send object's, or each of a list's, in its order.</summary>
    public SendJob Create(
        IReadOnlyList<SendRequest> requests,
        string userName,
        string rawRequest,
        string requestContentType)
    {
        var now = time.GetUtcNow();
        var jobId = Guid.CreateVersion1(now).ToString("N");
        var size = requests.Sum(request => request.Recipients.Count);
        var messages = requests
            .SelectMany(request => CreateMessages(
                request,
                jobId,
                size == 1,
                userName,
                now,
                rawRequest,
                requestContentType))
            .ToList();

        return new SendJob(jobId, size, messages);
    }

    private List<Message> CreateMessages(
        SendRequest request,
        string jobId,
        bool single,
        string userName,
        DateTimeOffset now,
        string rawRequest,
        string requestContentType)
    {
        var (text, sms, smsWarnings) = CreateSms(request);

        var dueAt = request.ScheduledSendTime is { } scheduled && ScheduledTime.TryParse(scheduled, out var due) && due > now
            ? due.ToUniversalTime()
            : (DateTimeOffset?)null;

        return request.Recipients
            .Select(recipient =>
            {
                var isSms = recipient.Channel == MessageChannel.Sms;

                return new Message(
                    single ? jobId : Guid.CreateVersion1(now).ToString("N"),
                    jobId,
                    recipient,
                    userName,
                    now,
                    dueAt,
                    // sms_header was not observed outside SMS.
                    isSms ? text : request.Text ?? string.Empty,
                    isSms ? sms : null,
                    request,
                    isSms ? smsWarnings : request.Warnings,
                    rawRequest,
                    requestContentType)
                {
                    BlockedReason = recipient.Invalid switch
                    {
                        null => null,
                        InvalidNumber.Missing => BlockedReason.MissingAddress,
                        InvalidNumber.NotANumber => BlockedReason.NotANumber,
                        InvalidNumber.NotNumeric => BlockedReason.NumberNotNumeric,
                        _ => throw new InvalidOperationException(
                            $"No blocked reason for the invalid number '{recipient.Invalid}'."),
                    },
                };
            })
            .ToList();
    }

    /// <summary>What the request's SMS recipients share: the text as the phone shows it, the SMS part and the warnings.</summary>
    private (string Text, SmsContent Sms, IReadOnlyList<Warning> Warnings) CreateSms(SendRequest request)
    {
        // K8 was seen to put the header above the text after a blank line.
        var header = string.IsNullOrEmpty(request.Header) ? string.Empty : request.Header + "\n\n";
        var text = header + (request.Text ?? string.Empty);

        var messageWarnings = new List<Warning>();
        var sender = SenderResolver.Resolve(request, _senderSettings);

        if (SingleThreadWarning(request) is { } singleThread)
        {
            messageWarnings.Add(singleThread);
        }

        var characterSet = SmsPartsCalculator.Choose(text, request.CharacterSet);
        if (string.Equals(request.CharacterSet, "gsm", StringComparison.Ordinal) &&
            !text.All(c => GsmAlphabet.IsBasic(c) || GsmAlphabet.IsExtension(c)))
        {
            messageWarnings.Add(new Warning(
                WarningCodes.GsmUnsupportedCharacters,
                "text",
                "The text holds characters outside the GSM alphabet that sms_character_set gsm asks for; TellusTalk " +
                "sends it as UCS-2 instead, and so does the emulator."));
        }

        var parts = SmsPartsCalculator.Calculate(text, characterSet, request.Udh);
        var maxParts = request.MaxParts is >= 1 and var allowed ? allowed : _userMaxParts;
        if (parts.Count > maxParts && characterSet == SmsCharacterSet.Binary)
        {
            messageWarnings.Add(new Warning(
                WarningCodes.MaxPartsExceeded,
                "sms_max_parts",
                $"The content needs {parts.Count} parts but sms_max_parts allows {maxParts}; the emulator keeps " +
                "binary content whole, since how TellusTalk cuts it is unknown."));
        }
        else if (parts.Count > maxParts)
        {
            messageWarnings.Add(new Warning(
                WarningCodes.MaxPartsExceeded,
                "sms_max_parts",
                $"The text needs {parts.Count} parts but sms_max_parts allows {maxParts}; TellusTalk sends what " +
                "fits them and drops the rest."));

            text = SmsPartsCalculator.Cut(text, parts, maxParts);
            parts = SmsPartsCalculator.Calculate(text, characterSet, request.Udh);
        }

        IReadOnlyList<Warning> warnings = [.. request.Warnings, .. request.SmsWarnings, .. messageWarnings];

        var body = text.Length > header.Length ? text[header.Length..] : string.Empty;

        return (text, new SmsContent(sender, body, parts, maxParts), warnings);
    }

    /// <summary>The source that decided the sender is the request's, or the user's Sender setting when the request holds none.</summary>
    private Warning? SingleThreadWarning(SendRequest request)
    {
        if (!request.SingleThread)
        {
            return null;
        }

        if (SenderResolver.RequestSource(request) is { } source)
        {
            return source is "replysms" ? null : RequiresReplySms($"the sender source replysms, not '{source}'");
        }

        return _senderSettings.Sender.Kind switch
        {
            SmsSenderKind.ReplySms => null,
            SmsSenderKind.Text => RequiresReplySms("the user's Sender setting to be replysms, not text"),
            SmsSenderKind.Number => RequiresReplySms("the user's Sender setting to be replysms, not number"),
            SmsSenderKind.Subject => RequiresReplySms("the user's Sender setting to be replysms, not subject"),
            _ => throw new InvalidOperationException($"No single-thread rule for the Sender setting '{_senderSettings.Sender.Kind}'."),
        };
    }

    private static Warning RequiresReplySms(string requirement) =>
        new(WarningCodes.SingleThreadWithoutReplySms, "sms_single_thread", $"sms_single_thread requires {requirement}.");
}
