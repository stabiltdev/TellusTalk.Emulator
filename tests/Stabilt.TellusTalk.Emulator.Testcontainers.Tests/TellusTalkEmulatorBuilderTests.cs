using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Stabilt.TellusTalk.Emulator.Testcontainers.Tests;

public sealed class TellusTalkEmulatorBuilderTests
{
    [Fact]
    public async Task The_emulator_runs_the_published_image_of_the_packages_own_version()
    {
        // Building needs a Docker endpoint but no Docker that answers: the container is never started.
        await using var emulator = new TellusTalkEmulatorBuilder()
            .WithDockerEndpoint("tcp://127.0.0.1:2375")
            .Build();

        var version = typeof(TellusTalkEmulatorBuilder).Assembly.GetName().Version!.ToString(3);
        emulator.Image.FullName.Should().Be($"ghcr.io/stabiltdev/tellustalk-emulator:{version}");
    }

    [Fact]
    public async Task A_started_emulator_takes_a_send_at_its_base_address_and_serves_it_back()
    {
        await using var emulator = LocalImage.Builder().Build();
        await emulator.StartAsync(TestContext.Current.CancellationToken);
        using var client = Client(emulator);

        await Send(client, """{"to": "sms:+46701740605", "text": "Your code is 482913"}""");

        var message = await OnlyMessage(client);
        message.GetProperty("to").GetString().Should().Be("+46701740605");
        message.GetProperty("text").GetString().Should().Be("Your code is 482913");
    }

    [Fact]
    public async Task A_send_without_a_sender_shows_the_sms_sender()
    {
        await using var emulator = LocalImage.Builder()
            .WithSmsSender(TellusTalkSmsSender.Text("Acme"))
            .Build();
        await emulator.StartAsync(TestContext.Current.CancellationToken);
        using var client = Client(emulator);

        await Send(client, """{"to": "sms:+46701740605", "text": "Your order has shipped."}""");

        var message = await OnlyMessage(client);
        message.GetProperty("sender").GetProperty("shown").GetString().Should().Be("Acme");
    }

    [Fact]
    public async Task The_account_sender_is_shown_on_a_send_without_sender_fields()
    {
        // The alias is kept for existing configurations, so it is called here although it is obsolete.
#pragma warning disable CS0618
        await using var emulator = LocalImage.Builder()
            .WithAccountSender("Acme")
            .Build();
#pragma warning restore CS0618
        await emulator.StartAsync(TestContext.Current.CancellationToken);
        using var client = Client(emulator);

        await Send(client, """{"to": "sms:+46701740605", "text": "Your order has shipped."}""");

        var message = await OnlyMessage(client);
        message.GetProperty("sender").GetProperty("shown").GetString().Should().Be("Acme");
    }

    [Fact]
    public async Task Replysms_shows_the_reply_number()
    {
        await using var emulator = LocalImage.Builder()
            .WithReplyNumbers("+46701740697")
            .Build();
        await emulator.StartAsync(TestContext.Current.CancellationToken);
        using var client = Client(emulator);

        await Send(client, """{"to": "sms:+46701740605", "text": "Your order has shipped.", "sms_originator_source": "replysms"}""");

        var message = await OnlyMessage(client);
        message.GetProperty("sender").GetProperty("shown").GetString().Should().Be("+46701740697");
    }

    [Fact]
    public async Task Reply_numbers_add_to_the_ones_set_before()
    {
        await using var emulator = LocalImage.Builder()
            .WithReplyNumbers("+46701740697")
            .WithReplyNumbers("+46701740696")
            .Build();
        await emulator.StartAsync(TestContext.Current.CancellationToken);
        using var first = Client(emulator, "first:secret");
        using var second = Client(emulator, "second:secret");

        await Send(first, """{"to": "sms:+46701740605", "text": "Your first code is 482913"}""");
        await Send(second, """{"to": "sms:+46701740605", "text": "Your second code is 731904"}""");

        var list = await first.GetFromJsonAsync<JsonElement>(new Uri("api/messages", UriKind.Relative), TestContext.Current.CancellationToken);
        var shown = list
            .GetProperty("messages")
            .EnumerateArray()
            .Select(message => message.GetProperty("sender").GetProperty("shown").GetString())
            .ToList();
        shown.Should().BeEquivalentTo(["+46701740697", "+46701740696"]);
    }

