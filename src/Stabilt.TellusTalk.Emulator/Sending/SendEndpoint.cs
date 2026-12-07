using System.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Stabilt.TellusTalk.Emulator.Http;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Requests;
using Stabilt.TellusTalk.Emulator.Sending.HttpResults;
using Stabilt.TellusTalk.Emulator.Sending.Reading;
using Accepted = Stabilt.TellusTalk.Emulator.Sending.Reading.Accepted;

namespace Stabilt.TellusTalk.Emulator.Sending;

/// <summary>TellusTalk's own K8 send API, at the path TellusTalk serves it.</summary>
internal sealed class SendEndpoint : IEndpoint
{
    // The headers' filter comes first, so the answer to a failure carries the headers too.
    public RouteHandlerBuilder Map(IEndpointRouteBuilder builder) => builder
        .MapPost("send/v1", Handle)
        .RequireAuthorization()
        .AddEndpointFilter<TellusTalkHeadersFilter>()
        .AddEndpointFilter<AnySendFailureFilter>();

    /// <summary>
    /// Reads the body itself rather than binding it, so that every refusal is TellusTalk's or names the emulator's
    /// limit, and so the body is kept exactly as it arrived, an XML body decoded in the encoding the parser used. Bound
    /// as a stream, the body is still unread when the filters run.
    /// </summary>
    private static async Task<Results<
        SendAccepted,
        TellusTalkRefusal,
        TellusTalkError,
        EmulatorLimit,
        FailureResult,
        EmptyHttpResult
    >> Handle(
        [FromHeader(Name = "Content-Type")] string? contentType,
        [FromServices] TimeProvider time,
        [FromServices] MessageFactory factory,
        [FromServices] MessageStore store,
        [FromServices] SendFailures failures,
        Stream body,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var format = BodyFormats.Of(contentType);
        var (read, rawRequest) = await Read(format, contentType, await Bytes(body, cancellationToken), cancellationToken);

        IReadOnlyList<SendRequest>? requests = read switch
        {
            Accepted accepted => [accepted.Request],
            AcceptedList list => list.Requests,
            _ => null,
        };

        if (requests is null)
        {
            return read switch
            {
                Refused refused => Refusals.EmulatorLimit(StatusCodes.Status400BadRequest, refused.Text),
                RefusedByTellusTalk refusedByTellusTalk => Refusals.TellusTalk(refusedByTellusTalk.Text),
                RefusedByValidation refusedByValidation => Refusals.ValidationErrors(refusedByValidation.Errors),
                FailedInTellusTalk failed => Refusals.TellusTalkError(failed.Text),
                _ => throw new InvalidOperationException($"The read result '{read}' has no answer."),
            };
        }

        // A number's failures need the recipients, so they are spent once the request is read. An e-mail address or a
        // group's id is no number, whatever it reads as.
        var numbers = requests
            .SelectMany(request => request.Recipients)
            .Where(recipient => recipient.Channel
                is MessageChannel.Sms
                or MessageChannel.Mms
                or MessageChannel.Voice
                or MessageChannel.Fax)
            .Select(recipient => recipient.Address);

        if (failures.TrySpend(numbers) is { } numberFailure)
        {
            return await numberFailure.WaitOutDelay(time, cancellationToken)
                ? Refusals.Failure(numberFailure.Status, context, time.GetUtcNow())
                : TypedResults.Empty;
        }

        var job = factory.Create(requests, context.User.Identity!.Name!, rawRequest, contentType!);
        store.Add(job.Messages);

        var answerFormat = AnswerFormats.Choose(
            context.Request.GetTypedHeaders().Accept,
            format switch
            {
                BodyFormat.Xml => AnswerFormat.Xml,
                BodyFormat.Form or BodyFormat.Multipart => AnswerFormat.Form,
                _ => AnswerFormat.Json,
            });

        return new SendAccepted(SendResponse.From(job, requests), answerFormat);
    }

    private static async Task<byte[]> Bytes(Stream body, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await body.CopyToAsync(buffer, cancellationToken);

        return buffer.ToArray();
    }

    /// <summary>
    /// The body read as its format says, and its text as a message keeps it: empty for a body of another type, for XML
    /// that is not well-formed and for a form without fields, which are refused.
    /// </summary>
    private static async Task<(ReadResult Read, string RawRequest)> Read(
        BodyFormat format,
        string? contentType,
        byte[] body,
        CancellationToken cancellationToken)
    {
        return format switch
        {
            BodyFormat.Json => ReadJson(body),
            BodyFormat.Xml => ReadXml(body),
            BodyFormat.Form => ReadForm(FormBody.Convert(body), body.Length),
            BodyFormat.Multipart => ReadForm(
                await FormBody.ConvertMultipart(body, contentType, cancellationToken),
                body.Length),
            _ => (SendRequestReader.ReadUnparsed(body.Length), string.Empty),
        };
    }

    /// <summary>
    /// A reader drops a byte order mark, which <see cref="Encoding.GetString(byte[])"/> would keep in the text.
    /// </summary>
    private static (ReadResult Read, string RawRequest) ReadJson(byte[] body)
    {
        using var stream = new MemoryStream(body);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var json = reader.ReadToEnd();

        return (SendRequestReader.Read(json), json);
    }

    /// <summary>K8 was seen to answer XML that is not well-formed with expat's error as a server error.</summary>
    private static (ReadResult Read, string RawRequest) ReadXml(byte[] body) => XmlBody.Convert(body) switch
    {
        ConvertedXml converted => (SendRequestReader.ReadConverted(converted.Fields), converted.Text),
        MalformedXml malformed => (new FailedInTellusTalk(malformed.Error), string.Empty),
        var conversion => throw new InvalidOperationException($"The XML conversion '{conversion}' has no reading."),
    };

    /// <summary>
    /// K8 handed its validator the bytes of a form that is not UTF-8, which Quart 0.19 reads as having no fields, so a
    /// form K8 reads no field from is taken to go there whatever the reason.
    /// </summary>
    private static (ReadResult Read, string RawRequest) ReadForm(ConvertedForm? form, int length) => form is null
        ? (SendRequestReader.ReadUnparsed(length), string.Empty)
        : (SendRequestReader.ReadConverted(form.Fields), form.Text);
}
