using Stabilt.TellusTalk.Emulator.Senders;

namespace Stabilt.TellusTalk.Emulator.Tests.Senders;

public sealed class SenderSettingsTests
{
    [Fact]
    public void By_default_the_reply_number_is_shown_as_a_fresh_account_does()
    {
        SenderSettings.From(new EmulatorOptions())
            .Should().Be(new SenderSettings(new SmsSender(SmsSenderKind.ReplySms, null), "+46701740698"));
    }

    [Fact]
    public void The_sms_sender_is_read_from_its_setting()
    {
        SenderSettings.From(new EmulatorOptions { SmsSender = "text:Acme" })
            .Should().Be(new SenderSettings(new SmsSender(SmsSenderKind.Text, "Acme"), "+46701740698"));
    }
}
