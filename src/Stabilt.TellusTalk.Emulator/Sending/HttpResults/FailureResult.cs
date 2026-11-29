using Microsoft.AspNetCore.WebUtilities;

namespace Stabilt.TellusTalk.Emulator.Sending.HttpResults;

/// <summary>
/// A failure a test armed, in the form K8 was seen giving its status: a <c>401</c> as K8 answers wrong credentials, a
/// <c>404</c> as it answers a path it does not serve, and any other status in the specification's form, plain text with
/// its reason phrase.
/// </summary>
internal sealed class FailureResult(int statusCode, string userName, string host, DateTimeOffset at) : TextResult(
    statusCode,
    statusCode == StatusCodes.Status404NotFound ? Html : PlainText,
    statusCode switch
    {
        StatusCodes.Status401Unauthorized => WrongCredentials.Text(userName, host, at),
        StatusCodes.Status404NotFound => TellusTalkNotFound.Description,
        _ => ReasonPhrases.GetReasonPhrase(statusCode),
    });
