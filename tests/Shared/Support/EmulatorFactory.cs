using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Stabilt.TellusTalk.Emulator.Tests.Support;

/// <summary>The emulator in memory, on a clock the test moves.</summary>
public sealed class EmulatorFactory : WebApplicationFactory<Program>
{
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 11, 7, 22, 0, 0, TimeSpan.Zero));

    /// <summary>Host settings, applied when the host is built: set them before the first request.</summary>
    public IDictionary<string, string?> Settings { get; } = new Dictionary<string, string?>(StringComparer.Ordinal);

    /// <summary>Where the emulator's delivery reports land.</summary>
    public ReportReceiver Reports { get; } = new();

    /// <summary>
    /// Whether reports go out through the emulator's own HTTP handler to the addresses they name, rather than to
    /// <see cref="Reports"/>, for a test of what that handler adds to a request.
    /// </summary>
    public bool ReportsOverTheNetwork { get; init; }

    /// <summary>
    /// A send as a TellusTalk client makes one; <paramref name="user"/> <c>null</c> sends no credentials, and
    /// <paramref name="accept"/> <c>null</c> no <c>Accept</c>.
    /// </summary>
    public Task<HttpResponseMessage> Send(
        string json,
        string? user = "tester",
        string contentType = "application/json",
        string? accept = null) =>
        Send(new StringContent(json, Encoding.UTF8), user, contentType, accept);

    /// <summary>A send of these bytes as they are, by the user <c>tester</c>.</summary>
    public Task<HttpResponseMessage> Send(byte[] body, string contentType, string? accept = null) =>
        Send(new ByteArrayContent(body), "tester", contentType, accept);

    private async Task<HttpResponseMessage> Send(HttpContent content, string? user, string contentType, string? accept)
    {
        using var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/send/v1", UriKind.Relative))
        {
            Content = content,
        };
        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);

        if (accept is not null)
        {
            request.Headers.Accept.ParseAdd(accept);
        }

        if (user is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:secret")));
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Time));
            if (!ReportsOverTheNetwork)
            {
                services
                    .AddHttpClient("reports")
                    .ConfigurePrimaryHttpMessageHandler(() => Reports);
            }
        });
    }
}
