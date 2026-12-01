using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Stabilt.TellusTalk.Emulator.Http;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Requests;

namespace Stabilt.TellusTalk.Emulator.Replies;

internal sealed class SendReplyEndpoint : IEndpoint
{
    public RouteHandlerBuilder Map(IEndpointRouteBuilder builder) =>
        builder.MapPost("api/replies", Handle);

    /// <summary>
    /// Sends a reply as the recipient's phone would. It runs under the host's lifetime rather than the request's: a
    /// caller that stops waiting, such as a page navigated away from, must not leave a reply posted to its receiver but
    /// missing from the message.
    /// </summary>
    private static async Task<Results<
        Ok<ReplyResponse>,
        NotFound<ApiError>,
        BadRequest<ApiError>
    >> Handle(
        [FromServices] ReplySender sender,
        [FromServices] IHostApplicationLifetime lifetime,
        ReplyOrder order)
    {
        if (order.From is not { } from || !PhoneNumbers.IsPlusDigits(from))
        {
            return TypedResults.BadRequest(new ApiError("from must be + followed by digits: the number the reply comes from."));
        }

        if (order.To is not { } to || !PhoneNumbers.IsPlusDigits(to))
        {
            return TypedResults.BadRequest(new ApiError("to must be + followed by digits: the reply number it is sent to."));
        }

        if (string.IsNullOrEmpty(order.Text))
        {
            return TypedResults.BadRequest(new ApiError("text must not be empty."));
        }

        var reply = await sender.Send(from, to, order.Text, lifetime.ApplicationStopping);

        return reply is null
            ? TypedResults.NotFound(new ApiError(
                $"No SMS that went out to {from} shows the reply number {to}; a reply joins the newest one that does."))
            : TypedResults.Ok(ReplyResponse.Of(reply));
    }

    private sealed record ReplyOrder(string? From, string? To, string? Text);
}
