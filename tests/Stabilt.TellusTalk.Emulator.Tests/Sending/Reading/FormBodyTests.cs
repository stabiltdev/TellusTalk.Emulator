using System.Text;
using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Tests.Sending.Reading;

public sealed class FormBodyTests
{
    [Fact]
    public void Each_pair_is_a_field_in_order()
    {
        Fields("to=sms%3A%2B46701740605&text=Hej").Should().Be("""{"to":"sms:+46701740605","text":"Hej"}""");
    }

    [Fact]
    public void A_repeated_name_is_a_list_at_its_first_place()
    {
        Fields("to=a&text=t&to=b").Should().Be("""{"to":["a","b"],"text":"t"}""");
    }

    [Fact]
    public void Plus_is_a_space_and_an_escaped_plus_a_plus()
    {
        Value("text=a+b%2Bc", "text").Should().Be("a b+c");
    }

    [Fact]
    public void Escapes_are_read_as_UTF_8_in_either_case()
    {
        Value("text=%c3%a5%C3%A4%E6%97%A5%F0%9F%98%80", "text").Should().Be("åä日😀");
    }

    [Fact]
    public void Raw_UTF_8_is_read_as_it_is()
    {
        Value("text=åäö😀%21", "text").Should().Be("åäö😀!");
    }

    [Theory]
    [InlineData("text=a%ZZb", "a%ZZb")]
    [InlineData("text=100%", "100%")]
    [InlineData("text=a%2", "a%2")]
    public void A_malformed_escape_stays_as_written(string body, string expected)
    {
        Value(body, "text").Should().Be(expected);
    }

    /// <summary>What Python's <c>parse_qsl</c> gives for each, as Quart 0.19 read them.</summary>
    public static TheoryData<string, string> EscapesThatAreNotUtf8 => new()
    {
        { "text=%E5", Replacement },
        { "text=%e5", Replacement },
        { "text=%E5%E5", Replacement + Replacement },
        { "text=%C3", Replacement },
        { "text=%C3%A5%E5", "å" + Replacement },
        { "text=%ED%A0%80", Replacement + Replacement + Replacement },
        { "text=%C0%AF", Replacement + Replacement },
        { "text=%F0%9F%98", Replacement },
        { "text=%41%FF%42", "A" + Replacement + "B" },
        { "text=%C3a%A5", Replacement + "a" + Replacement },
    };

    private static string Replacement => Rune.ReplacementChar.ToString();

    [Theory]
    [MemberData(nameof(EscapesThatAreNotUtf8))]
    public void Each_escaped_sequence_that_is_not_UTF_8_is_a_replacement_character(string body, string expected)
    {
        Value(body, "text").Should().Be(expected);
    }

    [Fact]
    public void Only_an_ampersand_divides_pairs()
    {
        Fields("text=a;b&to=c").Should().Be("""{"text":"a;b","to":"c"}""");
    }

    [Fact]
    public void Empty_pairs_are_skipped()
    {
        Fields("&&text=a&&").Should().Be("""{"text":"a"}""");
    }

    [Fact]
    public void A_pair_without_an_equals_sign_has_an_empty_value()
    {
        Fields("sms_flash&text=x").Should().Be("""{"sms_flash":"","text":"x"}""");
    }

    [Fact]
    public void An_empty_name_is_a_field()
    {
        Fields("=x&text=y").Should().Be("""{"":"x","text":"y"}""");
    }

    [Fact]
    public void The_first_equals_sign_divides_name_from_value()
    {
        Value("text=a=b", "text").Should().Be("a=b");
    }

    [Theory]
    [InlineData("te%78t=x", "text")]
    [InlineData("te+xt=x", "te xt")]
    [InlineData("a%3Db=c", "a=b")]
    public void Names_are_decoded_as_values_are(string body, string expectedName)
    {
        var property = Converted(Encoding.UTF8.GetBytes(body)).Fields
            .EnumerateObject()
            .Single();

        property.Name.Should().Be(expectedName);
    }

    [Fact]
    public void An_escaped_ampersand_is_part_of_the_value()
    {
        Value("text=a%26b", "text").Should().Be("a&b");
    }

    [Fact]
    public void An_escape_is_decoded_once()
    {
        Value("text=%2526", "text").Should().Be("%26");
    }

    [Fact]
    public void A_NUL_is_kept()
    {
        Value("text=a%00b", "text").Should().Be("a\0b");
    }

