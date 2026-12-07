using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Stabilt.TellusTalk.Emulator.Http;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Stabilt.TellusTalk.Emulator.Messages;

/// <summary>
/// A WebSocket that tells each change to the store. A plain one, since Azure Front Door does not support server-sent
/// events.
/// </summary>
internal sealed class StreamChangesEndpoint : IEndpoint
{
    // HTTP/2 opens a WebSocket with CONNECT.
    public RouteHandlerBuilder Map(IEndpointRouteBuilder builder) =>
        builder.MapMethods("api/events", [HttpMethods.Get, HttpMethods.Connect], Handle);

    private static async Task<Results<
        EmptyHttpResult,
        BadRequest<ApiError>
    >> Handle(
        HttpContext context,
        [FromServices] MessageStore store,
        [FromServices] IHostApplicationLifetime lifetime,
        [FromServices] IOptions<JsonOptions> json)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            return TypedResults.BadRequest(new ApiError("Connect to this endpoint with a WebSocket."));
        }

        using var ending = CancellationTokenSource.CreateLinkedTokenSource(
            context.RequestAborted,
            lifetime.ApplicationStopping);
        await using var changes = store.Changes(ending.Token).GetAsyncEnumerator(ending.Token);

        // Subscribed before the upgrade is accepted, so a client that is connected misses nothing.
        var first = changes.MoveNextAsync().AsTask();
        try
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync();

            // Cancelling a send or a receive aborts the socket, so both take the request's token, and `ending` stops
            // only the store.
#pragma warning disable CA2025 // Awaited in the finally below, before the socket and the source are disposed.
            var listening = ReadUntilClosed(socket, ending, context.RequestAborted);
#pragma warning restore CA2025
            try
            {
                try
                {
                    await Forward(socket, changes, first, json.Value.SerializerOptions, context.RequestAborted);
                }
                catch (OperationCanceledException) when (ending.IsCancellationRequested)
                {
                    // The client closed, the connection dropped or the emulator is stopping.
                }
                catch (Exception exception) when (IsGone(exception))
                {
                    // The connection dropped under a send.
                }

                var status = lifetime.ApplicationStopping.IsCancellationRequested
                    ? WebSocketCloseStatus.EndpointUnavailable
                    : WebSocketCloseStatus.NormalClosure;
                await Close(socket, status, listening, context.RequestAborted);
            }
            finally
            {
                // Ends a receive still waiting for the client, before the socket it reads is disposed.
                socket.Abort();
                await listening;
            }
        }
        finally
        {
            // Disposing the enumerator while a MoveNextAsync is pending throws. Only the first can be, when the upgrade
            // failed, since Forward awaits each one it starts.
            await ending.CancelAsync();
            await ((Task)first).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        return TypedResults.Empty;
    }

    private static async Task Forward(
        WebSocket socket,
        IAsyncEnumerator<StoreChange> changes,
        Task<bool> next,
        JsonSerializerOptions options,
        CancellationToken cancellationToken)
    {
        while (await next)
        {
            var message = JsonSerializer.SerializeToUtf8Bytes(changes.Current, options);
            await socket.SendAsync(
                new ArraySegment<byte>(message),
                WebSocketMessageType.Text,
                endOfMessage: true,
                cancellationToken);
            next = changes.MoveNextAsync().AsTask();
        }
    }

    private static async Task ReadUntilClosed(
        WebSocket socket,
        CancellationTokenSource ending,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[256];
        try
        {
            WebSocketReceiveResult received;
            do
            {
                received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
            }
            while (received.MessageType != WebSocketMessageType.Close);
        }
        catch (Exception exception) when (IsGone(exception) || exception is OperationCanceledException)
        {
            // A connection that is gone ends the stream as a close does.
        }

        await ending.CancelAsync();
    }

    private static async Task Close(
        WebSocket socket,
        WebSocketCloseStatus status,
        Task listening,
        CancellationToken cancellationToken)
    {
        if (socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
        {
            return;
        }

        try
        {
            await socket.CloseOutputAsync(status, statusDescription: null, cancellationToken);

            // Bounded, so a client that never answers does not hold the emulator's shutdown.
            await listening.WaitAsync(TimeSpan.FromSeconds(1), cancellationToken);
        }
        catch (Exception exception) when (IsGone(exception) || exception is OperationCanceledException or TimeoutException)
        {
            // There is nobody left to tell.
        }
    }

    // A connection that is lost surfaces as any of these, depending on the server and on how far the loss has come.
    private static bool IsGone(Exception exception) =>
        exception is WebSocketException or IOException or ObjectDisposedException;
}