    [Fact]
    public async Task A_failing_number_gets_a_failure_report()
    {
        await using var emulator = LocalImage.Builder()
            .WithFailingNumbers("+46701740698")
            .WithReportDelay(TimeSpan.Zero)
            .Build();
        await emulator.StartAsync(TestContext.Current.CancellationToken);
        using var client = Client(emulator);

        await Send(client, """{"to": "sms:+46701740698", "text": "Your order has shipped.", "report_to": "reports@example.se"}""");

        var report = (await Reported(client)).GetProperty("reports")[0];
        report.GetProperty("status").GetString().Should().Be("failed");
    }

    [Fact]
    public async Task Failing_numbers_from_several_calls_add_up()
    {
        await using var emulator = LocalImage.Builder()
            .WithFailingNumbers("+46701740697")
            .WithFailingNumbers("+46701740698")
            .WithReportDelay(TimeSpan.Zero)
            .Build();
        await emulator.StartAsync(TestContext.Current.CancellationToken);
        using var client = Client(emulator);

        await Send(client, """{"to": "sms:+46701740697", "text": "Your order has shipped.", "report_to": "reports@example.se"}""");

        var report = (await Reported(client)).GetProperty("reports")[0];
        report.GetProperty("status").GetString().Should().Be("failed");
    }

    [Fact]
    public async Task A_report_waits_for_the_report_delay()
    {
        await using var emulator = LocalImage.Builder()
            .WithReportDelay(TimeSpan.FromSeconds(3))
            .Build();
        await emulator.StartAsync(TestContext.Current.CancellationToken);
        using var client = Client(emulator);

        await Send(client, """{"to": "sms:+46701740605", "text": "Your order has shipped.", "report_to": "reports@example.se"}""");

        var message = await Reported(client);
        var receivedAt = message.GetProperty("receivedAt").GetDateTimeOffset();
        var reportedAt = message.GetProperty("reports")[0].GetProperty("at").GetDateTimeOffset();
        (reportedAt - receivedAt).Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task The_emulator_keeps_no_more_messages_than_the_retention_limit()
    {
        await using var emulator = LocalImage.Builder()
            .WithRetentionLimit(1)
            .Build();
        await emulator.StartAsync(TestContext.Current.CancellationToken);
        using var client = Client(emulator);

        await Send(client, """{"to": "sms:+46701740605", "text": "First"}""");
        await Send(client, """{"to": "sms:+46701740605", "text": "Second"}""");

        var message = await OnlyMessage(client);
        message.GetProperty("text").GetString().Should().Be("Second");
    }

    [Fact]
    public async Task The_max_number_of_parts_cuts_a_text_sent_without_sms_max_parts()
    {
        await using var emulator = LocalImage.Builder()
            .WithSmsMaxParts(1)
            .Build();
        await emulator.StartAsync(TestContext.Current.CancellationToken);
        using var client = Client(emulator);

        await Send(client, $$"""{"to": "sms:+46701740605", "text": "{{new string('a', 320)}}"}""");

        var message = await OnlyMessage(client);
        message.GetProperty("text").GetString().Should().Be(new string('a', 160));
    }

    [Fact]
    public async Task With_duplicate_blocking_off_a_repeated_send_goes_out()
    {
        await using var emulator = LocalImage.Builder()
            .WithDuplicateBlocking(false)
            .Build();
        await emulator.StartAsync(TestContext.Current.CancellationToken);
        using var client = Client(emulator);

        await Send(client, """{"to": "sms:+46701740605", "text": "Your code is 482913"}""");
        await Send(client, """{"to": "sms:+46701740605", "text": "Your code is 482913"}""");

        var sent = await client.GetFromJsonAsync<JsonElement>(new Uri("api/messages?state=sent", UriKind.Relative), TestContext.Current.CancellationToken);
        sent.GetProperty("total").GetInt32().Should().Be(2);
    }

    private static HttpClient Client(TellusTalkEmulatorContainer emulator, string credentials = "tester:secret")
    {
        var client = new HttpClient { BaseAddress = new Uri(emulator.GetBaseAddress()) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));

        return client;
    }

    private static async Task Send(HttpClient client, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(new Uri("send/v1", UriKind.Relative), content, TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
    }

    private static async Task<JsonElement> OnlyMessage(HttpClient client)
    {
        var list = await client.GetFromJsonAsync<JsonElement>(new Uri("api/messages", UriKind.Relative), TestContext.Current.CancellationToken);

        return list.GetProperty("messages").EnumerateArray().Should().ContainSingle().Subject;
    }

    /// <summary>The only message once its first delivery report has gone out; the emulator reports on a one-second tick.</summary>
    private static async Task<JsonElement> Reported(HttpClient client)
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var message = await OnlyMessage(client);
            if (message.GetProperty("reports").GetArrayLength() > 0)
            {
                return message;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken);
        }

        Assert.Fail("No delivery report went out within ten seconds.");
        return default;
    }
}
