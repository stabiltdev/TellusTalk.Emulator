using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Stabilt.TellusTalk.Emulator.Tests.Sending;
using Stabilt.TellusTalk.Emulator.Tests.Support;

namespace Stabilt.TellusTalk.Emulator.Tests.Api;

public sealed class ReadApiTests
{
    private const string Welcome =
        "Välkommen till tjänsten! Vi har tagit emot din intresseanmälan och en av våra koordinatorer ringer dig inom två " +
        "arbetsdagar. Logga in med e-post för att följa ärendet och se vilka dokument vi behöver från dig.";

    private static readonly string Detailed = JsonSerializer.Serialize(new Dictionary<string, object>(StringComparer.Ordinal)
    {
        ["to"] = "sms:+46 70 174 06 05",
        ["text"] = Welcome,
        ["sms_originator_source"] = "text",
        ["sms_originator_text"] = "Probe",
        ["sms_flash"] = true,
        ["sms_orginator_text"] = "typo",
        ["report_to"] = "https://example.se/reports",
    });

    [Fact]
    public async Task Messages_are_listed_newest_first()
    {
        await using var emulator = new EmulatorFactory();
        await SendTwo(emulator);

        using var list = await Get(emulator, "/api/messages");

        var root = list.RootElement;
        root.GetProperty("total").GetInt32().Should().Be(2);
        root.GetProperty("messages")[0].GetProperty("text").GetString().Should().Be(Welcome);
        root.GetProperty("messages")[1].GetProperty("text").GetString().Should().Be("Först");
    }

    [Fact]
    public async Task A_message_carries_its_ids_recipient_user_and_times()
    {
        await using var emulator = new EmulatorFactory();
        var newest = await SendTwo(emulator);

        newest.GetProperty("id").GetString().Should().Be(newest.GetProperty("jobId").GetString());
        newest.GetProperty("state").GetString().Should().Be("sent");
        newest.GetProperty("to").GetString().Should().Be("+46701740605");
        newest.GetProperty("toAsSent").GetString().Should().Be("sms:+46 70 174 06 05");
        newest.GetProperty("channel").GetString().Should().Be("sms");
        newest.GetProperty("user").GetString().Should().Be("tester");
        newest.GetProperty("receivedAt").GetDateTimeOffset().Should().Be(new DateTimeOffset(2026, 11, 7, 22, 1, 0, TimeSpan.Zero));
        newest.GetProperty("dueAt").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_message_carries_its_sender_text_and_parts()
    {
        await using var emulator = new EmulatorFactory();
        var newest = await SendTwo(emulator);

        var sender = newest.GetProperty("sender");
        sender.GetProperty("shown").GetString().Should().Be("Probe");
        sender.GetProperty("kind").GetString().Should().Be("name");
        sender.GetProperty("source").GetString().Should().Be("text");
        sender.GetProperty("fromAccount").GetBoolean().Should().BeFalse();

        newest.GetProperty("text").GetString().Should().Be(Welcome);

        var parts = newest.GetProperty("parts");
        parts.GetProperty("characterSet").GetString().Should().Be("gsm");
        parts.GetProperty("count").GetInt32().Should().Be(2);
        parts.GetProperty("length").GetInt32().Should().Be(209);
        parts.GetProperty("starts")
            .EnumerateArray()
            .Select(start => start.GetInt32())
            .Should().Equal(0, 153);
        parts.GetProperty("leftInLastPart").GetInt32().Should().Be(97);
        parts.GetProperty("maxParts").GetInt32().Should().Be(8);
    }

    [Fact]
    public async Task A_sender_TellusTalk_chose_names_its_field_as_the_source()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","subject":"Acme"}""");

        using var message = await Get(emulator, $"/api/messages/{id}");

