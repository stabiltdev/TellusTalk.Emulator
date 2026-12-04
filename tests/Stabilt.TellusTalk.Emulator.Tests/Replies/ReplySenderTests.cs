using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Replies;
using Stabilt.TellusTalk.Emulator.Tests.Support;

namespace Stabilt.TellusTalk.Emulator.Tests.Replies;

public sealed class ReplySenderTests
{
    private const string Uuid1 = "^[0-9a-f]{12}1[0-9a-f]{3}[89ab][0-9a-f]{15}$";
    private const string Recipient = "+46701740605";
    private const string ReplyNumber = "+46701740698";

    [Fact]
    public async Task A_reply_is_posted_as_JSON_to_reply_to_with_a_reports_headers()
    {
        await using var emulator = new EmulatorFactory();
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara JA","reply_to":"https://example.se/replies"}""");

        var reply = await Reply(emulator, "JA");

        var received = emulator.Reports.Received.Should().ContainSingle().Subject;
        received.Method.Should().Be(HttpMethod.Post);
        received.Uri.Should().Be(new Uri("https://example.se/replies"));
        received.Headers["Content-Type"].Should().Be("application/json");
        received.Headers["Accept"].Should().Be("*/*");
        received.Headers["webpages-request-id"].Should().MatchRegex(Uuid1);
        received.Headers["x-webpages-request-id"].Should().Be(received.Headers["webpages-request-id"]);
        received.Headers["User-Agent"].Should().Contain("TellusTalk.Emulator");
        using var body = JsonDocument.Parse(received.Body);
        body.RootElement.GetProperty("log_uuid").GetString().Should().Be(reply!.Id);
        reply.MessageId.Should().Be(message.Id);
        reply.Posts.Should().ContainSingle().Which.Should().Be(new ReplyPost(
            emulator.Time.GetUtcNow(),
            "https://example.se/replies",
            Sent: true,
            "200 OK",
            FailedReason: null,
            received.Body));
    }

    [Fact]
    public async Task A_JSON_reply_is_written_as_Pythons_json_dumps_writes_it()
    {
        await using var emulator = new EmulatorFactory();
        await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara JA","reply_to":"https://example.se/replies"}""");

        await Reply(emulator, "Ja tack åäö");

        emulator.Reports.Received.Should().ContainSingle().Which.Body.Should().StartWith(
            "{\"html\": \"Ja tack \\u00e5\\u00e4\\u00f6\", \"subject\": \"\", \"to_address\": \"user_id:tester\", \"from_name\": \"\", \"from_address\": \"sms:+46701740605\", ");
    }

    [Fact]
    public async Task A_reply_joins_the_newest_message_its_sender_got_from_that_reply_number()
    {
        await using var emulator = new EmulatorFactory();
        await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara JA","reply_to":"https://example.se/replies"}""");
        emulator.Time.Advance(TimeSpan.FromMinutes(1));
        var newest = await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara NEJ"}""");

        var reply = await Reply(emulator, "JA");

