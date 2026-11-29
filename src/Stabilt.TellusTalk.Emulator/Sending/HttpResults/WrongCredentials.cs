using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stabilt.TellusTalk.Emulator.Sending.HttpResults;

/// <summary>
/// K8's text for a user it does not know or a wrong password: a JSON object that names the user in its error, followed
/// by a line break, written once more as a JSON string, so the line break is the escape <c>\n</c> inside its quotes.
/// The emulator takes any credentials, so only a <c>401</c> a test arms gives it.
/// </summary>
internal static class WrongCredentials
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly Dictionary<string, string> Access = new(StringComparer.Ordinal)
    {
        ["webpages:PUBLIC"] = "get,post",
    };

    /// <summary>K8 named its own host, the one the request was made to, so the emulator names the request's.</summary>
    public static string Text(string userName, string host, DateTimeOffset at)
    {
        var refusal = new Refusal(
            "tellustalk",
            host,
            Access,
            Time(at),
            Time(at.AddHours(1)),
            $"Missing user {userName} or wrong password");

        return JsonSerializer.Serialize(JsonSerializer.Serialize(refusal, Options) + "\n", Options);
    }

    private static string Time(DateTimeOffset at) =>
        at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private sealed record Refusal(
        [property: JsonPropertyName("trademark")] string Trademark,
        [property: JsonPropertyName("host")] string Host,
        [property: JsonPropertyName("acl_dict")] IReadOnlyDictionary<string, string> Access,
        [property: JsonPropertyName("session_time")] string SessionTime,
        [property: JsonPropertyName("expiration_time")] string ExpirationTime,
        [property: JsonPropertyName("error")] string Error);
}
