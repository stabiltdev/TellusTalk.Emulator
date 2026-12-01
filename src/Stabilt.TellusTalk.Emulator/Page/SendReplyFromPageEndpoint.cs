using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Stabilt.TellusTalk.Emulator.Http;
using Stabilt.TellusTalk.Emulator.Replies;

namespace Stabilt.TellusTalk.Emulator.Page;

internal sealed class SendReplyFromPageEndpoint : IEndpoint
{
    // The read API takes the same reply as JSON without a token, so a token on the form would guard nothing.
    public RouteHandlerBuilder Map(IEndpointRouteBuilder builder) =>
        builder
            .MapPost("/replies", Handle)
            .DisableAntiforgery();

    /// <summary>
    /// The phone's field without the page's script. It returns to the message the reply joined, a newer one than shown
    /// when one arrived meanwhile, else to the one shown. It runs under the host's lifetime, as the read API's reply
    /// does.
    /// </summary>
    private static async Task<RedirectHttpResult> Handle(
        [FromServices] ReplySender sender,
        [FromServices] IHostApplicationLifetime lifetime,
        [FromForm] string? id,
        [FromForm] string? from,
        [FromForm] string? to,
        [FromForm] string? text)
    {
        var reply = string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || string.IsNullOrEmpty(text)
            ? null
            : await sender.Send(from, to, text, lifetime.ApplicationStopping);

        return TypedResults.Redirect($"/?tab=sent&id={Uri.EscapeDataString(reply?.MessageId ?? id ?? "")}");
    }
}
