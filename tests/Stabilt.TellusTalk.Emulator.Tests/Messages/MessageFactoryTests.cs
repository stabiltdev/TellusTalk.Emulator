using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Parts;
using Stabilt.TellusTalk.Emulator.Requests;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Tests.Messages;

public sealed class MessageFactoryTests
{
    private const string Welcome =
        "Välkommen till tjänsten! Vi har tagit emot din intresseanmälan och en av våra koordinatorer ringer dig inom två " +
        "arbetsdagar. Logga in med e-post för att följa ärendet och se vilka dokument vi behöver från dig.";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 7, 22, 0, 0, TimeSpan.Zero));

    [Fact]
    public void A_recipient_on_sms_is_an_sms_with_its_sms_part()
    {
        var message = Create("""{"to":"sms:+46701740605","text":"Hej"}""").Messages.Single();

        message.To.Should().Be(new Recipient(MessageChannel.Sms, "+46701740605", "sms:+46701740605"));
        message.Sms.Should().NotBeNull();
        message.Sms!.MaxParts.Should().Be(8);
    }

    [Fact]
    public void A_recipient_on_another_channel_has_no_sms_part_and_the_text_as_sent()
    {
        var message = Create("""{"to":"email:test.user@example.se","text":"Svara: redirect=https://example.se/quiz","sms_header":"[Test] "}""").Messages.Single();

        message.Sms.Should().BeNull();
        message.Text.Should().Be("Svara: redirect=https://example.se/quiz");
    }

    [Fact]
    public void The_job_counts_every_recipient_whatever_its_channel()
    {
        var job = Create("""{"to":["sms:+46701740605","email:test.user@example.se","group:box.abc123"],"text":"Hej"}""");

        job.Size.Should().Be(3);
        job.Messages.Should().HaveCount(3);
        job.Messages.Should().AllSatisfy(message => message.JobId.Should().Be(job.JobId));
        job.Messages
            .Select(message => message.Id)
            .Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Only_the_sms_carries_the_sms_warnings()
    {
        var job = Create("""{"to":["sms:+46701740605","email:test.user@example.se"],"text":"Hej","sms_originator_text":"ProbeProbe12","unknown":1}""");

        job.Messages[0].Warnings
            .Select(warning => warning.Code)
            .Should().Equal(WarningCodes.UnknownField, WarningCodes.OriginatorTextTooLong);
        job.Messages[1].Warnings
            .Select(warning => warning.Code)
            .Should().Equal(WarningCodes.UnknownField);
    }

    [Fact]
    public void Every_message_of_a_request_carries_its_field_and_to_warnings()
    {
        var job = Create("""{"to":["sms:+46701740605","email:test.user@example.se","fax:+46 70 174 06 06"],"text":"Hej","unknown":1}""");

        job.Messages.Should().HaveCount(3).And.AllSatisfy(message => message.Warnings
            .Select(warning => warning.Code)
            .Should().Equal(WarningCodes.SpacesRemoved, WarningCodes.UnknownField));
    }

    [Fact]
    public void An_e_mail_with_a_long_subject_carries_no_sender_warning()
    {
        var message = Create("""{"to":"email:test.user@example.se","subject":"Your order has shipped","text":"Hej"}""").Messages.Single();

        message.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void A_single_recipients_message_takes_the_jobs_id()
    {
        var job = Create("""{"to":"sms:+46701740605","text":"Hej"}""");

        job.Messages.Should().ContainSingle().Which.Id.Should().Be(job.JobId);
    }

    [Fact]
    public void Each_of_several_recipients_gets_a_message_of_its_own_in_the_same_job()
    {
        var job = Create("""{"to":["sms:+46701740605","sms:+46701740606"],"text":"Hej"}""");

        job.Messages.Should().HaveCount(2);
        job.Messages.Should().AllSatisfy(message => message.JobId.Should().Be(job.JobId));
        job.Messages
            .Select(message => message.Id)
            .Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void A_list_of_send_objects_is_one_job_of_every_recipient_of_each_in_the_lists_order()
    {
        var job = CreateList("""[{"to":["sms:+46701740605","sms:+46701740606"],"text":"The first"},{"to":"email:test.user@example.se","text":"The second"}]""");

        job.Size.Should().Be(3);
        job.Messages
            .Select(message => message.To.AsSent)
            .Should().Equal("sms:+46701740605", "sms:+46701740606", "email:test.user@example.se");
        job.Messages
            .Select(message => message.Text)
            .Should().Equal("The first", "The first", "The second");
        job.Messages.Should().AllSatisfy(message => message.JobId.Should().Be(job.JobId));
        job.Messages
            .Select(message => message.Id)
            .Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Each_message_of_a_list_keeps_its_own_send_object_and_the_whole_body_as_it_arrived()
    {
        const string json = """[{"to":"sms:+46701740605","text":"The first","sms_originator_text":"Acme"},{"to":"sms:+46701740606","text":"The second"}]""";

        var job = CreateList(json);

        job.Messages
            .Select(message => message.Request.OriginatorText)
            .Should().Equal("Acme", null);
        job.Messages[0].Sms!.Sender.Display.Should().Be("Acme");
        job.Messages.Should().AllSatisfy(message => message.RawRequest.Should().Be(json));
    }

    [Fact]
    public void Each_send_object_of_a_list_is_scheduled_by_its_own_time()
    {
        var job = CreateList("""[{"to":"sms:+46701740605","text":"Later","scheduled_send_time":"2026-11-08T12:00:00Z"},{"to":"sms:+46701740606","text":"Now"}]""");

        job.Messages[0].DueAt.Should().Be(new DateTimeOffset(2026, 11, 8, 12, 0, 0, TimeSpan.Zero));
        job.Messages[1].DueAt.Should().BeNull();
    }

    [Fact]
    public void A_list_of_one_send_object_to_one_recipient_takes_the_jobs_id()
    {
        var job = CreateList("""[{"to":"sms:+46701740605","text":"Hej"}]""");

        job.Size.Should().Be(1);
        job.Messages.Should().ContainSingle().Which.Id.Should().Be(job.JobId);
    }

    [Fact]
    public void The_header_goes_above_the_text_after_a_blank_line_and_the_parts_are_counted_on_all_three()
    {
        var message = Create("""{"to":"sms:+46701740605","text":"Hej","sms_header":"[Test]"}""").Messages.Single();

        message.Text.Should().Be("[Test]\n\nHej");
        message.Sms!.Body.Should().Be("Hej");
        message.Sms.Parts.Length.Should().Be(13, "brackets are in the GSM extension table and take two septets each");
    }

    [Fact]
    public void A_header_and_a_text_of_158_characters_take_two_parts()
    {
        var message = Create(Json(new { to = "sms:+46701740605", text = new string('a', 158), sms_header = "H" }))
            .Messages.Single();

        message.Sms!.Parts.Count.Should().Be(2);
    }

    [Fact]
    public void An_empty_header_adds_no_blank_line()
    {
        var message = Create("""{"to":"sms:+46701740605","text":"Hej","sms_header":""}""").Messages.Single();

        message.Text.Should().Be("Hej");
    }

    [Fact]
    public void Redirect_and_the_view_token_are_sent_and_counted_as_written()
    {
        var text = "Svara här: redirect=https://example.se/" + new string('a', 140) + " eller läs --LINK_VIEW--";

        var message = Create(Json(new { to = "sms:+46701740605", text })).Messages.Single();

        message.Text.Should().Be(text);
        message.Sms!.Parts.Length.Should().Be(text.Length);
        message.Sms.Parts.Count.Should().Be(2);
    }

    [Fact]
    public void A_character_outside_the_GSM_alphabet_under_gsm_sends_the_text_as_UCS2_with_a_warning()
    {
        var text = "Probe ł " + new string('0', 92);

        var message = Create(Json(new { to = "sms:+46701740605", text, sms_character_set = "gsm" })).Messages.Single();

        message.Sms!.Parts.CharacterSet.Should().Be(SmsCharacterSet.Ucs2);
        message.Sms.Parts.Count.Should().Be(2);
        message.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.GsmUnsupportedCharacters);
    }

    [Fact]
    public void A_text_needing_more_parts_than_allowed_is_cut_to_what_fits_them_with_a_warning()
    {
        var message = Create(Json(new { to = "sms:+46701740605", text = Welcome, sms_max_parts = 1 })).Messages.Single();

        message.Text.Should().Be(Welcome[..160]);
        message.Sms!.Parts.Count.Should().Be(1);
        message.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.MaxPartsExceeded);
    }

    [Fact]
    public void A_whole_number_written_as_a_string_in_sms_max_parts_cuts_the_text()
    {
        var message = Create(Json(new { to = "sms:+46701740605", text = Welcome, sms_max_parts = "1" }))
            .Messages.Single();

        message.Text.Should().Be(Welcome[..160]);
        message.Sms!.Parts.Count.Should().Be(1);
        message.Warnings.Should().Contain(warning => warning.Code == WarningCodes.MaxPartsExceeded);
    }

    [Fact]
    public void Binary_content_needing_more_parts_than_allowed_is_kept_whole_with_a_warning()
    {
        var content = string.Concat(Enumerable.Repeat("41", 141));

        var body = new
        {
            to = "sms:+46701740605",
            text = content,
            sms_character_set = "binary",
            sms_udh = "050003CC0201",
            sms_max_parts = 1,
        };

        var message = Create(Json(body)).Messages.Single();

        message.Text.Should().Be(content);
        message.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.MaxPartsExceeded);
    }

    [Fact]
    public void Without_sms_max_parts_the_users_max_number_of_parts_cuts_the_text()
    {
        var message = Create(
                Json(new { to = "sms:+46701740605", text = Welcome }),
                new EmulatorOptions { SmsMaxParts = 1 })
            .Messages.Single();

        message.Text.Should().Be(Welcome[..160]);
        message.Sms!.MaxParts.Should().Be(1);
        message.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.MaxPartsExceeded);
    }

    [Theory]
    [InlineData(1, 2, 2)]
    [InlineData(2, 1, 1)]
    public void Sms_max_parts_holds_over_the_users_max_number_of_parts_either_way(int setting, int requested, int parts)
    {
        var message = Create(
                Json(new { to = "sms:+46701740605", text = Welcome, sms_max_parts = requested }),
                new EmulatorOptions { SmsMaxParts = setting })
            .Messages.Single();

        message.Sms!.MaxParts.Should().Be(requested);
        message.Sms.Parts.Count.Should().Be(parts);
    }

    [Fact]
    public void Without_max_parts_the_default_of_eight_applies()
    {
        var message = Create(Json(new { to = "sms:+46701740605", text = Welcome })).Messages.Single();

        message.Sms!.MaxParts.Should().Be(8);
        message.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void A_message_scheduled_for_later_waits()
    {
        var message = Create("""{"to":"sms:+46701740605","text":"Hej","scheduled_send_time":"2026-11-07T23:00:00Z"}""").Messages.Single();

        message.DueAt.Should().Be(new DateTimeOffset(2026, 11, 7, 23, 0, 0, TimeSpan.Zero));
        message.StateAt(_time.GetUtcNow()).Should().Be(MessageState.Scheduled);
    }

    [Fact]
    public void A_message_scheduled_in_the_past_is_sent_at_once()
    {
        var message = Create("""{"to":"sms:+46701740605","text":"Hej","scheduled_send_time":"2026-11-07T21:00:00Z"}""").Messages.Single();

        message.DueAt.Should().BeNull();
        message.StateAt(_time.GetUtcNow()).Should().Be(MessageState.Sent);
    }

    [Fact]
    public void A_message_keeps_the_user_the_request_and_every_warning()
    {
        const string body = """{"to":"sms:+46 70 174 06 05","text":"Hej","sms_originator_source":"text","sms_originator_text":"ProbeProbe12"}""";

        var message = Create(body).Messages.Single();

        message.UserName.Should().Be("tester");
        message.RawRequest.Should().Be(body);
        message.Warnings
            .Select(warning => warning.Code)
            .Should().BeEquivalentTo([WarningCodes.SpacesRemoved, WarningCodes.OriginatorTextTooLong]);
    }

    [Fact]
    public void Single_thread_beside_another_source_than_replysms_is_warned_about()
    {
        var message = Create("""{"to":"sms:+46701740605","text":"Hej","subject":"Acme","sms_single_thread":true}""").Messages.Single();

        message.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.SingleThreadWithoutReplySms);
    }

    [Fact]
    public void Single_thread_beside_a_named_other_source_than_replysms_is_warned_about()
    {
        var message = Create("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"text","sms_originator_text":"Probe","sms_single_thread":true}""").Messages.Single();

        message.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.SingleThreadWithoutReplySms);
    }

    [Fact]
    public void Single_thread_without_sender_fields_is_warned_about_when_the_sms_sender_is_not_replysms()
    {
        var message = Create("""{"to":"sms:+46701740605","text":"Hej","sms_single_thread":true}""", new EmulatorOptions { SmsSender = "text:Acme" }).Messages.Single();

        message.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.SingleThreadWithoutReplySms);
    }

    [Fact]
    public void Single_thread_without_sender_fields_is_warned_about_when_the_sms_sender_is_subject()
    {
        var message = Create("""{"to":"sms:+46701740605","text":"Hej","sms_single_thread":true}""", new EmulatorOptions { SmsSender = "subject" }).Messages.Single();

        message.Warnings.Should().ContainSingle().Which.Text.Should().Contain("Sender setting");
    }

    [Fact]
    public void Single_thread_without_sender_fields_is_not_warned_about_when_the_sms_sender_is_replysms()
    {
        var message = Create("""{"to":"sms:+46701740605","text":"Hej","sms_single_thread":true}""").Messages.Single();

        message.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void Single_thread_beside_replysms_is_not_warned_about()
    {
        var message = Create("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"replysms","subject":"Acme","sms_single_thread":true}""").Messages.Single();

        message.Warnings.Should().BeEmpty();
    }

    private SendJob Create(string json, EmulatorOptions? options = null)
    {
        using var document = JsonDocument.Parse(json);
        var request = SendRequestReader.Read(document.RootElement).Should().BeOfType<Accepted>().Subject.Request;
        var factory = new MessageFactory(_time, Options.Create(options ?? new EmulatorOptions()));

        return factory.Create([request], "tester", json, "application/json");
    }

    private SendJob CreateList(string json)
    {
        using var document = JsonDocument.Parse(json);
        var requests = SendRequestReader.Read(document.RootElement).Should().BeOfType<AcceptedList>().Subject.Requests;
        var factory = new MessageFactory(_time, Options.Create(new EmulatorOptions()));

        return factory.Create(requests, "tester", json, "application/json");
    }

    private static string Json(object value) => JsonSerializer.Serialize(value);
}
