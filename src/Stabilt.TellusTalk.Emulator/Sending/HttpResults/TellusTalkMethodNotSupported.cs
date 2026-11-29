namespace Stabilt.TellusTalk.Emulator.Sending.HttpResults;

/// <summary>
/// K8's answer to another method than <c>POST</c> on <c>send/v1</c>: a <c>404</c> that names the method, as plain text
/// without a charset, with <c>Allow: POST</c>.
/// </summary>
internal sealed class TellusTalkMethodNotSupported(string method) :
    TextResult(StatusCodes.Status404NotFound, "text/plain", $"Method not supported: {method}")
{
    public override Task ExecuteAsync(HttpContext httpContext)
    {
        httpContext.Response.Headers.Allow = HttpMethods.Post;

        return base.ExecuteAsync(httpContext);
    }
}
