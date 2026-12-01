using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Parts;
using Stabilt.TellusTalk.Emulator.Reports;

namespace Stabilt.TellusTalk.Emulator.Replies;

/// <summary>
/// What K8 posts to a message's <c>reply_to</c> when its recipient replies: the fields in their order. <c>html</c> is
/// taken as the text, and <c>quantity</c> as the number of parts the reply takes, as a report's is.
/// </summary>
internal sealed record ReplyBody(
    [property: JsonPropertyName("html")] string Html,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("to_address")] string ToAddress,
    [property: JsonPropertyName("from_name")] string FromName,
    [property: JsonPropertyName("from_address")] string FromAddress,
    [property: JsonPropertyName("conversation_uuid")] string ConversationUuid,
    [property: JsonPropertyName("quantity")] int Quantity,
    [property: JsonPropertyName("job_uuid")] string JobUuid,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("received_time")] string ReceivedTime,
    [property: JsonPropertyName("to_name")] string ToName,
    [property: JsonPropertyName("log_uuid")] string LogUuid,
    [property: JsonPropertyName("echo")] JsonElement? Echo)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static PostFields For(Message message, string replyId, string from, string text, DateTimeOffset receivedAt)
    {
        var characterSet = SmsPartsCalculator.Choose(text, null);
        var echo = message.Request.Body.Echo;
        var body = new ReplyBody(
            text,
            string.Empty,
            "user_id:" + message.UserName,
            string.Empty,
            "sms:" + from,
            message.Id,
            SmsPartsCalculator
                .Calculate(text, characterSet, null)
                .Count,
            message.JobId,
            text,
            receivedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            string.Empty,
            replyId,
            echo.ValueKind == JsonValueKind.Undefined ? null : echo);
        var pythonTime = receivedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'+00:00Z'", CultureInfo.InvariantCulture);

        var json = Ascii(JsonSerializer.Serialize(body, Options));

        return new PostFields(JsonElement.Parse(json), "received_time", pythonTime);
    }

    /// <summary>
    /// K8's JSON is Python's <c>json.dumps</c>, which writes each character outside ASCII as a lower-case <c>\u</c>
    /// escape, one for each UTF-16 unit. The serializer's own escapes are written in upper case, so they are rewritten
    /// too.
    /// </summary>
    private static string Ascii(string json)
    {
        var ascii = new StringBuilder(json.Length);
        for (var index = 0; index < json.Length; index++)
        {
            var c = json[index];
            if (c == '\\')
            {
                if (json[index + 1] == 'u')
                {
                    var unit = int.Parse(json.AsSpan(index + 2, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                    ascii.Append(CultureInfo.InvariantCulture, $"\\u{unit:x4}");
                    index += 5;
                }
                else
                {
                    ascii.Append(json, index, 2);
                    index++;
                }
            }
            else if (char.IsAscii(c))
            {
                ascii.Append(c);
            }
            else
            {
                ascii.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}");
            }
        }

        return ascii.ToString();
    }
}
