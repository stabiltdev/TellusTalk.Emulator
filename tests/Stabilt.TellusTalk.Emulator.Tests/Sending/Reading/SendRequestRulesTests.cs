using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Requests;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Tests.Sending.Reading;

public sealed class SendRequestRulesTests
{
    private static readonly SendRequest Plain = new()
    {
        Recipients = [new Recipient(MessageChannel.Sms, "+46701740605", "sms:+46701740605")],
        Text = "Hej",
        Body = new SendRequestBody(),
        Fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal),
        Warnings = [],
    };

    [Fact]
    public void A_sender_name_over_eleven_characters_is_warned_about_with_what_a_phone_shows()
    {
        SendRequestRules.CheckSms(Plain with { OriginatorSource = "text", OriginatorText = "ProbeProbe12" })
            .Should().ContainSingle().Which.Should().Be(new Warning(
                WarningCodes.OriginatorTextTooLong,
                "sms_originator_text",
                "The sender name 'ProbeProbe12' has 12 characters; the specification allows 11, and a phone shows the first 11, 'ProbeProbe1'."));
    }

    [Theory]
    [InlineData("ProbeProbe1")]
    [InlineData("ProbeProbe😀")]
    public void A_sender_name_of_eleven_characters_is_not_warned_about(string name)
    {
        SendRequestRules.CheckSms(Plain with { OriginatorSource = "text", OriginatorText = name }).Should().BeEmpty();
    }

    [Fact]
    public void A_subject_as_sender_over_eleven_characters_is_warned_about_with_what_a_phone_shows()
    {
        SendRequestRules.CheckSms(Plain with { OriginatorSource = "subject", Subject = "AcmeMessages" })
            .Should().ContainSingle().Which.Should().Be(new Warning(
                WarningCodes.SubjectTooLong,
                "subject",
                "The subject 'AcmeMessages' is the sender and has 12 characters; the specification allows 11, and a phone shows the first 11, 'AcmeMessage'."));
    }

    [Fact]
    public void A_subject_over_eleven_characters_chosen_without_a_source_is_warned_about()
    {
        SendRequestRules.CheckSms(Plain with { Subject = "AcmeMessages" })
            .Should().ContainSingle().Which.Should().Match<Warning>(warning =>
                warning.Code == WarningCodes.SubjectTooLong && warning.Field == "subject");
    }

    [Fact]
    public void A_long_subject_beside_another_named_source_is_not_warned_about()
    {
        SendRequestRules.CheckSms(Plain with { OriginatorSource = "text", OriginatorText = "Probe", Subject = "AcmeMessages" })
            .Should().BeEmpty();
    }

    [Fact]
    public void A_sender_number_that_is_not_plus_and_digits_is_warned_about()
    {
        SendRequestRules.CheckSms(Plain with { OriginatorSource = "number", OriginatorNumber = "0701740605" })
            .Should().ContainSingle().Which.Code.Should().Be(WarningCodes.OriginatorNumberInvalid);
    }

    [Fact]
    public void The_deprecated_sms_format_is_warned_about()
    {
        SendRequestRules.CheckSms(Plain with { CharacterSet = "gsm", Body = BodyOf("""{"sms_format":"gsm"}""") })
            .Should().ContainSingle().Which.Should().Match<Warning>(warning =>
                warning.Code == WarningCodes.FormatDeprecated && warning.Field == "sms_format");
    }

    [Fact]
    public void Binary_with_a_text_that_is_not_hex_is_warned_about()
    {
        SendRequestRules.CheckSms(Plain with { CharacterSet = "binary", Udh = "050003CC0201", Text = "0x41" })
            .Should().ContainSingle().Which.Should().Match<Warning>(warning =>
                warning.Code == WarningCodes.BinaryNotHex && warning.Field == "text");
    }

    [Fact]
    public void Max_parts_below_one_is_warned_about()
    {
        SendRequestRules.CheckSms(Plain with { MaxParts = 0 })
            .Should().ContainSingle().Which.Code.Should().Be(WarningCodes.MaxPartsInvalid);
    }

    [Fact]
    public void A_scheduled_time_that_is_no_ISO_8601_time_is_warned_about()
    {
        SendRequestRules.Check(Plain with { ScheduledSendTime = "tomorrow" })
            .Should().ContainSingle().Which.Code.Should().Be(WarningCodes.ScheduledTimeInvalid);
    }

    private static SendRequestBody BodyOf(string json) => JsonSerializer.Deserialize<SendRequestBody>(json)!;
}
