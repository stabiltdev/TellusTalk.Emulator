using Stabilt.TellusTalk.Emulator.Requests;

namespace Stabilt.TellusTalk.Emulator.Senders;

/// <summary>What the TellusTalk user's Sender setting and the account's reply number say, as the emulator is set to show them.</summary>
/// <param name="ReplyNumber">
/// The pool's first number, which the store replaces by the number each user and recipient keep.
/// </param>
internal sealed record SenderSettings(SmsSender Sender, string ReplyNumber)
{
    public static SenderSettings From(EmulatorOptions options)
    {
        var replyNumber = ReplyNumberPool.From(options)[0];

        if (SmsSender.TryParse(options.SmsSender, out var configured))
        {
            return new SenderSettings(configured, replyNumber);
        }

        if (options.AccountSender is { } account && !PhoneNumbers.IsPlusDigits(account))
        {
            return new SenderSettings(new SmsSender(SmsSenderKind.Text, account), replyNumber);
        }

        return new SenderSettings(new SmsSender(SmsSenderKind.ReplySms, null), replyNumber);
    }
}
