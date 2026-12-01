using System.Net;
using Stabilt.TellusTalk.Emulator.Tests.Support;

namespace Stabilt.TellusTalk.Emulator.Client.Tests;

public sealed class TellusTalkEmulatorClientTests
{
    [Fact]
    public void A_client_needs_an_HttpClient_with_a_base_address()
    {
        using var http = new HttpClient();

        var create = () => new TellusTalkEmulatorClient(http);

        create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task A_client_given_an_HttpClient_leaves_it_usable_after_disposal()
    {
        await using var emulator = new EmulatorFactory();
        using var http = emulator.CreateClient();

        new TellusTalkEmulatorClient(http).Dispose();

        using var response = await http.GetAsync(new Uri("api/health", UriKind.Relative), TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public Task A_client_made_from_an_address_disposes_its_own_HttpClient()
    {
        var client = new TellusTalkEmulatorClient(new Uri("http://127.0.0.1:9/"));

        client.Dispose();

        var read = () => client.GetMessageAsync("any", TestContext.Current.CancellationToken);
        return read.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task A_reply_to_a_caught_message_comes_from_its_recipient_to_its_reply_number()
    {
        await using var emulator = new EmulatorFactory();
        using var client = new TellusTalkEmulatorClient(emulator.CreateClient());
        using var sent = await emulator.Send("""{"to":"sms:+46701740605","text":"Svara JA","reply_to":"https://example.se/replies"}""");
        var message = (await client.GetMessagesAsync(cancellationToken: TestContext.Current.CancellationToken)).Single();

        var reply = await client.ReplyAsync(message, "JA", TestContext.Current.CancellationToken);

        reply.MessageId.Should().Be(message.Id);
        reply.From.Should().Be("+46701740605");
        reply.Posts.Should().ContainSingle().Which.Sent.Should().BeTrue();
        var read = await client.GetMessageAsync(message.Id, TestContext.Current.CancellationToken);
        read!.Replies.Should().ContainSingle().Which.Should().BeEquivalentTo(reply);
    }

    [Fact]
    public async Task A_reply_that_joins_no_message_throws_with_the_emulators_reason()
    {
        await using var emulator = new EmulatorFactory();
        using var client = new TellusTalkEmulatorClient(emulator.CreateClient());

        var reply = () => client.ReplyAsync("+46701740605", "+46701740698", "JA", TestContext.Current.CancellationToken);

        (await reply.Should().ThrowAsync<HttpRequestException>())
            .Which.Should().Match<HttpRequestException>(exception =>
                exception.StatusCode == HttpStatusCode.NotFound
                && exception.Message == "No SMS that went out to +46701740605 shows the reply number +46701740698; a reply joins the newest one that does.");
    }

    [Fact]
    public async Task A_reply_answered_without_JSON_throws_with_its_status()
    {
        using var handler = new HtmlAnswer(HttpStatusCode.BadGateway);
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://emulator.test/") };
        using var client = new TellusTalkEmulatorClient(http);

        var reply = () => client.ReplyAsync("+46701740605", "+46701740698", "JA", TestContext.Current.CancellationToken);

        (await reply.Should().ThrowAsync<HttpRequestException>())
            .Which.Should().Match<HttpRequestException>(exception =>
                exception.StatusCode == HttpStatusCode.BadGateway
                && exception.Message == "The emulator answered 502.");
    }

    [Fact]
    public async Task A_message_on_another_channel_cannot_be_replied_to()
    {
        await using var emulator = new EmulatorFactory();
        using var client = new TellusTalkEmulatorClient(emulator.CreateClient());
        using var sent = await emulator.Send("""{"to":"email:test.user@example.se","subject":"Your order","text":"Shipped"}""");
        var message = (await client.GetMessagesAsync(cancellationToken: TestContext.Current.CancellationToken)).Single();

        var reply = () => client.ReplyAsync(message, "JA", TestContext.Current.CancellationToken);

        await reply.Should().ThrowAsync<ArgumentException>();
    }

    private sealed class HtmlAnswer(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(status)
            {
                Content = new StringContent("<html>Bad gateway</html>", System.Text.Encoding.UTF8, "text/html"),
            };

            return Task.FromResult(response);
        }
    }
}
