using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Reports;
using Stabilt.TellusTalk.Emulator.Tests.Support;

namespace Stabilt.TellusTalk.Emulator.Tests.Reports;

public sealed class ReportSenderTests
{
    private const string Uuid1 = "^[0-9a-f]{12}1[0-9a-f]{3}[89ab][0-9a-f]{15}$";

    [Fact]
    public async Task A_report_is_posted_as_JSON_to_a_url_with_TellusTalks_headers()
    {
        await using var emulator = new EmulatorFactory();
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":"https://example.se/reports"}""");

        var attempts = await Sender(emulator).Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        var received = emulator.Reports.Received.Should().ContainSingle().Subject;
        received.Method.Should().Be(HttpMethod.Post);
        received.Uri.Should().Be(new Uri("https://example.se/reports"));
        received.Headers["Content-Type"].Should().Be("application/json");
        received.Headers["Accept"].Should().Be("*/*");
        received.Headers["webpages-request-id"].Should().MatchRegex(Uuid1);
        received.Headers["x-webpages-request-id"].Should().Be(received.Headers["webpages-request-id"]);
        received.Headers["User-Agent"].Should().Contain("TellusTalk.Emulator");
        using var body = JsonDocument.Parse(received.Body);
        body.RootElement.GetProperty("log_status").GetString().Should().Be("txtDELIVERED");

        attempts.Should().ContainSingle().Which.Should().Be(new ReportAttempt(
            emulator.Time.GetUtcNow(),
            ReportStatus.Delivered,
            "https://example.se/reports",
            Sent: true,
            "200 OK",
            FailedReason: null));
    }

    [Fact]
    public async Task A_JSON_report_is_written_as_Pythons_json_dumps_writes_it()
    {
        await using var emulator = new EmulatorFactory();
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Hej åäö","report_to":"https://example.se/reports"}""");

        await Sender(emulator).Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        var body = emulator.Reports.Received.Should().ContainSingle().Subject.Body;
        body.Should().StartWith(
            """{"log_status": "txtDELIVERED", "log_status_code": 22, "failed_reason": "", "article_id": "SMS_Sent", "to_protocol": "SMS", "to_address": "sms:+46701740605", "to_name": null, """);
        body.Should().Contain("\"text\": \"Hej \\u00e5\\u00e4\\u00f6\", ");
    }

    [Fact]
    public async Task A_header_in_the_addresss_settings_is_sent_as_given()
    {
        await using var emulator = new EmulatorFactory();
        var message = await Sent(emulator, JsonSerializer.Serialize(new
        {
            to = "sms:+46701740605",
            text = "Hej",
            report_to = """https:{"headers":{"Authorization":"Basic dGVzdDp0ZXN0"}}://example.se/reports""",
        }));

        await Sender(emulator).Send(message, ReportStatus.Failed, TestContext.Current.CancellationToken);

        emulator.Reports.Received.Should().ContainSingle().Which.Headers["Authorization"].Should().Be("Basic dGVzdDp0ZXN0");
    }

    [Fact]
    public async Task A_report_carries_no_trace_context_of_the_emulators_own()
    {
        var received = new TaskCompletionSource<IReadOnlyDictionary<string, string>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var receiver = await Receiver(received);
        await using var emulator = new EmulatorFactory { ReportsOverTheNetwork = true };
        var message = await Sent(emulator, JsonSerializer.Serialize(new
        {
            to = "sms:+46701740605",
            text = "Hej",
            report_to = $"{receiver.Urls.Single()}/reports",
        }));

        // A report asked for through the read API is sent within the activity of that request.
        using var activity = new Activity("A request to the read API");
        activity.AddBaggage("probe", "baggage");
        activity.TraceStateString = "probe=tracestate";
        activity.Start();
        await Sender(emulator).Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        (await received.Task).Should().NotContainKeys("traceparent", "tracestate", "baggage");
    }

    [Fact]
    public async Task E_mail_and_SMS_report_addresses_are_not_sent_to()
    {
        await using var emulator = new EmulatorFactory();
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":["email:ops@example.se","sms:+46701740698"]}""");

