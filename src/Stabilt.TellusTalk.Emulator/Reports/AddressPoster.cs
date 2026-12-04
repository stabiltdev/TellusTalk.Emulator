using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Stabilt.TellusTalk.Emulator.Ids;
using Stabilt.TellusTalk.Emulator.Requests;

namespace Stabilt.TellusTalk.Emulator.Reports;

/// <summary>
/// What posting to a report address came to. <c>Body</c> is what was posted, and <c>null</c> when nothing was.
/// </summary>
internal sealed record PostResult(string Target, bool Sent, string Outcome, string? FailedReason, string? Body);

/// <summary>
/// Posts fields to a report address that is a URL, in the format its settings name. The emulator sends no e-mail and no
/// SMS, so an e-mail or SMS address is recorded as not posted to, and so is a format TellusTalk was not seen writing.
/// </summary>
internal sealed class AddressPoster(IHttpClientFactory clients, TimeProvider time)
{
    public const string ClientName = "reports";

    private const string JsonMediaType = "application/json";

    /// <summary>The formats by the <c>content_type</c> that asks for each, which is matched without regard to case.</summary>
    private static readonly Dictionary<string, (string MediaType, Func<PostFields, string> Write)> Formats =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [JsonMediaType] = (JsonMediaType, fields => PythonJson.Dumps(fields.Fields)),
            ["application/xml"] = ("application/xml", ReportXml.Write),
            ["application/x-www-form-urlencoded"] = ("application/x-www-form-urlencoded", ReportForm.Write),
        };

    /// <summary>Posts to one address; <paramref name="what"/> is <c>report</c> or <c>reply</c>, as the reason a format is not sent names it.</summary>
    public async Task<PostResult> Post(
        ReportAddress address,
        PostFields fields,
        string what,
        CancellationToken cancellationToken)
    {
        var known = Formats.TryGetValue(address.ContentType ?? JsonMediaType, out var format);

        var reason = address switch
        {
            { Kind: ReportAddressKind.Email } => "Not sent: the emulator sends no e-mail.",
            { Kind: ReportAddressKind.Sms } => "Not sent: the emulator sends no SMS.",
            _ when !known => $"Not sent: TellusTalk was not seen writing a {address.ContentType} {what}.",
            _ => null,
        };

        if (reason is not null)
        {
            return new PostResult(address.Target, Sent: false, reason, FailedReason: null, Body: null);
        }

        var body = format.Write(fields);
        using var request = Request(address, format.MediaType, body);
        try
        {
            using var response = await clients
                .CreateClient(ClientName)
                .SendAsync(request, cancellationToken);

            return new PostResult(
                address.Target,
                Sent: true,
                string.Create(CultureInfo.InvariantCulture, $"{(int)response.StatusCode} {response.ReasonPhrase}"),
                FailedReason(response),
                body);
        }
        catch (HttpRequestException exception)
        {
            return new PostResult(
                address.Target,
                Sent: false,
                $"Not delivered: {exception.Message}",
                FailedReason(address, exception),
                body);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new PostResult(
                address.Target,
                Sent: false,
                "Not delivered: the receiver did not answer in time.",
                $"RequestError: Internal request timed out, url: {address.Target}",
                body);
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
