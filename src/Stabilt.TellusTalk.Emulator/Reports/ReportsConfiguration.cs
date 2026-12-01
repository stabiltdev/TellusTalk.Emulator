namespace Stabilt.TellusTalk.Emulator.Reports;

internal static class ReportsConfiguration
{
    /// <summary>
    /// How long K8 was seen to wait for a report's receiver before it failed the report, without a second attempt.
    /// </summary>
    private static readonly TimeSpan ReceiverTimeout = TimeSpan.FromSeconds(60);

    public static IServiceCollection AddReports(this IServiceCollection services)
    {
        // K8 puts no trace context of its own on a report, while the handler would write the current activity's, such
        // as that of the read API request a report on request is sent within.
        services
            .AddHttpClient(AddressPoster.ClientName, client => client.Timeout = ReceiverTimeout)
            .UseSocketsHttpHandler((handler, _) => handler.ActivityHeadersPropagator = null);
        services
            .AddSingleton<AddressPoster>()
            .AddSingleton<ReportSender>()
            .AddHostedService<BlockedReports>()
            .AddHostedService<AutomaticReports>();

        return services;
    }
}
