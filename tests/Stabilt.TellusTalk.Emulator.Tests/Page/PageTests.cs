using System.Net;
using System.Text.Json;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Replies;
using Stabilt.TellusTalk.Emulator.Tests.Support;

namespace Stabilt.TellusTalk.Emulator.Tests.Page;

public sealed class PageTests
{
    private const string Welcome =
        "Välkommen till tjänsten! Vi har tagit emot din intresseanmälan och en av våra koordinatorer ringer dig inom två " +
        "arbetsdagar. Logga in med e-post för att följa ärendet och se vilka dokument vi behöver från dig.";

    [Fact]
    public async Task The_page_is_titled_and_counts_each_tab()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"sms:+46701740606","text":"Hej"}""");

        using var page = await Page(emulator);

        page.Title.Should().Be("TellusTalk Emulator");
        page.QuerySelector("#tabs a[data-tab='sent'] .count")!.TextContent.Should().Be("2");
        page.QuerySelector("#tabs a[data-tab='scheduled'] .count")!.TextContent.Should().Be("0");
        page.QuerySelector("#tabs a[data-tab='blocked'] .count")!.TextContent.Should().Be("0");
    }

    [Fact]
    public async Task A_held_back_message_is_counted_on_the_blocked_tab_and_not_on_the_sent_tab()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var page = await Page(emulator);

        page.QuerySelector("#tabs a[data-tab='sent'] .count")!.TextContent.Should().Be("1");
        page.QuerySelector("#tabs a[data-tab='blocked'] .count")!.TextContent.Should().Be("1");
    }

    [Fact]
    public async Task The_blocked_tab_lists_held_back_messages_and_links_to_the_message_each_duplicates()
    {
        await using var emulator = new EmulatorFactory();
        var first = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        var second = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var page = await Page(emulator, "?tab=blocked");

        var row = page.QuerySelectorAll("#list a.tt-row").Should().ContainSingle().Subject;
        row.GetAttribute("href").Should().Be($"/?tab=blocked&id={second}");
        page.QuerySelector("#tabs a[data-tab='blocked']")!.ClassList.Should().Contain("on");
        page.QuerySelector("form#search input[name='tab']")!.GetAttribute("value").Should().Be("blocked");
        var detail = page.QuerySelector("#detail")!;
        detail.TextContent.Should().Contain("Held back as a duplicate of");
        detail.QuerySelector(".tt-phone .note")!.TextContent.Should().Be("Not sent");
        detail.QuerySelector("a[href]")!.GetAttribute("href").Should().Be($"/?tab=sent&id={first}");
    }

    [Fact]
    public async Task A_message_held_back_against_a_scheduled_send_links_to_the_scheduled_tab()
    {
        await using var emulator = new EmulatorFactory();
        var first = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","scheduled_send_time":"2026-11-07T22:10:00Z"}""");
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var page = await Page(emulator, "?tab=blocked");

        var link = page.QuerySelector("#detail a[href]")!;
        link.GetAttribute("href").Should().Be($"/?tab=scheduled&id={first}");
        link.TextContent.Should().Be(first);
    }

    [Fact]
    public async Task A_message_held_back_against_a_deleted_send_shows_its_id_without_a_link()
    {
        await using var emulator = new EmulatorFactory();
        var first = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        using var client = emulator.CreateClient();
        using var deleted = await client.DeleteAsync(new Uri($"/api/messages/{first}", UriKind.Relative), TestContext.Current.CancellationToken);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var page = await Page(emulator, "?tab=blocked");

        var detail = page.QuerySelector("#detail")!;
        detail.QuerySelector("a[href]").Should().BeNull();
        Collapsed(detail.TextContent).Should().Contain($"Held back as a duplicate of {first}.");
    }

    [Fact]
    public async Task The_detail_of_a_held_back_message_shows_when_its_original_was_received()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");
        emulator.Time.Advance(TimeSpan.FromSeconds(30));
        await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var page = await Page(emulator, "?tab=blocked");

        var line = page.QuerySelectorAll("#detail .tt-sub").Single(paragraph => paragraph.TextContent.Contains("Held back", StringComparison.Ordinal));
        line.QuerySelector("time")!.GetAttribute("datetime").Should().Be("2026-11-07T22:00:00Z");
        Collapsed(line.TextContent).Should().EndWith("(received 22:00 UTC).");
    }

    [Fact]
    public async Task The_detail_says_a_not_numeric_number_was_not_sent()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+4670174062X","text":"Hej"}""");

        using var page = await Page(emulator, "?tab=blocked");

        var detail = page.QuerySelector("#detail")!;
        detail.QuerySelectorAll(".tt-sub")
            .Select(paragraph => Collapsed(paragraph.TextContent))
            .Should().Contain("Not sent: the number is not numeric (txtNUMBER_NOT_NUMERIC).");
        detail.QuerySelector(".tt-phone .note")!.TextContent.Should().Be("Not sent");
        detail.TextContent.Should().NotContain("Held back");
    }

    [Theory]
    [InlineData("""{"to":"sms:+","text":"Hej"}""", "Not sent: the number is a + alone (txtNOT_A_NUMBER).")]
    [InlineData("""{"to":"sms:","text":"Hej"}""", "Not sent: the number is empty (txtMISSING_ADDRESS).")]
    public async Task The_detail_says_a_plus_alone_or_an_empty_number_was_not_sent(string body, string expected)
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, body);

        using var page = await Page(emulator, "?tab=blocked");

        page.QuerySelector("#detail")!.QuerySelectorAll(".tt-sub")
            .Select(paragraph => Collapsed(paragraph.TextContent))
            .Should().Contain(expected);
    }

    [Fact]
    public async Task An_empty_blocked_tab_says_nothing_is_blocked()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Nu"}""");

        using var page = await Page(emulator, "?tab=blocked");

        page.QuerySelector("#detail")!.TextContent.Trim().Should().Be("Nothing is blocked.");
    }

    [Fact]
    public async Task A_blocked_report_attempt_reads_blocked()
    {
        await using var emulator = new EmulatorFactory();
        const string request = """{"to":"sms:+46701740605","text":"Hej","report_to":"https://example.se/reports"}""";
        await Send(emulator, request);
        await Send(emulator, request);
        await emulator.Reports.WaitFor(1);

        using var page = await PageWith(emulator, "?tab=blocked", "#reports .tt-status");

        var status = page.QuerySelector("#reports .tt-status")!;
        status.TextContent.Should().Be("Blocked");
        status.ClassList.Should().Contain("blocked").And.NotContain("delivered");
    }

    [Fact]
    public async Task A_row_shows_the_recipient_the_sender_and_the_start_of_the_text_and_links_to_the_message()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, Json(new { to = "sms:+46701740605", text = Welcome, sms_originator_source = "text", sms_originator_text = "Probe" }));

        using var page = await Page(emulator);

        var row = page.QuerySelector("#list a.tt-row")!;
        row.GetAttribute("href").Should().Be($"/?tab=sent&id={id}");
        row.GetAttribute("data-id").Should().Be(id);
        row.QuerySelector(".num")!.TextContent.Should().Be("+46701740605");
        row.QuerySelector(".from")!.TextContent.Should().Be("Probe");
        row.QuerySelector(".prev")!.TextContent.Should().StartWith("Välkommen till tjänsten!");
    }

    [Fact]
    public async Task The_detail_shows_the_text_in_its_parts_with_the_legend_and_the_sender()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, Json(new { to = "sms:+46701740605", text = Welcome, sms_originator_source = "text", sms_originator_text = "Probe" }));

        using var page = await Page(emulator, $"?id={id}");

        var detail = page.QuerySelector("#detail")!;
        detail.QuerySelector(".tt-bubble mark")!.TextContent.Should().StartWith("följa ärendet");
        detail.QuerySelector(".tt-bubble")!.TextContent.Should().Be(Welcome);
        var legend = detail.QuerySelector(".legend")!.TextContent;
        legend.Should().Contain("2 parts of at most 8, GSM characters").And.Contain("209 characters, 97 left in part 2");
        detail.TextContent.Should().Contain("From Probe, shown as a name.");
    }

    [Fact]
    public async Task The_legend_and_the_sender_line_follow_the_message()
    {
        await using var emulator = new EmulatorFactory();
        var single = await Send(emulator, """{"to":"sms:+46701740605","text":"Tack 😊","sms_originator_source":"number","sms_originator_number":"+46701740699"}""");

        using var page = await Page(emulator, $"?id={single}");

        var detail = page.QuerySelector("#detail")!;
        detail.QuerySelector(".legend")!.TextContent.Should().Contain("1 part of at most 8, Unicode characters");
        detail.TextContent.Should().Contain("From +46701740699, shown as a number.");
    }

    [Fact]
    public async Task The_phone_and_the_sender_line_show_the_first_eleven_characters_of_a_longer_name()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","sms_originator_text":"ProbeProbe12"}""");

        using var page = await Page(emulator, $"?id={id}");

        var detail = page.QuerySelector("#detail")!;
        detail.QuerySelector(".tt-phone .name")!.TextContent.Should().Be("ProbeProbe1");
        detail.TextContent.Should().Contain("From ProbeProbe1, shown as a name.");
    }

    [Fact]
    public async Task A_message_without_sender_fields_says_the_sender_setting_decides()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail")!.TextContent.Should().Contain("The request has no sender field, so the user's Sender setting decides.");
    }

    [Fact]
    public async Task A_field_TellusTalk_chose_without_a_source_is_explained()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","subject":"Probe"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail")!.TextContent.Should().Contain("The request named no source, so TellusTalk chose subject.");
    }

    [Fact]
    public async Task An_empty_field_without_a_source_is_explained_as_showing_the_reply_number()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","subject":""}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail")!.TextContent.Should().Contain("The request named no source and subject is empty, so the reply number is shown.");
    }

    [Fact]
    public async Task An_empty_text_field_without_a_source_is_explained_by_the_field_name()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","sms_originator_text":""}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail")!.TextContent.Should().Contain("The request named no source and sms_originator_text is empty, so the reply number is shown.");
    }

    [Fact]
    public async Task A_text_field_TellusTalk_chose_without_a_source_is_explained_by_the_field_name()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","sms_originator_text":"Probe"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail")!.TextContent.Should().Contain("The request named no source, so TellusTalk chose sms_originator_text.");
    }

    [Fact]
    public async Task Replysms_is_explained_as_showing_the_reply_number()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"replysms"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail")!.TextContent.Should().Contain("The request asked for replysms, so the reply number is shown.");
    }

    [Fact]
    public async Task A_named_source_with_its_value_has_no_note()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"text","sms_originator_text":"Probe"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail")!.TextContent.Should().NotContain("The request named").And.NotContain("The request asked").And.NotContain("The request has");
    }

    [Fact]
    public async Task A_message_with_warnings_is_marked_in_the_list_and_lists_them_in_the_detail()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46 70 174 06 05","text":"Hej","sms_orginator_text":"Probe"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#list a.tt-row.warned").Should().NotBeNull();
        page.QuerySelectorAll("#detail .tt-warnings li")
            .Select(item => item.TextContent)
            .Should().SatisfyRespectively(
                first => first.Should().Contain("TellusTalk removes them"),
                second => second.Should().Contain("TellusTalk accepts it and ignores it"));
    }

    [Fact]
    public async Task A_report_address_with_settings_shows_the_url_and_masks_header_values()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, Json(new
        {
            to = "sms:+46701740605",
            text = "Hej",
            report_to = """https:{"headers":{"Authorization":"Basic dGVzdDp0ZXN0"}}://example.se/reports""",
        }));

        using var page = await Page(emulator, $"?id={id}");

        var detail = page.QuerySelector("#detail")!.TextContent;
        detail.Should().Contain("https://example.se/reports").And.Contain("Authorization: ••••••");
        page.QuerySelector("#detail dl")!.TextContent.Should().NotContain("dGVzdDp0ZXN0");
    }

    [Fact]
    public async Task A_report_address_and_each_of_its_settings_read_as_words_of_their_own()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, Json(new
        {
            to = "sms:+46701740605",
            text = "Hej",
            report_to = """https:{"content_type":"application/xml","headers":{"Authorization":"Basic dGVzdDp0ZXN0"}}://example.se/reports""",
        }));

        using var page = await Page(emulator, $"?id={id}");

        Collapsed(page.QuerySelector("#detail .tt-addresses li")!.TextContent)
            .Should().Be("https://example.se/reports as application/xml Authorization: ••••••");
    }

    [Fact]
    public async Task A_message_with_a_report_address_offers_a_delivered_and_a_failed_report()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":"https://example.se/reports"}""");

        using var page = await Page(emulator, $"?id={id}");

        var reports = page.QuerySelector("#detail .tt-reports")!;
        reports.TextContent.Should().Contain("None yet.");
        reports.QuerySelectorAll("button[data-report]")
            .Select(button => (button.GetAttribute("data-report"), button.GetAttribute("data-id")))
            .Should().Equal(("delivered", id), ("failed", id));
    }

    [Fact]
    public async Task The_detail_lists_each_report_attempt_with_its_status_target_and_outcome()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":["https://example.se/reports","email:ops@example.se"]}""");
        using var client = emulator.CreateClient();
        using var report = await client.PostAsJsonAsync(
            new Uri($"/api/messages/{id}/reports", UriKind.Relative),
            new { status = "failed" },
            TestContext.Current.CancellationToken);
        report.StatusCode.Should().Be(HttpStatusCode.OK);

        using var page = await Page(emulator, $"?id={id}");

        var attempts = page.QuerySelectorAll("#detail .tt-reports li");
        attempts.Should().HaveCount(2);
        attempts[0].TextContent.Should().Contain("Failed").And.Contain("https://example.se/reports").And.Contain("200 OK");
        attempts[0].QuerySelector("time")!.GetAttribute("datetime").Should().Be("2026-11-07T22:00:00Z");
        attempts[1].TextContent.Should().Contain("ops@example.se").And.Contain("Not sent: the emulator sends no e-mail.");
        attempts[1].ClassList.Should().Contain("unsent");
        page.QuerySelectorAll("#detail .tt-reports .failed-reason").Should().BeEmpty();
    }

    [Fact]
    public async Task A_report_attempt_TellusTalk_would_log_as_failed_shows_its_reason()
    {
        await using var emulator = new EmulatorFactory();
        emulator.Reports.Answer = HttpStatusCode.NoContent;
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":"https://example.se/reports"}""");
        using var client = emulator.CreateClient();
        using var report = await client.PostAsJsonAsync(
            new Uri($"/api/messages/{id}/reports", UriKind.Relative),
            new { status = "delivered" },
            TestContext.Current.CancellationToken);
        report.StatusCode.Should().Be(HttpStatusCode.OK);

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail .tt-reports li .failed-reason")!.TextContent
            .Should().Be("TellusTalk logs it failed: HTTPError: Error Code: 204\nreason: No Content");
    }

    [Fact]
    public async Task A_message_without_a_report_address_shows_no_reports()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail .tt-reports").Should().BeNull();
    }

    [Fact]
    public async Task The_newest_SMS_from_a_reply_number_has_a_reply_field_that_posts_from_its_recipient()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Svara JA"}""");

        using var page = await Page(emulator, $"?id={id}");

        var bar = page.QuerySelector("#detail form#reply-bar")!;
        bar.GetAttribute("method").Should().Be("post");
        bar.GetAttribute("action").Should().Be("/replies");
        bar.QuerySelector("input[type='hidden'][name='id']")!.GetAttribute("value").Should().Be(id);
        bar.QuerySelector("input[type='hidden'][name='from']")!.GetAttribute("value").Should().Be("+46701740605");
        bar.QuerySelector("input[type='hidden'][name='to']")!.GetAttribute("value").Should().Be("+46701740698");
        bar.QuerySelector("input[name='text']")!.HasAttribute("required").Should().BeTrue();
    }

    [Fact]
    public async Task An_older_SMS_of_the_conversation_links_to_the_newest_instead_of_a_reply_field()
    {
        await using var emulator = new EmulatorFactory();
        var older = await Send(emulator, """{"to":"sms:+46701740605","text":"Svara JA"}""");
        emulator.Time.Advance(TimeSpan.FromMinutes(1));
        var newest = await Send(emulator, """{"to":"sms:+46701740605","text":"Svara NEJ"}""");

        using var page = await Page(emulator, $"?id={older}");

        var bar = page.QuerySelector("#detail #reply-bar")!;
        bar.LocalName.Should().NotBe("form");
        bar.QuerySelector("a")!.GetAttribute("href").Should().Be($"/?tab=sent&id={newest}");
    }

    [Fact]
    public async Task An_SMS_shown_with_a_name_keeps_the_phones_inert_bar()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","sms_originator_text":"Acme"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#reply-bar").Should().BeNull();
        page.QuerySelector("#detail .tt-phone .reply")!.TextContent.Should().Be("Text message");
    }

    [Fact]
    public async Task An_SMS_to_a_recipient_kept_as_written_keeps_the_phones_inert_bar()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:0046701740605","text":"Svara JA"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail .tt-phone").Should().NotBeNull();
        page.QuerySelector("#reply-bar").Should().BeNull();
        page.QuerySelector("#detail .tt-phone .reply")!.TextContent.Should().Be("Text message");
    }

    [Theory]
    [InlineData("scheduled")]
    [InlineData("blocked")]
    public async Task A_scheduled_or_held_back_SMS_from_a_reply_number_keeps_the_phones_inert_bar(string tab)
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Svara JA"}""");
        await Send(emulator, """{"to":"sms:+46701740605","text":"Svara JA"}""");
        await Send(emulator, """{"to":"sms:+46701740605","text":"Svara NEJ","scheduled_send_time":"2026-11-07T23:00:00Z"}""");

        using var page = await Page(emulator, $"?tab={tab}");

        page.QuerySelector("#reply-bar").Should().BeNull();
        page.QuerySelector("#detail .tt-phone .reply")!.TextContent.Should().Be("Text message");
    }

    [Fact]
    public async Task A_reply_posted_without_the_script_returns_to_the_message_it_joined()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Svara JA"}""");
        using var client = emulator.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["id"] = id,
            ["from"] = "+46701740605",
            ["to"] = "+46701740698",
            ["text"] = "JA",
        });

        using var response = await client.PostAsync(
            new Uri("/replies", UriKind.Relative),
            form,
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Found);
        response.Headers.Location!.OriginalString.Should().Be($"/?tab=sent&id={id}");
        emulator.Services
            .GetRequiredService<MessageStore>()
            .Replies(id)
            .Should().ContainSingle().Which.Text.Should().Be("JA");
    }

    [Fact]
    public async Task A_reply_posted_without_the_script_from_an_older_SMS_returns_to_the_newest_it_joined()
    {
        await using var emulator = new EmulatorFactory();
        var older = await Send(emulator, """{"to":"sms:+46701740605","text":"Svara JA"}""");
        emulator.Time.Advance(TimeSpan.FromMinutes(1));
        var newest = await Send(emulator, """{"to":"sms:+46701740605","text":"Svara NEJ"}""");
        using var client = emulator.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["id"] = older,
            ["from"] = "+46701740605",
            ["to"] = "+46701740698",
            ["text"] = "JA",
        });

        using var response = await client.PostAsync(
            new Uri("/replies", UriKind.Relative),
            form,
            TestContext.Current.CancellationToken);

        response.Headers.Location!.OriginalString.Should().Be($"/?tab=sent&id={newest}");
    }

    [Fact]
    public async Task A_reply_shows_in_the_phone_and_with_what_was_posted()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Svara JA","reply_to":"https://example.se/replies"}""");
        var reply = await Reply(emulator, "Ja tack åäö");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#conversation .tt-bubble.mine")!.TextContent.Should().Be("Ja tack åäö");
        var replies = page.QuerySelector("#replies")!;
        Collapsed(replies.TextContent).Should().Contain("From +46701740605").And.Contain("200 OK");
        replies.QuerySelector("code")!.TextContent.Should().Be("https://example.se/replies");
        replies.QuerySelector("pre.sent")!.TextContent.Should().Be(emulator.Reports.Received.Single().Body);
        replies.QuerySelector("pre.readable")!.TextContent.Should().Contain("\"html\": \"Ja tack åäö\"");
        replies.QuerySelectorAll($"input[type='radio'][name='post-{reply.Id}-0']").Should().HaveCount(2);
    }

    [Fact]
    public async Task A_failed_reply_post_shows_the_reason_TellusTalk_logs_a_failed_report_with()
    {
        await using var emulator = new EmulatorFactory();
        emulator.Reports.Answer = HttpStatusCode.InternalServerError;
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Svara JA","reply_to":"https://example.se/replies"}""");
        await Reply(emulator, "JA");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#replies .failed-reason")!.TextContent
            .Should().Be("Failed as TellusTalk logs a failed report: HTTPError: Error Code: 500\nreason: Internal Server Error");
    }

    [Fact]
    public async Task A_reply_posted_as_XML_is_shown_as_sent_alone()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, Json(new
        {
            to = "sms:+46701740605",
            text = "Svara JA",
            reply_to = """https:{"content_type":"application/xml"}://example.se/replies""",
        }));
        await Reply(emulator, "JA");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelectorAll("#replies pre").Should().ContainSingle().Which.ClassList.Should().Contain("sent");
        page.QuerySelectorAll("#replies .tt-views").Should().BeEmpty();
    }

    [Fact]
    public async Task A_reply_to_a_message_without_reply_to_says_it_was_not_sent()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Svara JA"}""");
        await Reply(emulator, "JA");

        using var page = await Page(emulator, $"?id={id}");

        var replies = page.QuerySelector("#replies")!;
        replies.TextContent.Should().Contain(
            "Not sent: without reply_to, TellusTalk e-mails a reply to the user's own address, and the emulator sends no e-mail.");
        replies.QuerySelectorAll("pre").Should().BeEmpty();
    }

    [Theory]
    [InlineData("true")]
    [InlineData("\"true\"")]
    public async Task A_flash_SMS_is_marked_right_after_its_number_in_the_row_and_the_title(string flash)
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, $$"""{"to":"sms:+46701740605","text":"Hej","sms_flash":{{flash}}}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector($"#list a.tt-row[data-id='{id}'] .num + .flash-mark").Should().NotBeNull();
        page.QuerySelector("#detail .tt-title > .flash-mark:last-child").Should().NotBeNull();
        page.QuerySelectorAll(".flash-mark").Should().AllSatisfy(mark =>
        {
            mark.GetAttribute("role").Should().Be("img");
            mark.GetAttribute("aria-label").Should().Be("Flash SMS");
        });
    }

    [Theory]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej"}""")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_flash":false}""")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_flash":null}""")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_flash":"false"}""")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_flash":1}""")]
    [InlineData("""{"to":"email:test.user@example.se","text":"Hej","sms_flash":true}""")]
    public async Task Only_an_SMS_with_sms_flash_true_or_the_string_true_is_marked_flash(string body)
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, body);

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector(".flash-mark").Should().BeNull();
    }

    [Fact]
    public async Task Flash_is_not_listed_among_the_details()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","sms_flash":true}""");

        using var page = await Page(emulator, $"?id={id}");

        Details(page).Should().NotContainKeys("Flash", "sms_flash");
    }

    [Fact]
    public async Task The_detail_shows_validity_billing_id_and_echo()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","sms_validity_time":3600,"billing_id":"team1","echo":{"probe":"1"}}""");

        using var page = await Page(emulator, $"?id={id}");

        Details(page).Should().Contain(
        [
            KeyValuePair.Create("Valid for", "3600 seconds"),
            KeyValuePair.Create("Billing id", "team1"),
            KeyValuePair.Create("Echo", """{"probe": "1"}"""),
        ]);
    }

    [Fact]
    public async Task An_echo_object_is_shown_readable_on_one_line()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(
            emulator,
            """{"to":"sms:+46701740605","text":"Hej","echo":{"note":"H\u00E4lsningar \uD83D\uDE0A","ids":[1,2]}}""");

        using var page = await Page(emulator, $"?id={id}");

        Details(page)["Echo"].Should().Be("""{"note": "Hälsningar 😊", "ids": [1, 2]}""");
    }

    [Fact]
    public async Task An_echo_string_is_shown_as_its_text()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","echo":"order 1001"}""");

        using var page = await Page(emulator, $"?id={id}");

        Details(page)["Echo"].Should().Be("order 1001");
    }

    [Fact]
    public async Task The_detail_shows_the_operators_defaults_for_what_a_request_leaves_out()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var page = await Page(emulator, $"?id={id}");

        var details = Details(page);
        details.Should().Contain(KeyValuePair.Create("Valid for", "Operator default"));
        details.Should().NotContainKeys("Billing id", "Echo");
    }

    [Theory]
    [InlineData("1.5", "1 second")]
    [InlineData("true", "1 second")]
    [InlineData("\"60\"", "60 seconds")]
    [InlineData("\" 60 \"", "60 seconds")]
    public async Task The_validity_time_is_shown_as_the_seconds_TellusTalk_reads(string value, string shown)
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, $$"""{"to":"sms:+46701740605","text":"Hej","sms_validity_time":{{value}}}""");

        using var page = await Page(emulator, $"?id={id}");

        Details(page)["Valid for"].Should().Be(shown);
    }

    [Fact]
    public async Task A_forms_validity_time_is_shown_as_the_seconds_TellusTalk_reads()
    {
        await using var emulator = new EmulatorFactory();
        await SendForm(emulator, "to=sms%3A%2B46701740605&text=Hej&sms_validity_time=60");

        using var page = await Page(emulator);

        Details(page)["Valid for"].Should().Be("60 seconds");
    }

    [Fact]
    public async Task A_row_for_another_channel_shows_its_address_channel_and_subject()
    {
        await using var emulator = new EmulatorFactory();
        var email = await Send(emulator, """{"to":"email:test.user@example.se","subject":"Your order","text":"Shipped"}""");
        var fax = await Send(emulator, """{"to":"fax:+46701740606","text":"Invoice 1001 attached"}""");

        using var page = await Page(emulator);

        var emailRow = page.QuerySelector($"#list a.tt-row[data-id='{email}']")!;
        emailRow.QuerySelector(".num")!.TextContent.Should().Be("test.user@example.se");
        emailRow.QuerySelector(".from")!.TextContent.Should().Be("E-mail");
        emailRow.QuerySelector(".prev")!.TextContent.Should().Be("Your order");
        var faxRow = page.QuerySelector($"#list a.tt-row[data-id='{fax}']")!;
        faxRow.QuerySelector(".from")!.TextContent.Should().Be("Fax");
        faxRow.QuerySelector(".prev")!.TextContent.Should().Be("Invoice 1001 attached");
    }

    [Fact]
    public async Task The_detail_for_another_channel_is_plain()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"email:test.user@example.se","subject":"Your order","text":"Shipped","report_to":"https://example.se/reports"}""");

        using var page = await Page(emulator, $"?id={id}");

        var detail = page.QuerySelector("#detail")!;
        detail.QuerySelector(".tt-title")!.TextContent.Should().Be("E-mail to test.user@example.se");
        detail.QuerySelector(".tt-phone").Should().BeNull();
        detail.QuerySelector(".tt-parts").Should().BeNull();
        page.QuerySelector("#reports").Should().BeNull();
        var details = Details(page);
        details.Should().Contain(KeyValuePair.Create("Subject", "Your order")).And.Contain(KeyValuePair.Create("Text", "Shipped")).And.ContainKey("Job id");
        details.Should().NotContainKeys("Flash", "Valid for");
        detail.QuerySelector($"button[data-delete='{id}']").Should().NotBeNull();
    }

    [Fact]
    public async Task The_html_of_a_message_on_another_channel_is_shown_as_text()
    {
        await using var emulator = new EmulatorFactory();
        const string html = "<b>Bold</b><script>alert(1)</script>";
        var id = await Send(emulator, Json(new { to = "email:test.user@example.se", text = "Bold", html }));

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelectorAll("#detail b, #detail script").Should().BeEmpty();
        Details(page)["HTML"].Should().Be(html);
    }

    [Fact]
    public async Task The_request_is_shown_readable_by_default_and_as_sent_on_request()
    {
        await using var emulator = new EmulatorFactory();
        const string body = """{"to":"sms:\u002B46701740605","text":"H\u00E4lsningar"}""";
        var id = await Send(emulator, body);

        using var page = await Page(emulator, $"?id={id}");

        var request = page.QuerySelector("#detail .tt-request")!;
        request.QuerySelector("pre.readable")!.TextContent.Should().Be(
            """
            {
              "to": "sms:+46701740605",
              "text": "Hälsningar"
            }
            """.ReplaceLineEndings("\n"));
        request.QuerySelector("pre.sent")!.TextContent.Should().Be(body);
        request.QuerySelector("#request-readable")!.HasAttribute("checked").Should().BeTrue();
        request.QuerySelector("#request-sent")!.HasAttribute("checked").Should().BeFalse();
        request.QuerySelector("label[for='request-readable']")!.TextContent.Should().Be("Readable");
        request.QuerySelector("label[for='request-sent']")!.TextContent.Should().Be("As sent");
    }

    [Theory]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej"}""")]
    [InlineData("""{"to":"email:test.user@example.se","subject":"Your order","text":"Shipped"}""")]
    public async Task The_delete_button_shares_the_title_s_row_on_every_channel(string body)
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, body);

        using var page = await Page(emulator, $"?id={id}");

        var title = page.QuerySelector("#detail .tt-title")!;
        title.ParentElement!.Children.Should().Contain(element => element.Matches($"button[data-delete='{id}']"));
    }

    [Fact]
    public async Task The_readable_request_masks_header_values_that_the_request_as_sent_keeps()
    {
        await using var emulator = new EmulatorFactory();
        const string body = """{"to":"sms:+46701740605","text":"Hej","report_to":"https:{\"content_type\":\"application/json\",\"headers\":{\"Authorization\":\"Basic dGVzdA==\"}}://example.se/reports","reply_to":["https:{\"headers\":{\"X-Key\":\"secret-1\"}}://example.se/replies"]}""";
        var id = await Send(emulator, body);

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail .tt-request pre.readable")!.TextContent.Should().Be(
            """
            {
              "to": "sms:+46701740605",
              "text": "Hej",
              "report_to": "https:{\"content_type\":\"application/json\",\"headers\":{\"Authorization\":\"••••••\"}}://example.se/reports",
              "reply_to": [
                "https:{\"headers\":{\"X-Key\":\"••••••\"}}://example.se/replies"
              ]
            }
            """.ReplaceLineEndings("\n"));
        page.QuerySelector("#detail .tt-request pre.sent")!.TextContent.Should().Be(body);
    }

    [Fact]
    public async Task An_XML_request_is_shown_readable_as_the_fields_TellusTalk_read_and_as_sent_as_XML()
    {
        await using var emulator = new EmulatorFactory();
        const string body = "<root><to>sms:+46701740605</to><text>Probe XML</text></root>";
        await SendXml(emulator, body);

        using var page = await Page(emulator);

        var request = page.QuerySelector("#detail .tt-request")!;
        request.QuerySelector("p.readable")!.TextContent.Should().Be(
            "The fields as TellusTalk reads them from the XML.");
        request.QuerySelector("pre.readable")!.TextContent.Should().Be(
            """
            {
              "to": "sms:+46701740605",
              "text": "Probe XML"
            }
            """.ReplaceLineEndings("\n"));
        request.QuerySelector("pre.sent")!.TextContent.Should().Be(body);
    }

    [Fact]
    public async Task The_readable_request_of_an_XML_send_masks_header_values()
    {
        await using var emulator = new EmulatorFactory();
        const string body =
            "<root><to>sms:+46701740605</to><text>Hej</text>" +
            "<report_to>https:{\"headers\":{\"Authorization\":\"Basic dGVzdA==\"}}://example.se/reports</report_to>" +
            "</root>";
        await SendXml(emulator, body);

        using var page = await Page(emulator);

        page.QuerySelector("#detail .tt-request pre.readable")!.TextContent.Should().Be(
            """
            {
              "to": "sms:+46701740605",
              "text": "Hej",
              "report_to": "https:{\"headers\":{\"Authorization\":\"••••••\"}}://example.se/reports"
            }
            """.ReplaceLineEndings("\n"));
        page.QuerySelector("#detail .tt-request pre.sent")!.TextContent.Should().Be(body);
    }

    [Fact]
    public async Task A_form_request_is_shown_readable_as_the_fields_TellusTalk_read_and_as_sent_as_a_form()
    {
        await using var emulator = new EmulatorFactory();
        const string body = "to=sms%3A%2B46701740605&text=Probe+form";
        await SendForm(emulator, body);

        using var page = await Page(emulator);

        var request = page.QuerySelector("#detail .tt-request")!;
        request.QuerySelector("p.readable")!.TextContent.Should().Be(
            "The fields as TellusTalk reads them from the form.");
        request.QuerySelector("pre.readable")!.TextContent.Should().Be(
            """
            {
              "to": "sms:+46701740605",
              "text": "Probe form"
            }
            """.ReplaceLineEndings("\n"));
        request.QuerySelector("pre.sent")!.TextContent.Should().Be(body);
    }

    [Fact]
    public async Task The_readable_request_of_a_form_send_masks_header_values()
    {
        await using var emulator = new EmulatorFactory();
        const string body =
            "to=sms%3A%2B46701740605&text=Hej" +
            "&report_to=https%3A%7B%22headers%22%3A%7B%22Authorization%22%3A%22Basic+dGVzdA%3D%3D%22%7D%7D" +
            "%3A%2F%2Fexample.se%2Freports";
        await SendForm(emulator, body);

        using var page = await Page(emulator);

        page.QuerySelector("#detail .tt-request pre.readable")!.TextContent.Should().Be(
            """
            {
              "to": "sms:+46701740605",
              "text": "Hej",
              "report_to": "https:{\"headers\":{\"Authorization\":\"••••••\"}}://example.se/reports"
            }
            """.ReplaceLineEndings("\n"));
        page.QuerySelector("#detail .tt-request pre.sent")!.TextContent.Should().Be(body);
    }

    [Fact]
    public async Task The_readable_request_of_a_list_masks_the_header_values_of_every_send_object()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """[{"to":"sms:+46701740605","text":"The first"},{"to":"sms:+46701740606","text":"The second","report_to":"https:{\"headers\":{\"Authorization\":\"Basic dGVzdA==\"}}://example.se/reports"}]""");
        var first = emulator.Services
            .GetRequiredService<MessageStore>()
            .List(to: "+46701740605")
            .Single();

        using var page = await Page(emulator, $"?id={first.Id}");

        page.QuerySelector("#detail .tt-request pre.readable")!.TextContent
            .Should().Contain("\\\"Authorization\\\":\\\"••••••\\\"").And.NotContain("dGVzdA==");
    }

    [Fact]
    public async Task The_request_is_shown_open_under_a_heading_of_its_own()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var page = await Page(emulator, $"?id={id}");

        var request = page.QuerySelector("#detail .tt-request")!;
        request.Closest("details").Should().BeNull();
        request.QuerySelector("h3")!.TextContent.Should().Be("Request");
    }

    [Fact]
    public async Task The_request_shows_the_content_type_it_was_sent_with()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""", "application/json; charset=utf-8");

        using var page = await Page(emulator, $"?id={id}");

        var head = page.QuerySelector("#detail .tt-request .head")!;
        head.QuerySelector(".content-type")!.TextContent.Should().Be("application/json; charset=utf-8");
        head.QuerySelector("h3")!.TextContent.Should().Be("Request");
    }

    [Theory]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej"}""")]
    [InlineData("""{"to":"email:test.user@example.se","subject":"Your order","text":"Shipped"}""")]
    public async Task Every_channel_shows_its_request_readable_and_as_sent(string body)
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, body);

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail .tt-request pre.readable").Should().NotBeNull();
        page.QuerySelector("#detail .tt-request pre.sent")!.TextContent.Should().Be(body);
    }

    [Fact]
    public async Task The_counts_count_every_channel()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":["sms:+46701740605","email:test.user@example.se"],"text":"Hej"}""");

        using var page = await Page(emulator);

        page.QuerySelector("#tabs a[data-tab='sent'] .count")!.TextContent.Should().Be("2");
    }

    [Fact]
    public async Task The_search_says_it_searches_addresses()
    {
        await using var emulator = new EmulatorFactory();

        using var page = await Page(emulator);

        var search = page.QuerySelector("input[name='q']")!;
        search.GetAttribute("placeholder").Should().Be("Search address or text");
        search.GetAttribute("aria-label").Should().Be("Search address or text");
    }

    [Fact]
    public async Task The_phone_shows_redirect_and_the_view_token_as_written_and_links_nowhere()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(
            emulator,
            """{"to":"sms:+46701740605","text":"Svara här: redirect=https://example.se/quiz eller läs --LINK_VIEW--"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail .tt-bubble")!.TextContent
            .Should().Be("Svara här: redirect=https://example.se/quiz eller läs --LINK_VIEW--");
        page.QuerySelectorAll("#detail .tt-bubble a").Should().BeEmpty();
    }

    [Fact]
    public async Task Markup_in_a_text_is_shown_as_text_and_never_interpreted()
    {
        await using var emulator = new EmulatorFactory();
        const string text = "<b>bold</b><script>alert(1)</script>";
        var id = await Send(emulator, Json(new { to = "sms:+46701740605", text }));

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail .tt-bubble")!.TextContent.Should().Be(text);
        page.QuerySelector("#list .prev")!.TextContent.Should().Be(text);
        page.QuerySelectorAll("#list b, #list script, #detail .tt-bubble b, #detail .tt-bubble script").Should().BeEmpty();
    }

    [Fact]
    public async Task Markup_in_a_later_part_is_shown_as_text_inside_its_part_mark()
    {
        await using var emulator = new EmulatorFactory();
        var text = new string('a', 150) + " <b>bold</b><script>alert(1)</script>";
        var id = await Send(emulator, Json(new { to = "sms:+46701740605", text }));

        using var page = await Page(emulator, $"?id={id}");

        var bubble = page.QuerySelector("#detail .tt-bubble")!;
        bubble.TextContent.Should().Be(text);
        bubble.QuerySelector("mark")!.TextContent.Should().Contain("<script>");
        bubble.QuerySelectorAll("b, script").Should().BeEmpty();
    }

    [Fact]
    public async Task The_phone_leaves_the_SMS_text_readable_to_assistive_technology()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelector("#detail .tt-phone")!.GetAttribute("role").Should().NotBe("img");
    }

    [Fact]
    public async Task The_phone_s_conversation_is_a_region_of_its_own_that_the_keyboard_reaches()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej"}""");

        using var page = await Page(emulator, $"?id={id}");

        var chat = page.QuerySelector("#detail .tt-phone .chat")!;
        chat.GetAttribute("role").Should().Be("region");
        chat.GetAttribute("aria-label").Should().Be("Conversation");
        chat.GetAttribute("tabindex").Should().Be("0");
        chat.QuerySelector(".tt-bubble")!.TextContent.Should().Be("Hej");
    }

    [Fact]
    public async Task The_phone_s_decorations_are_hidden_from_assistive_technology()
    {
        await using var emulator = new EmulatorFactory();
        var id = await Send(emulator, """{"to":"sms:+46701740605","text":"Hej","sms_originator_text":"Acme"}""");

        using var page = await Page(emulator, $"?id={id}");

        page.QuerySelectorAll("#detail .tt-phone :is(.status, .back, .reply, .home)")
            .Should().HaveCount(4).And.AllSatisfy(part => part.GetAttribute("aria-hidden").Should().Be("true"));
    }

    [Fact]
    public async Task The_scheduled_tab_lists_only_scheduled_messages_with_their_due_time()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Nu"}""");
        await Send(emulator, """{"to":"sms:+46701740605","text":"Senare","scheduled_send_time":"2026-11-07T23:00:00Z"}""");

        using var page = await Page(emulator, "?tab=scheduled");

        var row = page.QuerySelectorAll("#list a.tt-row").Should().ContainSingle().Subject;
        row.QuerySelector(".prev")!.TextContent.Should().Be("Senare");
        row.TextContent.Should().Contain("Due");
        row.QuerySelector("time")!.GetAttribute("datetime").Should().Be("2026-11-07T23:00:00Z");
    }

    [Fact]
    public async Task A_search_filters_the_list()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, Json(new { to = "sms:+46701740605", text = Welcome }));
        await Send(emulator, """{"to":"sms:+46701740605","text":"Din kod är 482913"}""");

        using var page = await Page(emulator, "?q=v%C3%A4lkommen");

        page.QuerySelectorAll("#list a.tt-row").Should().ContainSingle();
        page.QuerySelector("form#search input[name='q']")!.GetAttribute("value").Should().Be("välkommen");
    }

    [Fact]
    public async Task An_empty_inbox_says_how_to_fill_it()
    {
        await using var emulator = new EmulatorFactory();

        using var page = await Page(emulator);

        page.QuerySelector("#detail")!.TextContent.Trim().Should().Be("No messages yet. Send one to POST /send/v1 and it shows up here.");
    }

    [Fact]
    public async Task An_empty_scheduled_tab_says_nothing_is_scheduled()
    {
        await using var emulator = new EmulatorFactory();
        await Send(emulator, """{"to":"sms:+46701740605","text":"Nu"}""");

        using var page = await Page(emulator, "?tab=scheduled");

        page.QuerySelector("#detail")!.TextContent.Trim().Should().Be("Nothing is scheduled.");
    }

    /// <summary>The report attempt is recorded after the post, so the page is read again for a bounded while.</summary>
    private static async Task<IHtmlDocument> PageWith(EmulatorFactory emulator, string query, string selector)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            var page = await Page(emulator, query);
            if (page.QuerySelector(selector) is not null)
            {
                return page;
            }

            page.Dispose();
            if (clock.Elapsed > TimeSpan.FromSeconds(5))
            {
                throw new TimeoutException($"{selector} did not appear within five seconds.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }
    }

    private static async Task<IHtmlDocument> Page(EmulatorFactory emulator, string query = "")
    {
        using var client = emulator.CreateClient();
        using var response = await client.GetAsync(new Uri("/" + query, UriKind.Relative), TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        return await new HtmlParser().ParseDocumentAsync(html, TestContext.Current.CancellationToken);
    }

    private static async Task<string> Send(
        EmulatorFactory emulator,
        string json,
        string contentType = "application/json")
    {
        using var response = await emulator.Send(json, contentType: contentType);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return answer.RootElement.GetProperty("job_id").GetString()!;
    }

    private static async Task SendXml(EmulatorFactory emulator, string xml)
    {
        using var response = await emulator.Send(xml, contentType: "application/xml");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task SendForm(EmulatorFactory emulator, string form)
    {
        using var response = await emulator.Send(form, contentType: "application/x-www-form-urlencoded");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<Reply> Reply(EmulatorFactory emulator, string text)
    {
        var reply = await emulator.Services
            .GetRequiredService<ReplySender>()
            .Send("+46701740605", "+46701740698", text, TestContext.Current.CancellationToken);

        return reply!;
    }

    private static string Json(object value) => JsonSerializer.Serialize(value);

    /// <summary>Text with its runs of whitespace made single spaces, as a browser shows the markup's indentation.</summary>
    private static string Collapsed(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The detail's list of terms, each with the text of the description that follows it.</summary>
    private static Dictionary<string, string> Details(IHtmlDocument page) => page
        .QuerySelectorAll("#detail dl dt")
        .ToDictionary(term => term.TextContent.Trim(), term => term.NextElementSibling!.TextContent.Trim(), StringComparer.Ordinal);
}
