namespace Stabilt.TellusTalk.Emulator.Sending.HttpResults;

/// <summary>
/// A request K8 was seen to refuse, in either of K8's two forms: a refusal of its own, its text served as HTML though it
/// holds no markup; or a body its validator refused, the validator's errors as JSON without a charset and followed by a
/// line break.
/// </summary>
internal sealed class TellusTalkRefusal : TextResult
{
    private TellusTalkRefusal(string contentType, string text) :
        base(StatusCodes.Status400BadRequest, contentType, text)
    {
    }

    public static TellusTalkRefusal OfText(string text) => new(Html, text);

    public static TellusTalkRefusal OfValidation(string errors) => new("application/json", errors + "\n");
}
