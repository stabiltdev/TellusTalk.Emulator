using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Stabilt.TellusTalk.Emulator.Http;

namespace Stabilt.TellusTalk.Emulator.Messages;

internal sealed class GetMessageEndpoint : IEndpoint
{
    public RouteHandlerBuilder Map(IEndpointRouteBuilder builder) => builder.MapGet("api/messages/{id}", Handle);

    private static Results<Ok<MessageResponse>, NotFound> Handle(
        [FromServices] MessageStore store,
        [FromServices] TimeProvider time,
        string id) =>
        store.Find(id) is { } message
            ? TypedResults.Ok(MessageResponse.From(message, time.GetUtcNow(), store.Reports(message.Id), store.Replies(message.Id)))
            : TypedResults.NotFound();
}