        var attempts = await Sender(emulator).Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        emulator.Reports.Received.Should().BeEmpty();
        attempts.Should().SatisfyRespectively(
            email => email.Should().Match<ReportAttempt>(attempt => !attempt.Sent && attempt.Outcome.Contains("e-mail")),
            sms => sms.Should().Match<ReportAttempt>(attempt => !attempt.Sent && attempt.Outcome.Contains("SMS")));
        attempts.Should().OnlyContain(attempt => attempt.FailedReason == null);
    }

    [Fact]
    public async Task A_report_format_TellusTalk_was_not_seen_writing_is_not_sent()
    {
        await using var emulator = new EmulatorFactory();
        var message = await Sent(emulator, JsonSerializer.Serialize(new
        {
            to = "sms:+46701740605",
            text = "Hej",
            report_to = """https:{"content_type":"text/plain"}://example.se/reports""",
        }));

        var attempts = await Sender(emulator).Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        emulator.Reports.Received.Should().BeEmpty();
        attempts.Should().ContainSingle().Which.Outcome.Should().Be("Not sent: TellusTalk was not seen writing a text/plain report.");
    }

    [Fact]
    public async Task The_content_type_in_the_settings_is_matched_regardless_of_case()
    {
        await using var emulator = new EmulatorFactory();
        var message = await Sent(emulator, JsonSerializer.Serialize(new
        {
            to = "sms:+46701740605",
            text = "Hej",
            report_to = """https:{"content_type":"Application/XML"}://example.se/reports""",
        }));

        await Sender(emulator)
            .Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        emulator.Reports.Received.Should().ContainSingle().Which.Headers["Content-Type"].Should().Be("application/xml");
    }

    [Fact]
    public async Task A_report_is_posted_as_XML_when_the_address_asks_for_it()
    {
        await using var emulator = new EmulatorFactory();
        var message = await Sent(emulator, JsonSerializer.Serialize(new
        {
            to = "sms:+46701740605",
            text = "Hej",
            report_to = """https:{"content_type":"application/xml"}://example.se/reports""",
        }));

        await Sender(emulator)
            .Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        var received = emulator.Reports.Received.Should().ContainSingle().Subject;
        received.Headers["Content-Type"].Should().Be("application/xml");
        received.Body.Should().StartWith("<root><log_status>txtDELIVERED</log_status>");
    }

    [Fact]
    public async Task A_report_is_posted_as_a_form_when_the_address_asks_for_it()
    {
        await using var emulator = new EmulatorFactory();
        var message = await Sent(emulator, JsonSerializer.Serialize(new
        {
            to = "sms:+46701740605",
            text = "Hej",
            report_to = """https:{"content_type":"application/x-www-form-urlencoded"}://example.se/reports""",
        }));

        await Sender(emulator)
            .Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        var received = emulator.Reports.Received.Should().ContainSingle().Subject;
        received.Headers["Content-Type"].Should().Be("application/x-www-form-urlencoded");
        received.Body.Should().StartWith("article_id=SMS_Sent&");
    }

    [Fact]
    public async Task The_receivers_answer_is_recorded()
    {
        await using var emulator = new EmulatorFactory();
        emulator.Reports.Answer = HttpStatusCode.InternalServerError;
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":"https://example.se/reports"}""");

        var attempts = await Sender(emulator).Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        attempts.Should().ContainSingle().Which.Should().Match<ReportAttempt>(attempt => attempt.Sent && attempt.Outcome == "500 Internal Server Error");
    }

    [Fact]
    public async Task A_receivers_201_counts_as_a_delivered_report()
    {
        await using var emulator = new EmulatorFactory();
        emulator.Reports.Answer = HttpStatusCode.Created;
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":"https://example.se/reports"}""");

        var attempts = await Sender(emulator)
            .Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        var attempt = attempts.Should().ContainSingle().Subject;
        attempt.Sent.Should().BeTrue();
        attempt.Outcome.Should().Be("201 Created");
        attempt.FailedReason.Should().BeNull();
    }

    [Theory]
    [InlineData(HttpStatusCode.Accepted, "HTTPError: Error Code: 202\nreason: Accepted")]
    [InlineData(HttpStatusCode.NoContent, "HTTPError: Error Code: 204\nreason: No Content")]
    [InlineData(HttpStatusCode.Unauthorized, "HTTPError: Error Code: 401\nreason: Unauthorized")]
    [InlineData(HttpStatusCode.InternalServerError, "HTTPError: Error Code: 500\nreason: Internal Server Error")]
    public async Task A_receivers_answer_other_than_200_and_201_fails_the_report_with_TellusTalks_reason(
        HttpStatusCode answer,
        string failedReason)
    {
        await using var emulator = new EmulatorFactory();
        emulator.Reports.Answer = answer;
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":"https://example.se/reports"}""");

        var attempts = await Sender(emulator)
            .Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        attempts.Should().ContainSingle().Which.FailedReason.Should().Be(failedReason);
    }

    [Fact]
    public async Task A_receiver_that_does_not_answer_in_time_fails_the_report_with_TellusTalks_reason()
    {
        await using var emulator = new EmulatorFactory();
        emulator.Reports.TimesOut = true;
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":"https://example.se/reports"}""");

        var attempts = await Sender(emulator)
            .Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        var attempt = attempts.Should().ContainSingle().Subject;
        attempt.Sent.Should().BeFalse();
        attempt.Outcome.Should().Be("Not delivered: the receiver did not answer in time.");
        attempt.FailedReason.Should().Be("RequestError: Internal request timed out, url: https://example.se/reports");
    }

    [Fact]
    public async Task An_unreachable_receiver_is_recorded_as_not_delivered()
    {
        await using var emulator = new EmulatorFactory();
        emulator.Reports.Unreachable = true;
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":"https://example.se/reports"}""");

        var attempts = await Sender(emulator).Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        attempts.Should().ContainSingle().Which.Should().Match<ReportAttempt>(attempt => !attempt.Sent && attempt.Outcome.StartsWith("Not delivered:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(
        "https://report.invalid/reports",
        "RequestError: OSError (type=ClientConnectorDNSError; ex=-2 Cannot connect to host report.invalid:443 ssl:default [Name or service not known]), url: https://report.invalid/reports")]
    [InlineData(
        "http://report.invalid:8080/reports",
        "RequestError: OSError (type=ClientConnectorDNSError; ex=-2 Cannot connect to host report.invalid:8080 ssl:default [Name or service not known]), url: http://report.invalid:8080/reports")]
    public async Task A_receiver_whose_host_does_not_resolve_fails_the_report_with_TellusTalks_reason(
        string reportTo,
        string failedReason)
    {
        await using var emulator = new EmulatorFactory();
        emulator.Reports.UnresolvableHosts.Add("report.invalid");
        var message = await Sent(emulator, JsonSerializer.Serialize(new { to = "sms:+46701740605", text = "Hej", report_to = reportTo }));

        var attempts = await Sender(emulator)
            .Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        var attempt = attempts.Should().ContainSingle().Subject;
        attempt.Sent.Should().BeFalse();
        attempt.Outcome.Should().StartWith("Not delivered:");
        attempt.FailedReason.Should().Be(failedReason);
    }

    [Fact]
    public async Task A_host_that_does_not_resolve_on_the_network_gets_TellusTalks_reason()
    {
        await using var emulator = new EmulatorFactory { ReportsOverTheNetwork = true };
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":"http://report.invalid/reports"}""");

        var attempts = await Sender(emulator)
            .Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        attempts.Should().ContainSingle().Which.FailedReason.Should().Be(
            "RequestError: OSError (type=ClientConnectorDNSError; ex=-2 Cannot connect to host report.invalid:80 ssl:default [Name or service not known]), url: http://report.invalid/reports");
    }

    [Fact]
    public async Task A_receiver_that_refuses_the_connection_gets_no_failed_reason()
    {
        await using var emulator = new EmulatorFactory();
        emulator.Reports.Unreachable = true;
        var message = await Sent(emulator, """{"to":"sms:+46701740605","text":"Hej","report_to":"https://example.se/reports"}""");

        var attempts = await Sender(emulator)
            .Send(message, ReportStatus.Delivered, TestContext.Current.CancellationToken);

        attempts.Should().ContainSingle().Which.FailedReason.Should().BeNull();
    }

    private static ReportSender Sender(EmulatorFactory emulator) => emulator.Services.GetRequiredService<ReportSender>();

    /// <summary>A receiver on the loopback interface that hands over the headers of the first request it takes.</summary>
    private static async Task<WebApplication> Receiver(TaskCompletionSource<IReadOnlyDictionary<string, string>> received)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var receiver = builder.Build();
        receiver.Run(context =>
        {
            received.TrySetResult(context.Request.Headers.ToDictionary(
                header => header.Key,
                header => header.Value.ToString(),
                StringComparer.OrdinalIgnoreCase));

            return Task.CompletedTask;
        });
        await receiver.StartAsync(TestContext.Current.CancellationToken);

        return receiver;
    }

    private static async Task<Message> Sent(EmulatorFactory emulator, string json)
    {
        using var response = await emulator.Send(json);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return emulator.Services
            .GetRequiredService<MessageStore>()
            .List()
            .Single();
    }
}