        reply!.MessageId.Should().Be(newest.Id);
        emulator.Reports.Received.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{"to":"sms:+46701740605","text":"Svara JA"}""")]
    [InlineData("""{"to":"sms:+46701740605","text":"Svara JA","reply_to":"not an address"}""")]
    public async Task A_reply_to_a_message_without_reply_to_is_recorded_as_an_e_mail_to_the_user_not_sent(string json)
    {
        await using var emulator = new EmulatorFactory();
        await Sent(emulator, json);

        var reply = await Reply(emulator, "JA");

        emulator.Reports.Received.Should().BeEmpty();
        reply!.Posts.Should().ContainSingle().Which.Should().Be(new ReplyPost(
            emulator.Time.GetUtcNow(),
            "tester",
            Sent: false,
            "Not sent: without reply_to, TellusTalk e-mails a reply to the user's own address, and the emulator sends no e-mail.",
            FailedReason: null,
            Body: null));
    }

    [Fact]
    public async Task An_e_mail_or_SMS_reply_to_is_not_sent_and_keeps_no_body()
    {
        await using var emulator = new EmulatorFactory();
        await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara JA","reply_to":["email:ops@example.se","sms:+46701740699"]}""");

        var reply = await Reply(emulator, "JA");

        emulator.Reports.Received.Should().BeEmpty();
        reply!.Posts
            .Select(post => (post.Sent, post.Outcome, post.Body))
            .Should().Equal(
                (false, "Not sent: the emulator sends no e-mail.", null),
                (false, "Not sent: the emulator sends no SMS.", null));
    }

    [Fact]
    public async Task A_reply_to_that_asks_for_XML_gets_the_reply_as_XML()
    {
        await using var emulator = new EmulatorFactory();
        await Sent(emulator, JsonSerializer.Serialize(new
        {
            to = "sms:+46701740605",
            text = "Svara JA",
            reply_to = """https:{"content_type":"application/xml"}://example.se/replies""",
        }));

        await Reply(emulator, "JA");

        var received = emulator.Reports.Received.Should().ContainSingle().Subject;
        received.Headers["Content-Type"].Should().Be("application/xml");
        received.Body.Should().StartWith("<root><html>JA</html><subject />");
    }

    [Fact]
    public async Task A_receiver_that_fails_keeps_the_body_that_was_posted()
    {
        await using var emulator = new EmulatorFactory();
        emulator.Reports.Answer = HttpStatusCode.InternalServerError;
        await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara JA","reply_to":"https://example.se/replies"}""");

        var reply = await Reply(emulator, "JA");

        var post = reply!.Posts.Should().ContainSingle().Subject;
        post.Sent.Should().BeTrue();
        post.Outcome.Should().Be("500 Internal Server Error");
        post.FailedReason.Should().Be("HTTPError: Error Code: 500\nreason: Internal Server Error");
        post.Body.Should().NotBeNull();
    }

    [Fact]
    public async Task A_reply_is_never_posted_to_report_to()
    {
        await using var emulator = new EmulatorFactory();
        await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara JA","report_to":"https://example.se/reports"}""");

        var reply = await Reply(emulator, "JA");

        emulator.Reports.Received.Should().BeEmpty();
        reply!.Posts.Should().ContainSingle().Which.Sent.Should().BeFalse();
    }

    [Fact]
    public async Task A_scheduled_or_held_back_message_is_not_joined()
    {
        await using var emulator = new EmulatorFactory();
        var first = await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara JA"}""");
        await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara NEJ","scheduled_send_time":"2026-11-07T23:00:00Z"}""");
        await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara JA"}""");

        var reply = await Reply(emulator, "JA");

        reply!.MessageId.Should().Be(first.Id);
    }

    [Fact]
    public async Task A_message_shown_with_a_name_cannot_be_replied_to()
    {
        await using var emulator = new EmulatorFactory();
        await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara JA","sms_originator_source":"text","sms_originator_text":"Acme"}""");

        var reply = await Reply(emulator, "JA");

        reply.Should().BeNull();
    }

    [Fact]
    public async Task A_message_shown_with_a_number_the_request_names_cannot_be_replied_to()
    {
        await using var emulator = new EmulatorFactory();
        await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara JA","sms_originator_source":"number","sms_originator_number":"+46701740698"}""");

        var reply = await Reply(emulator, "JA");

        reply.Should().BeNull();
    }

    [Fact]
    public async Task No_message_to_join_gives_no_reply()
    {
        await using var emulator = new EmulatorFactory();

        var reply = await Reply(emulator, "JA");

        reply.Should().BeNull();
    }

    [Fact]
    public async Task The_reply_is_recorded_on_the_message_it_joined()
    {
        await using var emulator = new EmulatorFactory();
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Svara JA","reply_to":"https://example.se/replies"}""");

        var reply = await Reply(emulator, "JA");

        emulator.Services
            .GetRequiredService<MessageStore>()
            .Replies(message.Id)
            .Should().ContainSingle().Which.Should().BeEquivalentTo(reply);
    }

    private static Task<Reply?> Reply(EmulatorFactory emulator, string text) => emulator.Services
        .GetRequiredService<ReplySender>()
        .Send(Recipient, ReplyNumber, text, TestContext.Current.CancellationToken);

    private static async Task<Message> Sent(EmulatorFactory emulator, string json)
    {
        var store = emulator.Services.GetRequiredService<MessageStore>();
        var before = store
            .List()
            .Select(message => message.Id)
            .ToHashSet(StringComparer.Ordinal);

        using var response = await emulator.Send(json);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return store
            .List()
            .Single(message => !before.Contains(message.Id));
    }
}
