using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Stabilt.TellusTalk.Emulator.Ids;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Requests;

namespace Stabilt.TellusTalk.Emulator.Reports;

/// <summary>
/// Posts a message's delivery report to each of its report addresses that is a URL, in the format its settings name.
/// The emulator sends no e-mail and no SMS, so an e-mail or SMS report address is recorded as not sent, and so is a
/// format TellusTalk was not seen writing.
/// </summary>
internal sealed class ReportSender(IHttpClientFactory clients, TimeProvider time)
{
    public const string ClientName = "reports";

    private const string JsonMediaType = "application/json";

    /// <summary>The report formats by the <c>content_type</c> that asks for each, which is matched without regard to case.</summary>
    private static readonly Dictionary<string, (string MediaType, Func<DeliveryReport, string> Write)> Formats =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [JsonMediaType] = (JsonMediaType, DeliveryReport.Json),
            ["application/xml"] = ("application/xml", ReportXml.Write),
            ["application/x-www-form-urlencoded"] = ("application/x-www-form-urlencoded", ReportForm.Write),
        };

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
        var known = Formats.TryGetValue(address.ContentType ?? JsonMediaType, out var format);

        var reason = address switch
        {
            { Kind: ReportAddressKind.Email } => "Not sent: the emulator sends no e-mail.",
            { Kind: ReportAddressKind.Sms } => "Not sent: the emulator sends no SMS.",
            _ when !known => $"Not sent: TellusTalk was not seen writing a {address.ContentType} report.",
            _ => null,
        };

        if (reason is not null)
        {
            return new ReportAttempt(now, status, address.Target, Sent: false, reason, FailedReason: null);
        }

        using var request = Request(address, format.MediaType, format.Write(DeliveryReport.For(message, status, now)));
        try
        {
            using var response = await clients
                .CreateClient(ClientName)
                .SendAsync(request, cancellationToken);

            return new ReportAttempt(
                now,
                status,
                address.Target,
                Sent: true,
                string.Create(CultureInfo.InvariantCulture, $"{(int)response.StatusCode} {response.ReasonPhrase}"),
                FailedReason(response));
        }
        catch (HttpRequestException exception)
        {
            return new ReportAttempt(
                now,
                status,
                address.Target,
                Sent: false,
                $"Not delivered: {exception.Message}",
                FailedReason(address, exception));
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ReportAttempt(
                now,
                status,
                address.Target,
                Sent: false,
                "Not delivered: the receiver did not answer in time.",
                $"RequestError: Internal request timed out, url: {address.Target}");
        }
    }

    /// <summary>
    /// aiohttp's text for a host that does not resolve, as K8's log was seen to give it for an https host; aiohttp writes
    /// <c>ssl:default</c> for http too. K8's text for any other failure to connect has not been seen.
    /// </summary>
    private static string? FailedReason(ReportAddress address, HttpRequestException exception)
    {
        if (exception.HttpRequestError != HttpRequestError.NameResolutionError)
        {
            return null;
        }

        var url = new Uri(address.Target);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"RequestError: OSError (type=ClientConnectorDNSError; ex=-2 Cannot connect to host {url.IdnHost}:{url.Port} ssl:default [Name or service not known]), url: {address.Target}");
    }

    /// <summary>
    /// K8 was seen to log a report delivered on a <c>200</c> or a <c>201</c>, and failed on a <c>202</c>, a <c>204</c>,
    /// a <c>401</c> or a <c>500</c>. Every other status is taken to fail it too.
    /// </summary>
    private static string? FailedReason(HttpResponseMessage response) =>
        response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created
            ? null
            : string.Create(
                CultureInfo.InvariantCulture,
                $"HTTPError: Error Code: {(int)response.StatusCode}\nreason: {response.ReasonPhrase}");

    /// <summary>
    /// The headers TellusTalk was seen sending a report with, the request id in its UUID form, and any header the
    /// address's settings add. The user agent names the emulator rather than copying TellusTalk's.
    /// </summary>
    private HttpRequestMessage Request(ReportAddress address, string mediaType, string body)
    {
        var content = new StringContent(body, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);

        var request = new HttpRequestMessage(HttpMethod.Post, address.Target) { Content = content };
        var requestId = Guid.CreateVersion1(time.GetUtcNow()).ToString("N");
        request.Headers.Accept.ParseAdd("*/*");
        request.Headers.UserAgent.ParseAdd("Stabilt.TellusTalk.Emulator");
        request.Headers.TryAddWithoutValidation("webpages-request-id", requestId);
        request.Headers.TryAddWithoutValidation("x-webpages-request-id", requestId);

        foreach (var (name, value) in address.Headers)
        {
            if (!request.Headers.TryAddWithoutValidation(name, value))
            {
                content.Headers.TryAddWithoutValidation(name, value);
            }
        }

        return request;
    }
}
