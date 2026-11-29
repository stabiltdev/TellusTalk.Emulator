namespace Stabilt.TellusTalk.Emulator.Sending.HttpResults;

/// <summary>
/// K8's answer to a path it does not serve: Werkzeug's standard description of a 404, served as HTML though it holds no
/// markup.
/// </summary>
internal sealed class TellusTalkNotFound() : TextResult(StatusCodes.Status404NotFound, Html, Description)
{
    public const string Description =
        "The requested URL was not found on the server. If you entered the URL manually please check your spelling and " +
        "try again.";
}