        var sender = message.RootElement.GetProperty("sender");
        sender.GetProperty("shown").GetString().Should().Be("Acme");
        sender.GetProperty("kind").GetString().Should().Be("name");
        sender.GetProperty("source").GetString().Should().Be("subject");
        sender.GetProperty("fromAccount").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task A_sender_name_over_eleven_characters_is_shown_by_its_first_eleven_and_kept_whole_in_the_fields()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","subject":"AcmeMessages"}""");

        using var message = await Get(emulator, $"/api/messages/{id}");

        var root = message.RootElement;
        root.GetProperty("sender").GetProperty("shown").GetString().Should().Be("AcmeMessage");
        root.GetProperty("fields").GetProperty("subject").GetString().Should().Be("AcmeMessages");
    }

    [Fact]
    public async Task A_request_without_sender_fields_shows_the_reply_number_from_the_account()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var message = await Get(emulator, $"/api/messages/{id}");

        var sender = message.RootElement.GetProperty("sender");
        sender.GetProperty("shown").GetString().Should().Be("+46701740698");
        sender.GetProperty("kind").GetString().Should().Be("number");
        sender.GetProperty("source").GetString().Should().Be("account");
        sender.GetProperty("fromAccount").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task A_second_user_sending_to_the_same_number_is_shown_the_next_reply_number()
    {
        await using var emulator = new EmulatorFactory();
        emulator.Settings["Emulator:ReplyNumbers"] = "+46701740698, +46701740697";
        var tester = await Send(emulator, """{"to":"sms:+46701740605","text":"Your code is 482913"}""");
        var other = await Send(emulator, """{"to":"sms:+46701740605","text":"Your code is 551204"}""", user: "other");

        using var testers = await Get(emulator, $"/api/messages/{tester}");
        using var others = await Get(emulator, $"/api/messages/{other}");

        var testersSender = testers.RootElement.GetProperty("sender");
        testersSender.GetProperty("shown").GetString().Should().Be("+46701740698");
        testersSender.GetProperty("kind").GetString().Should().Be("number");
        testersSender.GetProperty("fromAccount").GetBoolean().Should().BeTrue();
        var othersSender = others.RootElement.GetProperty("sender");
        othersSender.GetProperty("shown").GetString().Should().Be("+46701740697");
        othersSender.GetProperty("kind").GetString().Should().Be("number");
        othersSender.GetProperty("fromAccount").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task A_scheduled_state_Unicode_a_number_sender_and_e_mail_and_SMS_addresses_are_written_in_lower_case()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej 😀","sms_originator_source":"number","sms_originator_number":"+46701740699","report_to":["email:ops@example.se","sms:+46701740698"],"scheduled_send_time":"2026-11-08T10:00:00Z"}""");

        using var message = await Get(emulator, $"/api/messages/{id}");

        var root = message.RootElement;
        root.GetProperty("state").GetString().Should().Be("scheduled");
        root.GetProperty("parts").GetProperty("characterSet").GetString().Should().Be("ucs2");
        root.GetProperty("sender").GetProperty("kind").GetString().Should().Be("number");
        root.GetProperty("reportTo")
            .EnumerateArray()
            .Select(address => address.GetProperty("kind").GetString())
            .Should().Equal("email", "sms");
    }

    [Fact]
    public async Task A_message_keeps_redirect_and_the_view_token_as_written()
    {
        await using var emulator = new EmulatorFactory();
        const string text = "Svara här: redirect=https://example.se/quiz eller läs --LINK_VIEW--";
        var id = await Send(emulator, JsonSerializer.Serialize(new { to = "sms:+46701740605", text }));

        using var message = await Get(emulator, $"/api/messages/{id}");

        message.RootElement.GetProperty("text").GetString().Should().Be(text);
        message.RootElement.TryGetProperty("links", out _).Should().BeFalse();
    }

    [Fact]
    public async Task A_binary_character_set_is_written_in_lower_case()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"0102","sms_character_set":"binary","sms_udh":"050003000101"}""");

        using var message = await Get(emulator, $"/api/messages/{id}");

        message.RootElement.GetProperty("parts").GetProperty("characterSet").GetString().Should().Be("binary");
    }

    [Fact]
    public async Task A_message_carries_its_addresses_fields_warnings_and_request()
    {
        await using var emulator = new EmulatorFactory();
        var newest = await SendTwo(emulator);

        var reportTo = newest
            .GetProperty("reportTo")
            .EnumerateArray()
            .Single();
        reportTo.GetProperty("kind").GetString().Should().Be("url");
        reportTo.GetProperty("target").GetString().Should().Be("https://example.se/reports");
        newest.GetProperty("replyTo").GetArrayLength().Should().Be(0);

        newest.GetProperty("fields").GetProperty("sms_flash").GetBoolean().Should().BeTrue();

        var codes = newest.GetProperty("warnings")
            .EnumerateArray()
            .Select(warning => warning.GetProperty("code").GetString())
            .ToList();
        codes.Should().BeEquivalentTo(["to-spaces-removed", "unknown-field"]);

        newest.GetProperty("request").GetString().Should().Be(Detailed);
        newest.GetProperty("requestContentType").GetString().Should().Be("application/json");
    }

    [Fact]
    public async Task A_message_carries_its_content_type_as_sent()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(
            emulator,
            """{"to":"sms:+46701740605","text":"Hej"}""",
            contentType: "application/json; charset=utf-8");

        using var message = await Get(emulator, $"/api/messages/{id}");

        message.RootElement.GetProperty("requestContentType").GetString().Should().Be(
            "application/json; charset=utf-8");
    }

    [Fact]
    public async Task An_XML_message_has_the_fields_TellusTalk_read_and_the_XML_as_its_request()
    {
        await using var emulator = new EmulatorFactory();
        const string xml =
            "<root><to>sms:+46701740605</to><text>Probe XML</text><sms_max_parts>1</sms_max_parts></root>";
        using var response = await emulator.Send(xml, contentType: "application/xml");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var list = await Get(emulator, "/api/messages");

        var message = list.RootElement.GetProperty("messages")[0];
        message.GetProperty("fields").GetProperty("sms_max_parts").ValueKind.Should().Be(JsonValueKind.String);
        message.GetProperty("fields").GetProperty("sms_max_parts").GetString().Should().Be("1");
        message.GetProperty("request").GetString().Should().Be(xml);
        message.GetProperty("requestContentType").GetString().Should().Be("application/xml");
    }

    [Fact]
    public async Task A_form_message_has_the_fields_TellusTalk_read_and_the_form_as_sent_as_its_request()
    {
        await using var emulator = new EmulatorFactory();
        const string form = "to=sms%3A%2B46701740605&text=Probe+form+in+the+read+API&sms_max_parts=1&echo_n=2";
        using var response = await emulator.Send(form, contentType: "application/x-www-form-urlencoded");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var list = await Get(emulator, "/api/messages");

        var message = list.RootElement.GetProperty("messages")[0];
        var fields = message.GetProperty("fields");
        fields.GetProperty("to").GetString().Should().Be("sms:+46701740605");
        fields.GetProperty("text").GetString().Should().Be("Probe form in the read API");
        fields.GetProperty("sms_max_parts").ValueKind.Should().Be(JsonValueKind.String);
        fields.GetProperty("sms_max_parts").GetString().Should().Be("1");
        fields.GetProperty("echo").GetProperty("n").GetString().Should().Be("2");
        message.GetProperty("request").GetString().Should().Be(form);
        message.GetProperty("requestContentType").GetString().Should().Be("application/x-www-form-urlencoded");
    }

    [Fact]
    public async Task Fields_of_a_JSON_body_64_levels_deep_are_served_in_the_list_and_by_id()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740606","text":"Probe beside a deep JSON body"}""");
        emulator.Time.Advance(TimeSpan.FromMinutes(1));
        await Send(emulator, SendEndpointTests.DeepJson(64, "Probe 64 levels deep in JSON"));

        await ShouldServeDeepFields(emulator, "Probe 64 levels deep in JSON", "Probe beside a deep JSON body");
    }

    [Fact]
    public async Task Fields_of_an_XML_body_64_levels_deep_are_served_in_the_list_and_by_id()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740606","text":"Probe beside a deep XML body"}""");
        emulator.Time.Advance(TimeSpan.FromMinutes(1));
        using var response = await emulator.Send(
            SendEndpointTests.DeepXml(64, "Probe 64 levels deep in XML"),
            contentType: "application/xml");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        await ShouldServeDeepFields(emulator, "Probe 64 levels deep in XML", "Probe beside a deep XML body");
    }

    [Fact]
    public async Task Each_message_of_a_list_has_its_send_objects_fields_and_the_whole_body_as_its_request()
    {
        await using var emulator = new EmulatorFactory();
        const string json = """[{"to":"sms:+46701740605","text":"The first","subject":"Acme"},{"to":"sms:+46701740606","text":"The second"}]""";
        var jobId = await Send(emulator, json);

        using var list = await Get(emulator, "/api/messages");

        var messages = list.RootElement.GetProperty("messages")
            .EnumerateArray()
            .ToList();
        messages.Should().HaveCount(2).And.AllSatisfy(message =>
        {
            message.GetProperty("jobId").GetString().Should().Be(jobId);
            message.GetProperty("warnings")[0].GetProperty("code").GetString().Should().Be("body-is-a-list");
            message.GetProperty("request").GetString().Should().Be(json);
        });
        messages
            .Select(message => message.GetProperty("fields").GetProperty("text").GetString())
            .Should().Equal("The second", "The first");
        messages[0].GetProperty("fields").TryGetProperty("subject", out _).Should().BeFalse();
        messages[1].GetProperty("fields").GetProperty("subject").GetString().Should().Be("Acme");
    }

    [Fact]
    public async Task A_message_on_another_channel_has_its_channel_and_address_and_no_sms_parts()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"email:test.user@example.se","subject":"Your order","text":"Shipped","html":"<p>Shipped</p>"}""");

        using var message = await Get(emulator, $"/api/messages/{id}");

        var root = message.RootElement;
        root.GetProperty("channel").GetString().Should().Be("email");
        root.GetProperty("to").GetString().Should().Be("test.user@example.se");
        root.GetProperty("toAsSent").GetString().Should().Be("email:test.user@example.se");
        root.GetProperty("text").GetString().Should().Be("Shipped");
        root.GetProperty("sender").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("parts").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("duplicateOf").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("blockedReason").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("reports").GetArrayLength().Should().Be(0);
        root.GetProperty("fields").GetProperty("subject").GetString().Should().Be("Your order");
        root.GetProperty("state").GetString().Should().Be("sent");
    }

    [Theory]
    [InlineData("fax:+46701740606", "fax")]
    [InlineData("mms:+46701740606", "mms")]
    [InlineData("voice:+46701740606", "voice")]
    [InlineData("group:box.abc123", "group")]
    public async Task Each_channel_is_written_in_lower_case(string address, string channel)
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, JsonSerializer.Serialize(new { to = address, text = "Hej" }));

        using var message = await Get(emulator, $"/api/messages/{id}");

        message.RootElement.GetProperty("channel").GetString().Should().Be(channel);
    }

    [Fact]
    public async Task A_scheduled_message_is_listed_as_scheduled_until_it_falls_due()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Senare","scheduled_send_time":"2026-11-07T23:00:00Z"}""");

        (await Total(emulator, "/api/messages?state=scheduled")).Should().Be(1);
        (await Total(emulator, "/api/messages?state=sent")).Should().Be(0);

        emulator.Time.Advance(TimeSpan.FromHours(2));

        (await Total(emulator, "/api/messages?state=sent")).Should().Be(1);
    }

    [Fact]
    public async Task A_due_time_is_served_in_UTC_like_every_other_time()
    {
        await using var emulator = new EmulatorFactory();
        await Send(
            emulator,
            """{"to":"sms:+46701740605","text":"Senare","scheduled_send_time":"2026-11-08T00:30:00+01:00"}""");

        using var list = await Get(emulator, "/api/messages");

        list.RootElement.GetProperty("messages")[0].GetProperty("dueAt").GetString().Should().Be("2026-11-07T23:30:00+00:00");
    }

    [Fact]
    public async Task Messages_filter_by_recipient()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"sms:+46701740606","text":"Hej"}""");

        (await Total(emulator, "/api/messages?to=%2B46701740605")).Should().Be(1);
    }

    [Fact]
    public async Task An_unescaped_plus_in_the_recipient_filter_arrives_as_a_space_and_finds_nothing()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        (await Total(emulator, "/api/messages?to=+46701740605")).Should().Be(0);
    }

    [Fact]
    public async Task A_number_filter_is_compared_as_given()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"fax:0701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"fax:+46701740605","text":"Hej"}""");

        (await Total(emulator, "/api/messages?to=0701740605")).Should().Be(1);
    }

    [Fact]
    public async Task Messages_filter_by_a_search()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, JsonSerializer.Serialize(new { to = "sms:+46701740605", text = Welcome }));
        await Send(emulator, """{"to":"sms:+46701740605","text":"Din kod är 482913"}""");

        (await Total(emulator, "/api/messages?q=v%C3%A4lkommen")).Should().Be(1);
    }

    [Fact]
    public async Task An_unknown_state_is_refused()
    {
        await using var emulator = new EmulatorFactory();
        using var client = emulator.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/messages?state=gone", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        body.RootElement.GetProperty("message").GetString().Should().Be("state must be sent, scheduled or blocked.");
    }

    [Fact]
    public async Task Messages_filter_by_channel()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"email:test.user@example.se","subject":"Hello","text":"Hej"}""");
        await Send(emulator, """{"to":"mms:+46701740605","text":"Hej"}""");

        (await Total(emulator, "/api/messages?channel=email")).Should().Be(1);
        (await Total(emulator, "/api/messages?channel=sms")).Should().Be(1);
        (await Total(emulator, "/api/messages")).Should().Be(3);
    }

    [Fact]
    public async Task An_unknown_channel_is_refused()
    {
        await using var emulator = new EmulatorFactory();
        using var client = emulator.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/messages?channel=telegram", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        body.RootElement.GetProperty("message").GetString().Should().Be("channel must be sms, email, fax, mms, voice or group.");
    }

    [Fact]
    public async Task A_number_filter_matches_every_channel_to_that_number_and_the_channel_narrows_it()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"mms:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"voice:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"fax:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"sms:+46701740606","text":"Hej"}""");

        (await Total(emulator, "/api/messages?to=%2B46701740605")).Should().Be(4);
        (await Total(emulator, "/api/messages?channel=sms&to=%2B46701740605")).Should().Be(1);
    }

    [Fact]
    public async Task An_e_mail_address_filter_is_compared_as_given()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"email:test.user@example.se","subject":"Hello","text":"Hej"}""");
        await Send(emulator, """{"to":"email:other.user@example.se","subject":"Hello","text":"Hej"}""");

        (await Total(emulator, "/api/messages?to=test.user%40example.se")).Should().Be(1);
        (await Total(emulator, "/api/messages?to=test.user@example.se")).Should().Be(1);
    }

    [Fact]
    public async Task A_group_filter_is_compared_as_given()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"group:box.abc123","text":"Hej"}""");
        await Send(emulator, """{"to":"group:12345","text":"Hej"}""");

        (await Total(emulator, "/api/messages?to=box.abc123")).Should().Be(1);
        (await Total(emulator, "/api/messages?to=12345")).Should().Be(1);
    }

    [Fact]
    public async Task The_search_finds_a_message_on_another_channel_by_its_subject()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"email:test.user@example.se","subject":"Your order","text":"Shipped"}""");

        (await Total(emulator, "/api/messages?q=order")).Should().Be(1);
    }

    [Fact]
    public async Task A_held_back_message_is_blocked_and_names_the_message_it_duplicates()
    {
        await using var emulator = new EmulatorFactory();
        var first = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        var second = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var held = await Get(emulator, $"/api/messages/{second}");
        using var original = await Get(emulator, $"/api/messages/{first}");

        held.RootElement.GetProperty("state").GetString().Should().Be("blocked");
        held.RootElement.GetProperty("duplicateOf").GetString().Should().Be(first);
        held.RootElement.GetProperty("blockedReason").GetString().Should().Be("duplicate");
        original.RootElement.GetProperty("duplicateOf").ValueKind.Should().Be(JsonValueKind.Null);
        original.RootElement.GetProperty("blockedReason").ValueKind.Should().Be(JsonValueKind.Null);
        original.RootElement
            .EnumerateObject()
            .Select(property => property.Name)
            .SkipWhile(name => !string.Equals(name, "state", StringComparison.Ordinal))
            .Take(4)
            .Should().Equal("state", "duplicateOf", "blockedReason", "channel");
    }

    [Fact]
    public async Task A_not_numeric_number_is_blocked_for_not_being_numeric_and_duplicates_nothing()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+4670174062X","text":"Hej"}""");

        using var message = await Get(emulator, $"/api/messages/{id}");

        message.RootElement.GetProperty("state").GetString().Should().Be("blocked");
        message.RootElement.GetProperty("blockedReason").GetString().Should().Be("numberNotNumeric");
        message.RootElement.GetProperty("duplicateOf").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("""{"to":"sms:+","text":"Hej"}""", "notANumber")]
    [InlineData("""{"to":"sms:","text":"Hej"}""", "missingAddress")]
    public async Task A_plus_alone_and_an_empty_number_are_blocked_for_their_reasons(string body, string expected)
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, body);

        using var message = await Get(emulator, $"/api/messages/{id}");

        message.RootElement.GetProperty("state").GetString().Should().Be("blocked");
        message.RootElement.GetProperty("blockedReason").GetString().Should().Be(expected);
    }

    [Fact]
    public async Task Messages_filter_by_the_blocked_state()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej då"}""");

        (await Total(emulator, "/api/messages?state=blocked")).Should().Be(1);
        (await Total(emulator, "/api/messages?state=sent")).Should().Be(2);
        (await Total(emulator, "/api/messages")).Should().Be(3);
    }

    [Fact]
    public async Task With_holding_back_off_the_blocked_list_is_empty()
    {
        await using var emulator = new EmulatorFactory();
        emulator.Settings["Emulator:BlockDuplicates"] = "false";
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        (await Total(emulator, "/api/messages?state=blocked")).Should().Be(0);
        using var list = await Get(emulator, "/api/messages");
        list.RootElement
            .GetProperty("messages")
            .EnumerateArray()
            .Select(message => message.GetProperty("duplicateOf").ValueKind)
            .Should().OnlyContain(kind => kind == JsonValueKind.Null);
    }

    [Fact]
    public async Task An_unknown_message_is_not_found()
    {
        await using var emulator = new EmulatorFactory();
        using var client = emulator.CreateClient();
        var cancellation = TestContext.Current.CancellationToken;

        using var get = await client.GetAsync(new Uri("/api/messages/nothing", UriKind.Relative), cancellation);
        using var delete = await client.DeleteAsync(new Uri("/api/messages/nothing", UriKind.Relative), cancellation);

        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
        delete.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_message_is_read_and_deleted_by_its_id()
    {
        await using var emulator = new EmulatorFactory();
        using var client = emulator.CreateClient();
        var cancellation = TestContext.Current.CancellationToken;
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using (var message = await Get(emulator, $"/api/messages/{id}"))
        {
            message.RootElement.GetProperty("text").GetString().Should().Be("Hej");
        }

        using var delete = await client.DeleteAsync(new Uri($"/api/messages/{id}", UriKind.Relative), cancellation);

        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Total(emulator, "/api/messages")).Should().Be(0);
    }

    [Fact]
    public async Task Every_message_is_deleted_at_once()
    {
        await using var emulator = new EmulatorFactory();
        using var client = emulator.CreateClient();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"sms:+46701740606","text":"Hej"}""");

        using var delete = await client.DeleteAsync(new Uri("/api/messages", UriKind.Relative), TestContext.Current.CancellationToken);

        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Total(emulator, "/api/messages")).Should().Be(0);
    }

    [Fact]
    public async Task Armed_send_failures_are_read_in_order_as_they_are_spent_and_cleared()
    {
        await using var emulator = new EmulatorFactory();
        using var client = emulator.CreateClient();
        var cancellation = TestContext.Current.CancellationToken;

        (await PutText(client, "/api/send-failures", """[{"status":503,"count":2},{"status":429,"delaySeconds":5}]"""))
            .Should().Be("""[{"status":503,"remaining":2,"delaySeconds":0},{"status":429,"remaining":1,"delaySeconds":5}]""");

        using (await emulator.Send("""{"to":"sms:+46701740605","text":"Hej"}"""))
        {
            (await GetText(client, "/api/send-failures"))
                .Should().Be("""[{"status":503,"remaining":1,"delaySeconds":0},{"status":429,"remaining":1,"delaySeconds":5}]""");
        }

        using var cleared = await client.DeleteAsync(new Uri("/api/send-failures", UriKind.Relative), cancellation);

        cleared.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await GetText(client, "/api/send-failures")).Should().Be("[]");
    }

    [Fact]
    public async Task Send_failures_armed_for_a_number_are_read_and_cleared_on_their_own_and_with_everything()
    {
        await using var emulator = new EmulatorFactory();
        using var client = emulator.CreateClient();
        var cancellation = TestContext.Current.CancellationToken;
        await PutText(client, "/api/send-failures/+46701740605", """[{"status":503}]""");
        await PutText(client, "/api/send-failures/+46701740606", """[{"status":401}]""");

        (await GetText(client, "/api/send-failures")).Should().Be("[]");
        (await GetText(client, "/api/send-failures/+46701740605")).Should().Be("""[{"status":503,"remaining":1,"delaySeconds":0}]""");

        using (await client.DeleteAsync(new Uri("/api/send-failures/+46701740605", UriKind.Relative), cancellation))
        {
            (await GetText(client, "/api/send-failures/+46701740605")).Should().Be("[]");
            (await GetText(client, "/api/send-failures/+46701740606")).Should().Be("""[{"status":401,"remaining":1,"delaySeconds":0}]""");
        }

        using (await client.DeleteAsync(new Uri("/api/send-failures", UriKind.Relative), cancellation))
        {
            (await GetText(client, "/api/send-failures/+46701740606")).Should().Be("[]");
        }
    }

    [Fact]
    public async Task Deleting_every_message_leaves_armed_send_failures_as_they_are()
    {
        await using var emulator = new EmulatorFactory();
        using var client = emulator.CreateClient();
        var cancellation = TestContext.Current.CancellationToken;
        await PutText(client, "/api/send-failures", """[{"status":503,"delaySeconds":30}]""");

        using var delete = await client.DeleteAsync(new Uri("/api/messages", UriKind.Relative), cancellation);

        (await GetText(client, "/api/send-failures")).Should().Be("""[{"status":503,"remaining":1,"delaySeconds":30}]""");
    }

    [Theory]
    [InlineData("PUT", "/api/send-failures", """{"status":503}""", "application/json", 400, """{"message":"The request body is missing or is not the JSON this endpoint takes."}""")]
    [InlineData("POST", "/api/messages/nothing/reports", "{", "application/json", 400, """{"message":"The request body is missing or is not the JSON this endpoint takes."}""")]
    [InlineData("POST", "/api/messages/nothing/reports", "", "application/json", 400, """{"message":"The request body is missing or is not the JSON this endpoint takes."}""")]
    [InlineData("PUT", "/api/send-failures", "[]", "text/plain", 415, """{"message":"The request body must be JSON."}""")]
    public async Task A_request_whose_body_the_read_API_cannot_read_is_answered_with_its_error_body(
        string method,
        string path,
        string body,
        string contentType,
        int status,
        string answer)
    {
        await using var emulator = new EmulatorFactory();
        using var client = emulator.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, contentType),
        };

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be((HttpStatusCode)status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be(answer);
    }

    [Fact]
    public async Task The_event_socket_announces_each_change()
    {
        await using var emulator = new EmulatorFactory();
        using var timeout = Timeout();
        using var socket = await ConnectToEvents(emulator, timeout.Token);

        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        var added = await Receive(socket, timeout.Token);

        using var client = emulator.CreateClient();
        using var deleted = await client.DeleteAsync(new Uri("/api/messages", UriKind.Relative), timeout.Token);
        var cleared = await Receive(socket, timeout.Token);

        added.Should().Be((WebSocketMessageType.Text, """{"kind":"added"}"""));
        cleared.Should().Be((WebSocketMessageType.Text, """{"kind":"cleared"}"""));
    }

    [Fact]
    public async Task The_event_socket_answers_a_clients_close()
    {
        await using var emulator = new EmulatorFactory();
        using var timeout = Timeout();
        using var socket = await ConnectToEvents(emulator, timeout.Token);

        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, timeout.Token);

        socket.State.Should().Be(WebSocketState.Closed);
    }

    [Fact]
    public async Task The_event_socket_closes_when_the_emulator_stops()
    {
        await using var emulator = new EmulatorFactory();
        using var timeout = Timeout();
        using var socket = await ConnectToEvents(emulator, timeout.Token);

        emulator.Services
            .GetRequiredService<IHostApplicationLifetime>()
            .StopApplication();
        var (type, _) = await Receive(socket, timeout.Token);

        type.Should().Be(WebSocketMessageType.Close);
        socket.CloseStatus.Should().Be(WebSocketCloseStatus.EndpointUnavailable);
    }

    [Fact]
    public async Task A_client_that_never_answers_does_not_hold_the_emulators_shutdown()
    {
        using var log = new RequestLog("/api/events");
        await using var emulator = new EmulatorFactory();
        await using var logged = WithLog(emulator, log);
        using var timeout = Timeout();
        using var socket = await ConnectToEvents(logged, timeout.Token);

        logged.Services
            .GetRequiredService<IHostApplicationLifetime>()
            .StopApplication();

        await log.Finished.WaitAsync(timeout.Token);
    }

    [Fact]
    public async Task A_client_that_is_gone_ends_its_event_socket_without_an_error()
    {
        using var log = new RequestLog("/api/events");
        await using var emulator = new EmulatorFactory();
        await using var logged = WithLog(emulator, log);
        using var timeout = Timeout();
        using var socket = await ConnectToEvents(logged, timeout.Token);

        socket.Dispose();
        logged.Services
            .GetRequiredService<IHostApplicationLifetime>()
            .StopApplication();
        await log.Finished.WaitAsync(timeout.Token);

        log.Errors.Should().BeEmpty();
    }

    [Fact]
    public async Task A_get_of_the_events_without_a_websocket_is_answered_400()
    {
        await using var emulator = new EmulatorFactory();
        using var timeout = Timeout();
        using var client = emulator.CreateClient();

        using var response = await client.GetAsync(
            new Uri("/api/events", UriKind.Relative),
            HttpCompletionOption.ResponseHeadersRead,
            timeout.Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync(timeout.Token);
        body.Should().Be("""{"message":"Connect to this endpoint with a WebSocket."}""");
    }

    [Fact]
    public async Task A_reply_is_answered_with_the_message_it_joined_and_its_posts()
    {
        await using var emulator = new EmulatorFactory();
        var jobId = await Send(emulator, """{"to":"sms:+46701740605","text":"Svara JA","reply_to":"https://example.se/replies"}""");

        using var response = await PostReply(emulator, """{"from":"+46701740605","to":"+46701740698","text":"JA"}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var reply = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = reply.RootElement;
        root.GetProperty("id").GetString().Should().MatchRegex("^[0-9a-f]{12}1[0-9a-f]{3}[89ab][0-9a-f]{15}$");
        root.GetProperty("messageId").GetString().Should().Be(jobId);
        root.GetProperty("receivedAt").GetString().Should().Be("2026-11-07T22:00:00+00:00");
        root.GetProperty("from").GetString().Should().Be("+46701740605");
        root.GetProperty("text").GetString().Should().Be("JA");
        var post = root.GetProperty("posts").EnumerateArray().Should().ContainSingle().Subject;
        post.GetProperty("at").GetString().Should().Be("2026-11-07T22:00:00+00:00");
        post.GetProperty("target").GetString().Should().Be("https://example.se/replies");
        post.GetProperty("sent").GetBoolean().Should().BeTrue();
        post.GetProperty("outcome").GetString().Should().Be("200 OK");
        post.GetProperty("failedReason").ValueKind.Should().Be(JsonValueKind.Null);
        using var body = JsonDocument.Parse(post.GetProperty("body").GetString()!);
        body.RootElement.GetProperty("text").GetString().Should().Be("JA");
    }

    [Fact]
    public async Task A_message_lists_its_replies_oldest_first()
    {
        await using var emulator = new EmulatorFactory();
        var jobId = await Send(emulator, """{"to":"sms:+46701740605","text":"Svara JA","reply_to":"https://example.se/replies"}""");
        using (await PostReply(emulator, """{"from":"+46701740605","to":"+46701740698","text":"Ja"}"""))
        {
        }

        emulator.Time.Advance(TimeSpan.FromSeconds(1));
        using (await PostReply(emulator, """{"from":"+46701740605","to":"+46701740698","text":"Nej"}"""))
        {
        }

        using var message = await Get(emulator, $"/api/messages/{jobId}");

        message.RootElement.GetProperty("replies").EnumerateArray()
            .Select(reply => reply.GetProperty("text").GetString())
            .Should().Equal("Ja", "Nej");
    }

    [Fact]
    public async Task A_message_without_replies_has_an_empty_list()
    {
        await using var emulator = new EmulatorFactory();
        var jobId = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var message = await Get(emulator, $"/api/messages/{jobId}");
        using var list = await Get(emulator, "/api/messages");

        message.RootElement.GetProperty("replies").GetArrayLength().Should().Be(0);
        list.RootElement.GetProperty("messages").EnumerateArray()
            .Select(listed => listed.GetProperty("replies").GetArrayLength())
            .Should().Equal(0);
    }

    [Fact]
    public async Task A_reply_that_joins_no_message_is_answered_404_with_why()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await PostReply(emulator, """{"from":"+46701740605","to":"+46701740698","text":"JA"}""");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be(
            """{"message":"No SMS that went out to +46701740605 shows the reply number +46701740698; a reply joins the newest one that does."}""");
    }

    [Theory]
    [InlineData("""{"from":"0701740605","to":"+46701740698","text":"JA"}""", "from must be + followed by digits: the number the reply comes from.")]
    [InlineData("""{"from":"+46 70 174 06 05","to":"+46701740698","text":"JA"}""", "from must be + followed by digits: the number the reply comes from.")]
    [InlineData("""{"from":"+46701740605","to":"Acme","text":"JA"}""", "to must be + followed by digits: the reply number it is sent to.")]
    [InlineData("""{"from":"+46701740605","to":"+46701740698","text":""}""", "text must not be empty.")]
    [InlineData("""{"from":"+46701740605","to":"+46701740698"}""", "text must not be empty.")]
    public async Task A_reply_asked_for_wrongly_is_answered_400_with_why(string json, string message)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await PostReply(emulator, json);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        answer.RootElement.GetProperty("message").GetString().Should().Be(message);
    }

    private static async Task<HttpResponseMessage> PostReply(EmulatorFactory emulator, string json)
    {
        using var client = emulator.CreateClient();
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        return await client.PostAsync(new Uri("/api/replies", UriKind.Relative), content, TestContext.Current.CancellationToken);
    }

    /// <summary>The errors the emulator logs, and when it has finished a request to one path.</summary>
    private sealed class RequestLog(string path) : ILoggerProvider, ILogger
    {
        private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ConcurrentQueue<string> Errors { get; } = new();

        public Task Finished => _finished.Task;

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            if (logLevel >= LogLevel.Error)
            {
                Errors.Enqueue($"{message} {exception?.Message}");
            }

            if (message.StartsWith("Request finished", StringComparison.Ordinal) &&
                message.Contains(path, StringComparison.Ordinal))
            {
                _finished.TrySetResult();
            }
        }

        public void Dispose()
        {
        }
    }

    /// <summary>A socket that never answers fails its test rather than hanging it.</summary>
    private static CancellationTokenSource Timeout()
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        return timeout;
    }

    private static WebApplicationFactory<Program> WithLog(EmulatorFactory emulator, RequestLog log) =>
        emulator.WithWebHostBuilder(builder => builder.ConfigureLogging(logging => logging.AddProvider(log)));

    private static Task<WebSocket> ConnectToEvents(
        WebApplicationFactory<Program> emulator,
        CancellationToken cancellationToken) =>
        emulator.Server
            .CreateWebSocketClient()
            .ConnectAsync(new Uri("ws://localhost/api/events"), cancellationToken);

    private static async Task<(WebSocketMessageType Type, string Text)> Receive(
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[256];
        var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);

        return (result.MessageType, Encoding.UTF8.GetString(buffer, 0, result.Count));
    }

    /// <summary>Sends a plain message, then a minute later the detailed one, and returns the detailed one as listed.</summary>
    private static async Task<JsonElement> SendTwo(EmulatorFactory emulator)
    {
        await Send(emulator, """{"to":"sms:+46701740606","text":"Först"}""");
        emulator.Time.Advance(TimeSpan.FromMinutes(1));
        await Send(emulator, Detailed);

        using var list = await Get(emulator, "/api/messages");

        return list.RootElement.GetProperty("messages")[0].Clone();
    }

    private static async Task<string> Send(
        EmulatorFactory emulator,
        string json,
        string user = "tester",
        string contentType = "application/json")
    {
        using var response = await emulator.Send(json, user, contentType);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return answer.RootElement.GetProperty("job_id").GetString()!;
    }

    private static async Task<JsonDocument> Get(EmulatorFactory emulator, string path)
    {
        using var client = emulator.CreateClient();
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// The newest message, sent 64 levels deep, is listed beside the shallow one and read by its id with its
    /// <c>echo</c> as sent.
    /// </summary>
    private static async Task ShouldServeDeepFields(EmulatorFactory emulator, string deepText, string shallowText)
    {
        var echo = SendEndpointTests.DeepEcho(64);

        using var list = await GetDeep(emulator, "/api/messages");

        var messages = list.RootElement.GetProperty("messages");
        list.RootElement.GetProperty("total").GetInt32().Should().Be(2);
        messages
            .EnumerateArray()
            .Select(message => message.GetProperty("text").GetString())
            .Should().Equal(deepText, shallowText);
        messages[0].GetProperty("fields").GetProperty("echo").GetRawText().Should().Be(echo);

        using var message = await GetDeep(emulator, $"/api/messages/{messages[0].GetProperty("id").GetString()}");

        message.RootElement.GetProperty("fields").GetProperty("echo").GetRawText().Should().Be(echo);
    }

    /// <summary>Reads an answer deeper than <see cref="JsonDocument"/> reads by default.</summary>
    private static async Task<JsonDocument> GetDeep(EmulatorFactory emulator, string path)
    {
        using var client = emulator.CreateClient();
        using var response = await client.GetAsync(
            new Uri(path, UriKind.Relative),
            TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            new JsonDocumentOptions { MaxDepth = 128 });
    }

    private static async Task<string> PutText(HttpClient client, string path, string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await client.PutAsync(new Uri(path, UriKind.Relative), content, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<string> GetText(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<int> Total(EmulatorFactory emulator, string path)
    {
        using var list = await Get(emulator, path);

        return list.RootElement.GetProperty("total").GetInt32();
    }
}
