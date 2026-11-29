namespace Stabilt.TellusTalk.Emulator.Sending.HttpResults;

internal static class Refusals
{
    public static TellusTalkUnauthorized Unauthorized() => new();

    /// <summary>
    /// The request has been authenticated by the time a failure is spent, so it has a user name; only an HTTP/1.0
    /// request can lack a host.
    /// </summary>
    public static FailureResult Failure(int statusCode, HttpContext context, DateTimeOffset at) =>
        new(statusCode, context.User.Identity!.Name!, context.Request.Host.Value ?? string.Empty, at);

    public static TellusTalkRefusal TellusTalk(string text) => TellusTalkRefusal.OfText(text);

    public static TellusTalkRefusal ValidationErrors(string errors) => TellusTalkRefusal.OfValidation(errors);

    public static TellusTalkError TellusTalkError(string text) => new(text);

    public static EmulatorLimit EmulatorLimit(int statusCode, string text) => new(statusCode, text);

    public static TellusTalkMethodNotSupported MethodNotSupported(string method) => new(method);

    public static TellusTalkNotFound NotFound() => new();
}
