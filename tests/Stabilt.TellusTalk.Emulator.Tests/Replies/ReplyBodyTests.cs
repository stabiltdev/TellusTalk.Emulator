using System.Text.Json;
using Microsoft.Extensions.Options;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Replies;
using Stabilt.TellusTalk.Emulator.Reports;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Tests.Replies;

public sealed class ReplyBodyTests
{
    private static readonly DateTimeOffset ReceivedAt = new(2026, 11, 7, 22, 0, 5, 123, TimeSpan.Zero);

    [Fact]
    public void A_reply_carries_K8s_fields_in_K8s_order()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Svara JA","echo":{"order":"1"}}""");

        var fields = ReplyBody.For(message, "r1", "+46701740605", "JA", ReceivedAt);

        Posted(fields).Should().Be(
            $$$"""{"html": "JA", "subject": "", "to_address": "user_id:tester", "from_name": "", "from_address": "sms:+46701740605", "conversation_uuid": "{{{message.Id}}}", "quantity": 1, "job_uuid": "{{{message.JobId}}}", "text": "JA", "received_time": "2026-11-07T22:00:05.123Z", "to_name": "", "log_uuid": "r1", "echo": {"order": "1"}}""");
    }

    [Fact]
    public void A_reply_to_a_message_without_echo_carries_null()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Svara JA"}""");

        var fields = ReplyBody.For(message, "r1", "+46701740605", "JA", ReceivedAt);

        Posted(fields).Should().EndWith(""", "log_uuid": "r1", "echo": null}""");
    }

    [Fact]
    public void Quantity_is_the_number_of_parts_the_reply_takes()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Svara JA"}""");

        var fields = ReplyBody.For(message, "r1", "+46701740605", new string('a', 161), ReceivedAt);

        Posted(fields).Should().Contain("\"quantity\": 2, ");
    }

    [Fact]
    public void Letters_outside_ASCII_are_escaped_as_K8s_JSON_escapes_them()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Svara JA"}""");

        var fields = ReplyBody.For(message, "r1", "+46701740605", "Ja tack åäö", ReceivedAt);

        Posted(fields).Should().Contain("\"text\": \"Ja tack \\u00e5\\u00e4\\u00f6\"");
    }

    [Fact]
    public void An_emoji_a_quote_and_a_line_break_are_escaped_as_json_dumps_escapes_them()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Svara JA"}""");

        var fields = ReplyBody.For(message, "r1", "+46701740605", "Ja \"tack\"\n\U0001F600", ReceivedAt);

        Posted(fields).Should().Contain("\"text\": \"Ja \\\"tack\\\"\\n\\ud83d\\ude00\"");
    }

    [Fact]
    public void Received_time_is_written_in_Pythons_form_for_XML_and_a_form()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Svara JA"}""");

        var fields = ReplyBody.For(message, "r1", "+46701740605", "JA", ReceivedAt);

        fields.PythonTime.Should().Be("2026-11-07T22:00:05.123+00:00Z");
        ReportXml.Write(fields).Should().Contain("<received_time>2026-11-07T22:00:05.123+00:00Z</received_time>");
    }

    /// <summary>The body as a JSON post carries it.</summary>
    private static string Posted(PostFields fields) => PythonJson.Dumps(fields.Fields);

    private static Message Message(string json)
    {
        using var document = JsonDocument.Parse(json);
        var request = SendRequestReader.Read(document.RootElement).Should().BeOfType<Accepted>().Subject.Request;

        return new MessageFactory(TimeProvider.System, Options.Create(new EmulatorOptions()))
            .Create([request], "tester", json, "application/json")
            .Messages
            .Single();
    }
}
