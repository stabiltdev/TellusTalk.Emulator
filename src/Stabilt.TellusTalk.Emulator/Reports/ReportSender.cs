using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Requests;

namespace Stabilt.TellusTalk.Emulator.Reports;

/// <summary>
/// Posts a message's delivery report to each of its report addresses that is a URL, in the format its settings name.
/// The emulator sends no e-mail and no SMS, so an e-mail or SMS report address is recorded as not sent, and so is a
/// format TellusTalk was not seen writing.
/// </summary>
internal sealed class ReportSender(AddressPoster poster, TimeProvider time)
{
    public async Task<IReadOnlyList<ReportAttempt>> Send(
        Message message,
        ReportStatus status,
        CancellationToken cancellationToken)
    {
        return await Task.WhenAll(message.Request.ReportTo
            .Select(address => SendTo(address, message, status, cancellationToken)));
    }

    private async Task<ReportAttempt> SendTo(
        ReportAddress address,
        Message message,
        ReportStatus status,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var fields = DeliveryReport
            .For(message, status, now)
            .Post();
        var result = await poster.Post(address, fields, "report", cancellationToken);

        return new ReportAttempt(now, status, result.Target, result.Sent, result.Outcome, result.FailedReason);
    }
}
