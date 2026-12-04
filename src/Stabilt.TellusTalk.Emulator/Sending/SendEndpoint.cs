using System.Net.Http.Headers;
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
    private const string NotJson =
        "TellusTalk Emulator: the emulator takes JSON bodies only. TellusTalk itself also takes XML and form bodies.";

    // The headers' filter comes first, so the answer to a failure carries the headers too.
    public RouteHandlerBuilder Map(IEndpointRouteBuilder builder) => builder
        .MapPost("send/v1", Handle)
        .RequireAuthorization()
        .AddEndpointFilter<TellusTalkHeadersFilter>()
        .AddEndpointFilter<AnySendFailureFilter>();

    /// <summary>
    /// Reads the body itself rather than binding it, so that every refusal is TellusTalk's or names the emulator's
    /// limit, and so the body is kept exactly as it arrived. Bound as a stream, the body is still unread when the
    /// filters run.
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
        var format = FormatOf(contentType);
        if (format == BodyFormat.XmlOrForm)
        {
            return Refusals.EmulatorLimit(StatusCodes.Status415UnsupportedMediaType, NotJson);
        }

        using var buffer = new MemoryStream();
        await body.CopyToAsync(buffer, cancellationToken);
        buffer.Position = 0;
        using var reader = new StreamReader(buffer, Encoding.UTF8);
        var rawRequest = await reader.ReadToEndAsync(cancellationToken);

        var read = format == BodyFormat.Json
            ? SendRequestReader.Read(rawRequest)
            : SendRequestReader.ReadUnparsed((int)buffer.Length);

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

        var answerFormat = AnswerFormats.Choose(context.Request.GetTypedHeaders().Accept, AnswerFormat.Json);

        return new SendAccepted(SendResponse.From(job, requests), answerFormat);
    }

    /// <summary>
    /// The specification names JSON, XML and form bodies. K8 hands the bytes of any other to its validator, as it was
    /// seen to for <c>text/plain</c>, and a body without a type is taken to go the same way.
    /// </summary>
    private static BodyFormat FormatOf(string? contentType)
    {
        if (!MediaTypeHeaderValue.TryParse(contentType, out var mediaType))
        {
            return BodyFormat.Unparsed;
        }

        if (Is(mediaType, "application/json"))
        {
            return BodyFormat.Json;
        }

        return Is(mediaType, "application/xml") || Is(mediaType, "application/x-www-form-urlencoded")
            ? BodyFormat.XmlOrForm
            : BodyFormat.Unparsed;
    }

    private static bool Is(MediaTypeHeaderValue mediaType, string name) =>
        string.Equals(mediaType.MediaType, name, StringComparison.OrdinalIgnoreCase);

    private enum BodyFormat
    {
        Json,
        XmlOrForm,
        Unparsed,
    }
}
