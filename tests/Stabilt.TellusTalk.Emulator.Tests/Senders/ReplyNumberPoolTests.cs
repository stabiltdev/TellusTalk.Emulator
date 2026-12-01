using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stabilt.TellusTalk.Emulator.Senders;

namespace Stabilt.TellusTalk.Emulator.Tests.Senders;

public sealed class ReplyNumberPoolTests
{
    private static readonly IReadOnlyList<string> Pool = ["+46701740698", "+46701740697"];

    [Theory]
    [InlineData("+46701740698", new[] { "+46701740698" })]
    [InlineData("+46701740698, +46701740697", new[] { "+46701740698", "+46701740697" })]
    [InlineData("+46701740698,+46701740697,", new[] { "+46701740698", "+46701740697" })]
    public void Reply_numbers_are_read_in_the_order_written(string value, string[] expected)
    {
        ReplyNumberPool.TryParse(value, out var numbers).Should().BeTrue();
        numbers.Should().Equal(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" , ")]
    [InlineData("+46701740698, Acme")]
    [InlineData("0701740698")]
    public void A_value_that_is_not_numbers_of_plus_and_digits_does_not_parse(string value)
    {
        ReplyNumberPool.TryParse(value, out _).Should().BeFalse();
    }

    [Fact]
    public void By_default_the_pool_is_the_reply_number_of_a_fresh_account()
    {
        ReplyNumberPool.From(new EmulatorOptions()).Should().Equal("+46701740698");
    }

    [Fact]
    public void Reply_numbers_win_over_the_reply_number_and_the_account_sender()
    {
        var options = new EmulatorOptions
        {
            ReplyNumbers = "+46701740697, +46701740696",
            ReplyNumber = "+46701740695",
            AccountSender = "+46701740694",
        };

        ReplyNumberPool.From(options).Should().Equal("+46701740697", "+46701740696");
    }

    [Fact]
    public void The_reply_number_is_a_pool_of_one()
    {
        ReplyNumberPool.From(new EmulatorOptions { ReplyNumber = "+46701740695" }).Should().Equal("+46701740695");
    }

    [Fact]
    public void An_account_sender_number_is_a_pool_of_one_when_no_sms_sender_is_set()
    {
        ReplyNumberPool.From(new EmulatorOptions { AccountSender = "+46701740694" }).Should().Equal("+46701740694");
        ReplyNumberPool.From(new EmulatorOptions { AccountSender = "+46701740694", SmsSender = "replysms" })
            .Should().Equal("+46701740698");
    }

    [Fact]
    public void A_pair_keeps_the_number_it_holds()
    {
        HeldNumber[] held = [new("tester", "+46701740605", "+46701740697")];

        ReplyNumberPool.Choose(Pool, "tester", "+46701740605", held).Should().Be("+46701740697");
    }

    [Fact]
    public void A_new_pair_takes_the_first_number_no_other_user_holds_for_that_recipient()
    {
        HeldNumber[] held = [new("other", "+46701740605", "+46701740698")];

        ReplyNumberPool.Choose(Pool, "tester", "+46701740605", held).Should().Be("+46701740697");
        ReplyNumberPool.Choose(Pool, "tester", "+46701740606", held).Should().Be("+46701740698");
    }

    [Fact]
    public void A_new_pair_shares_the_first_number_when_every_number_is_held()
    {
        HeldNumber[] held = [new("other", "+46701740605", "+46701740698")];

        ReplyNumberPool.Choose(["+46701740698"], "tester", "+46701740605", held).Should().Be("+46701740698");
    }

    [Fact]
    public void Reply_numbers_that_are_not_numbers_stop_the_emulator()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Emulator:ReplyNumbers"] = "Acme",
            })
            .Build();

        using var provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddEmulatorOptions()
            .BuildServiceProvider();

        var read = () => provider.GetRequiredService<IOptions<EmulatorOptions>>().Value;

        read.Should().Throw<OptionsValidationException>()
            .Which.Failures.Should().ContainSingle()
            .Which.Should().Be("Emulator__ReplyNumbers must be one or more numbers of + and digits, separated by commas.");
    }
}