    [Fact]
    public void A_line_break_is_kept()
    {
        Value("text=a\r\nb", "text").Should().Be("a\r\nb");
    }

    [Fact]
    public void A_byte_order_mark_stays_in_the_first_name()
    {
        byte[] body = [0xEF, 0xBB, 0xBF, .. "text=x"u8];

        var property = Converted(body).Fields
            .EnumerateObject()
            .Single();

        property.Name.Should().Be((char)0xFEFF + "text");
        property.Value.GetString().Should().Be("x");
    }

    [Theory]
    [InlineData("")]
    [InlineData("&&")]
    public void A_body_without_a_pair_has_no_fields(string body)
    {
        FormBody.Convert(Encoding.UTF8.GetBytes(body)).Should().BeNull();
    }

    [Theory]
    [InlineData("text=")]
    [InlineData("text=%C3%A5")]
    public void A_body_that_is_not_UTF_8_has_no_fields(string start)
    {
        byte[] body = [.. Encoding.UTF8.GetBytes(start), 0xE5];

        FormBody.Convert(body).Should().BeNull();
    }

    [Fact]
    public void Thousands_of_fields_are_all_read()
    {
        var extra = string.Concat(Enumerable.Range(0, 2000).Select(index => $"&f{index}={index}"));

        var properties = Converted(Encoding.UTF8.GetBytes($"to=x&text=t{extra}")).Fields
            .EnumerateObject()
            .ToList();

        properties.Should().HaveCount(2002);
        properties[^1].Name.Should().Be("f1999");
        properties[^1].Value.GetString().Should().Be("1999");
    }

    [Fact]
    public void Echo_names_are_the_members_of_an_echo_object_at_the_first_ones_place()
    {
        Fields("to=x&echo_probe=WF2&text=t&echo_n=1")
            .Should().Be("""{"to":"x","echo":{"probe":"WF2","n":"1"},"text":"t"}""");
    }

    [Fact]
    public void A_repeated_echo_name_is_a_list_in_the_echo_object()
    {
        Fields("echo_n=1&echo_n=2").Should().Be("""{"echo":{"n":["1","2"]}}""");
    }

    [Fact]
    public void Echo_underscore_alone_is_the_member_with_an_empty_name()
    {
        Fields("echo_=x").Should().Be("""{"echo":{"":"x"}}""");
    }

    [Fact]
    public void An_escaped_underscore_makes_an_echo_name()
    {
        Fields("echo%5Fn=1").Should().Be("""{"echo":{"n":"1"}}""");
    }

    [Fact]
    public void Echo_alone_is_a_string()
    {
        var echo = Converted(Encoding.UTF8.GetBytes("echo=%7B%22probe%22%3A+%22WF3%22%7D")).Fields.GetProperty("echo");

        echo.ValueKind.Should().Be(JsonValueKind.String);
        echo.GetString().Should().Be("""{"probe": "WF3"}""");
    }

    [Theory]
    [InlineData("text=t&echo=plain&to=x&echo_n=1", """{"text":"t","echo":["plain",{"n":"1"}],"to":"x"}""")]
    [InlineData("text=t&echo_n=1&to=x&echo=plain", """{"text":"t","echo":["plain",{"n":"1"}],"to":"x"}""")]
    public void Echo_beside_echo_names_is_a_list_of_its_value_and_their_object_at_the_first_place(
        string body,
        string expected)
    {
        Fields(body).Should().Be(expected);
    }

    [Fact]
    public void Each_value_of_a_repeated_echo_comes_before_the_object_of_the_echo_names()
    {
        Fields("echo=a&echo_n=1&echo=b").Should().Be("""{"echo":["a","b",{"n":"1"}]}""");
    }

    [Fact]
    public void A_name_that_only_begins_with_echo_is_a_field_of_its_own()
    {
        Fields("echoes=1").Should().Be("""{"echoes":"1"}""");
    }

    [Fact]
    public void The_text_is_the_body_as_sent()
    {
        const string body = "to=sms%3A%2B46701740605&text=Hej+%C3%A5";

        Converted(Encoding.UTF8.GetBytes(body)).Text.Should().Be(body);
    }

    private static ConvertedForm Converted(byte[] body) => FormBody.Convert(body)!;

    private static string Fields(string body) => Converted(Encoding.UTF8.GetBytes(body)).Fields.GetRawText();

    private static string? Value(string body, string name) =>
        Converted(Encoding.UTF8.GetBytes(body)).Fields.GetProperty(name).GetString();
}
