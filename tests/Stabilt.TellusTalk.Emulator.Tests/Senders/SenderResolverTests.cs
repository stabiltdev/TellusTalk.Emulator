using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Requests;
using Stabilt.TellusTalk.Emulator.Senders;

namespace Stabilt.TellusTalk.Emulator.Tests.Senders;

public sealed class SenderResolverTests
{
    private const string ReplyNumber = ReplyNumberPool.DefaultNumber;

    private static readonly SendRequest Plain = new()
    {
        Recipients = [new Recipient(MessageChannel.Sms, "+46701740605", "sms:+46701740605")],
        Text = "Hej",
        Body = new SendRequestBody(),
        Fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal),
        Warnings = [],
    };

    [Fact]
    public void A_sender_text_is_shown_as_a_name()
    {
        Resolve(Plain with { OriginatorSource = "text", OriginatorText = "Probe" })
            .Should().Be(new ShownSender("Probe", SenderKind.Name, "text", FromAccount: false));
    }

    [Fact]
    public void A_sender_number_is_shown_as_a_number()
    {
        Resolve(Plain with { OriginatorSource = "number", OriginatorNumber = "+46701740699" })
            .Should().Be(new ShownSender("+46701740699", SenderKind.Number, "number", FromAccount: false));
    }

    [Fact]
    public void A_subject_as_sender_is_shown_as_a_name()
    {
        Resolve(Plain with { OriginatorSource = "subject", Subject = "Acme" })
            .Should().Be(new ShownSender("Acme", SenderKind.Name, "subject", FromAccount: false));
    }

    [Fact]
    public void Without_sender_fields_a_text_sender_shows_its_name()
    {
        SenderResolver.Resolve(Plain, Settings(SmsSenderKind.Text, "Acme"))
            .Should().Be(new ShownSender("Acme", SenderKind.Name, "account", FromAccount: true));
    }

    [Fact]
    public void Without_sender_fields_a_number_sender_shows_its_number()
    {
        SenderResolver.Resolve(Plain, Settings(SmsSenderKind.Number, "+46701740697"))
            .Should().Be(new ShownSender("+46701740697", SenderKind.Number, "account", FromAccount: true));
    }

    [Fact]
    public void A_text_sender_that_is_plus_and_digits_is_shown_as_a_number()
    {
        SenderResolver.Resolve(Plain, Settings(SmsSenderKind.Text, "+46701740697"))
            .Should().Be(new ShownSender("+46701740697", SenderKind.Number, "account", FromAccount: true));
    }

    [Fact]
    public void A_number_sender_that_is_not_plus_and_digits_is_shown_as_a_name()
    {
        SenderResolver.Resolve(Plain, Settings(SmsSenderKind.Number, "0701740697"))
            .Should().Be(new ShownSender("0701740697", SenderKind.Name, "account", FromAccount: true));
    }

    [Fact]
    public void A_reply_number_that_is_not_plus_and_digits_is_shown_as_a_name()
    {
        var expected = new ShownSender("Reply", SenderKind.Name, "account", FromAccount: true) { IsReplyNumber = true };

        SenderResolver.Resolve(Plain, new SenderSettings(new SmsSender(SmsSenderKind.ReplySms, null), "Reply"))
            .Should().Be(expected);
    }

    [Fact]
    public void A_sender_kind_the_resolver_does_not_know_is_refused()
    {
        var act = () => SenderResolver.Resolve(Plain, Settings((SmsSenderKind)99, null));

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(nameof(SmsSenderKind.ReplySms))]
    [InlineData(nameof(SmsSenderKind.Subject))]
    public void Without_sender_fields_replysms_and_subject_senders_show_the_reply_number(string kind)
    {
        SenderResolver.Resolve(Plain, Settings(Enum.Parse<SmsSenderKind>(kind), null))
            .Should().Be(ShownReplyNumber("account"));
    }

    [Fact]
    public void Replysms_shows_the_reply_number_whatever_the_sms_sender()
    {
        SenderResolver.Resolve(Plain with { OriginatorSource = "replysms" }, Settings(SmsSenderKind.Text, "Acme"))
            .Should().Be(ShownReplyNumber("replysms"));
    }

    [Fact]
    public void A_number_setting_is_no_reply_number()
    {
        SenderResolver.Resolve(Plain, Settings(SmsSenderKind.Number, "+46701740697")).IsReplyNumber.Should().BeFalse();
    }

    [Fact]
    public void A_number_the_request_names_is_no_reply_number()
    {
        Resolve(Plain with { OriginatorNumber = "+46701740698" }).IsReplyNumber.Should().BeFalse();
    }

    [Fact]
    public void A_sender_text_over_eleven_characters_shows_its_first_eleven()
    {
        Resolve(Plain with { OriginatorSource = "text", OriginatorText = "ProbeProbe12" })
            .Should().Be(new ShownSender("ProbeProbe1", SenderKind.Name, "text", FromAccount: false));
    }

    [Fact]
    public void A_subject_over_eleven_characters_shows_its_first_eleven()
    {
        Resolve(Plain with { Subject = "AcmeMessages" })
            .Should().Be(new ShownSender("AcmeMessage", SenderKind.Name, "subject", FromAccount: false));
    }

    [Fact]
    public void A_text_sender_setting_over_eleven_characters_shows_its_first_eleven()
    {
        SenderResolver.Resolve(Plain, Settings(SmsSenderKind.Text, "AcmeMessages"))
            .Should().Be(new ShownSender("AcmeMessage", SenderKind.Name, "account", FromAccount: true));
    }

    [Fact]
    public void A_name_is_cut_by_characters_so_an_emoji_stays_whole()
    {
        Resolve(Plain with { OriginatorText = "ProbeProbe😀Z" }).Display.Should().Be("ProbeProbe😀");
    }

    [Fact]
    public void A_name_cut_to_plus_and_digits_is_still_shown_as_a_name()
    {
        Resolve(Plain with { OriginatorText = "+4670174069X" })
            .Should().Be(new ShownSender("+4670174069", SenderKind.Name, "text", FromAccount: false));
    }

    [Fact]
    public void A_sender_text_that_is_plus_and_digits_is_shown_whole_as_a_number()
    {
        Resolve(Plain with { OriginatorText = "+46701740699" })
            .Should().Be(new ShownSender("+46701740699", SenderKind.Number, "text", FromAccount: false));
    }

    [Fact]
    public void A_number_sender_setting_over_eleven_characters_is_shown_whole()
    {
        SenderResolver.Resolve(Plain, Settings(SmsSenderKind.Number, "004670174069"))
            .Should().Be(new ShownSender("004670174069", SenderKind.Name, "account", FromAccount: true));
    }

    [Fact]
    public void Without_a_source_the_subject_is_shown()
    {
        Resolve(Plain with { Subject = "SubjField" }, Settings(SmsSenderKind.Text, "Setting"))
            .Should().Be(new ShownSender("SubjField", SenderKind.Name, "subject", FromAccount: false));
    }

    [Fact]
    public void Without_a_source_the_sender_text_is_shown()
    {
        Resolve(Plain with { OriginatorText = "TextField" }, Settings(SmsSenderKind.Text, "Setting"))
            .Should().Be(new ShownSender("TextField", SenderKind.Name, "text", FromAccount: false));
    }

    [Fact]
    public void Without_a_source_a_sender_number_is_shown()
    {
        Resolve(Plain with { OriginatorNumber = "+46701740699" }, Settings(SmsSenderKind.Text, "Setting"))
            .Should().Be(new ShownSender("+46701740699", SenderKind.Number, "number", FromAccount: false));
    }

    [Fact]
    public void A_sender_number_that_is_no_number_shows_the_reply_number()
    {
        Resolve(Plain with { OriginatorNumber = "Acme" }, Settings(SmsSenderKind.Text, "Setting"))
            .Should().Be(ShownReplyNumber("number"));
    }

    [Fact]
    public void A_named_sender_number_that_is_no_number_shows_the_reply_number()
    {
        var request = Plain with { OriginatorSource = "number", OriginatorNumber = "Acme" };

        Resolve(request, Settings(SmsSenderKind.Text, "Setting"))
            .Should().Be(ShownReplyNumber("number"));
    }

    [Fact]
    public void Without_a_source_the_subject_comes_before_the_text_and_the_number()
    {
        var settings = Settings(SmsSenderKind.Text, "Setting");

        Resolve(Plain with { Subject = "SubjField", OriginatorText = "TextField" }, settings).Display.Should().Be("SubjField");
        Resolve(Plain with { Subject = "SubjField", OriginatorText = "TextField", OriginatorNumber = "+46701740699" }, settings)
            .Display.Should().Be("SubjField");
    }

    [Fact]
    public void Without_a_source_the_text_comes_before_the_number()
    {
        Resolve(Plain with { OriginatorText = "TextField", OriginatorNumber = "+46701740699" }, Settings(SmsSenderKind.Text, "Setting"))
            .Should().Be(new ShownSender("TextField", SenderKind.Name, "text", FromAccount: false));
    }

    [Theory]
    [InlineData("", null, null, "subject")]
    [InlineData(null, "", "+46701740699", "text")]
    [InlineData("", "TextField", null, "subject")]
    [InlineData(null, null, "", "number")]
    public void An_empty_field_without_a_source_takes_its_place_and_shows_the_reply_number(
        string? subject, string? text, string? number, string source)
    {
        Resolve(Plain with { Subject = subject, OriginatorText = text, OriginatorNumber = number }, Settings(SmsSenderKind.Text, "Setting"))
            .Should().Be(ShownReplyNumber(source));
    }

    [Fact]
    public void A_named_replysms_shows_the_reply_number_beside_a_subject()
    {
        Resolve(Plain with { OriginatorSource = "replysms", Subject = "SubjField" }, Settings(SmsSenderKind.Text, "Setting"))
            .Should().Be(ShownReplyNumber("replysms"));
    }

    [Theory]
    [InlineData(null, null, null, null)]
    [InlineData("replysms", "Acme", null, "replysms")]
    [InlineData(null, "Acme", "Probe", "subject")]
    [InlineData(null, null, "Probe", "text")]
    [InlineData("text", null, "Probe", "text")]
    public void The_request_source_is_the_named_one_else_the_first_field_present(
        string? named, string? subject, string? text, string? expected)
    {
        SenderResolver.RequestSource(Plain with { OriginatorSource = named, Subject = subject, OriginatorText = text })
            .Should().Be(expected);
    }

    private static ShownSender Resolve(SendRequest request, SenderSettings settings) => SenderResolver.Resolve(request, settings);

    private static ShownSender Resolve(SendRequest request) => SenderResolver.Resolve(request, Settings(SmsSenderKind.ReplySms, null));

    private static SenderSettings Settings(SmsSenderKind kind, string? value) => new(new SmsSender(kind, value), ReplyNumber);

    private static ShownSender ShownReplyNumber(string source) =>
        new(ReplyNumber, SenderKind.Number, source, FromAccount: true) { IsReplyNumber = true };
}
