using Stabilt.TellusTalk.Emulator.Ids;
using Stabilt.TellusTalk.Emulator.Sending.HttpResults;

namespace Stabilt.TellusTalk.Emulator.Sending;

/// <summary>
/// Gives K8's answers to what K8 does not serve: another method than <c>POST</c> on <c>send/v1</c>, and a path outside
/// the emulator's own. It rewrites the framework's empty <c>405</c> and <c>404</c> rather than mapping a fallback
/// endpoint, since a fallback also takes the requests the framework answers <c>405</c> or <c>415</c> on the read API,
/// even where a route constraint then turns it away.
/// </summary>
internal static class NotServedAnswers
{
    public static async Task Answer(HttpContext context, RequestDelegate next)
    {
        await next(context);

        var request = context.Request;
        var response = context.Response;
        if (response.HasStarted)
        {
            return;
        }

        TextResult? answer = response.StatusCode switch
        {
            StatusCodes.Status405MethodNotAllowed when IsSend(request.Path) => Refusals.MethodNotSupported(request.Method),
            StatusCodes.Status404NotFound when context.GetEndpoint() is null && !IsEmulatorsOwn(request.Path) =>
                Refusals.NotFound(),
            _ => null,
        };

        if (answer is null)
        {
            return;
        }

        var time = context.RequestServices.GetRequiredService<TimeProvider>();
        TellusTalkHeaders.Apply(response, Guid.CreateVersion1(time.GetUtcNow()).ToString("N"));
        await answer.ExecuteAsync(context);
    }

    private static bool IsSend(PathString path) => path.Equals("/send/v1", StringComparison.OrdinalIgnoreCase);

    /// <summary>The read API, and the page's files, whose paths end in a file name.</summary>
    private static bool IsEmulatorsOwn(PathString path) =>
        path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) || Path.HasExtension(path.Value);
}
