namespace Stabilt.TellusTalk.Emulator.Sending.HttpResults;

internal static class Refusals
{
    public static TellusTalkUnauthorized Unauthorized() => new();

    public static FailureResult Failure(int statusCode) => new(statusCode);

    public static TellusTalkRefusal TellusTalk(string text) => TellusTalkRefusal.OfText(text);

    public static TellusTalkRefusal ValidationErrors(string errors) => TellusTalkRefusal.OfValidation(errors);

    public static TellusTalkError TellusTalkError(string text) => new(text);

    public static EmulatorLimit EmulatorLimit(int statusCode, string text) => new(statusCode, text);

    public static TellusTalkMethodNotSupported MethodNotSupported(string method) => new(method);

    public static TellusTalkNotFound NotFound() => new();
}
