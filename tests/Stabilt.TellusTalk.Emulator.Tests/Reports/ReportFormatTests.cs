using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Reports;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Tests.Reports;

public sealed class ReportFormatTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 7, 22, 48, 35, TimeSpan.Zero));

    [Fact]
    public void An_XML_report_is_TellusTalks_root_of_the_JSON_fields_in_their_order()
    {
        var message = Message("""{"to":"sms:+46701740686","text":"Probe V31a: a report as XML.","echo":{"probe":"V31a"}}""");

        var xml = ReportXml.Write(DeliveryReport.For(message, ReportStatus.Failed, _time.GetUtcNow()).Post());

        xml.Should().Be(
            "<root><log_status>txtDELIVERY_FAILED</log_status><log_status_code>21</log_status_code>" +
            "<failed_reason>txtFAILED_REASON: txtOPERATOR_ROUTING_ERROR, None</failed_reason><article_id>SMS_Sent</article_id>" +
            "<to_protocol>SMS</to_protocol><to_address>sms:+46701740686</to_address><to_name />" +
            "<from_address>user_id:tester</from_address><from_name /><subject /><text>Probe V31a: a report as XML.</text>" +
            "<html>Probe V31a: a report as XML.</html><echo><probe>V31a</probe></echo><quantity>1</quantity>" +
            $"<log_uuid>{message.Id}</log_uuid><conversation_uuid>{message.Id}</conversation_uuid><job_uuid>{message.JobId}</job_uuid>" +
            "<report_time>2026-11-07T22:48:35.000+00:00Z</report_time><failed_details />" +
            "<text_linebreaksbr>Probe V31a: a report as XML.</text_linebreaksbr>" +
            "<template_optional_line>--------------</template_optional_line></root>");
    }

    [Fact]
    public void An_XML_report_escapes_ampersands_and_angle_brackets_only()
    {
        var message = Message("""{"to":"sms:+46701740605","subject":"Menu","text":"Fish & \"chips\" <today>"}""");

        var xml = ReportXml.Write(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()).Post());

        xml.Should().Contain("<text>Menu\n\nFish &amp; \"chips\" &lt;today&gt;</text>");
        xml.Should().Contain("<html>Menu&lt;br&gt;\n&lt;br&gt;\nFish &amp; \"chips\" &lt;today&gt;</html>");
    }

    [Fact]
    public void An_XML_report_writes_characters_outside_ASCII_as_character_references()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Hej åäö 😀","echo":{"namn":"Åsa"}}""");

        var xml = ReportXml.Write(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()).Post());

        xml.Should().Contain("<text>Hej &#229;&#228;&#246; &#128512;</text>");
        xml.Should().Contain("<echo><namn>&#197;sa</namn></echo>");
        xml.Should().MatchRegex("^[\\x20-\\x7e]*$");
    }

    [Fact]
    public void An_XML_report_writes_an_echo_object_as_elements_and_other_values_as_Python_prints_them()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Hej","echo":{"order":{"id":7,"paid":true,"tags":["a","b"],"note":null,"empty":"","price":1.50}}}""");

        var xml = ReportXml.Write(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()).Post());

        xml.Should().Contain("<echo><order><id>7</id><paid>True</paid><tags>['a', 'b']</tags><note /><empty /><price>1.5</price></order></echo>");
    }

    [Theory]
    [InlineData("\"plain\"", "<echo>plain</echo>")]
    [InlineData("1.50", "<echo>1.5</echo>")]
    [InlineData("[1,\"x\"]", "<echo>[1, 'x']</echo>")]
    [InlineData("false", "<echo>False</echo>")]
    [InlineData("{}", "<echo />")]
    public void An_XML_report_writes_an_echo_that_is_no_object_as_Python_prints_it(string echo, string element)
    {
        var message = Message($$"""{"to":"sms:+46701740605","text":"Hej","echo":{{echo}}}""");

        var xml = ReportXml.Write(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()).Post());

        xml.Should().Contain(element);
    }

    [Fact]
    public void An_XML_report_keeps_a_repeated_echo_keys_last_value_at_its_first_place()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Hej","echo":{"a":1,"b":2,"a":3}}""");

        var xml = ReportXml.Write(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()).Post());

        xml.Should().Contain("<echo><a>3</a><b>2</b></echo>");
    }

    [Fact]
    public void A_blocked_XML_report_writes_its_empty_fields_as_empty_elements()
    {
        var message = Message("""{"to":"sms:+4670174068X","text":"Probe V31c: a number K8 blocks."}""");

        var xml = ReportXml.Write(DeliveryReport.For(message, ReportStatus.Blocked, _time.GetUtcNow()).Post());

        xml.Should().Contain("<to_address />");
        xml.Should().Contain("<report_time />");
        xml.Should().Contain("<failed_details>sms:+4670174068X</failed_details>");
    }

    [Fact]
    public void A_form_report_has_the_fields_in_ordinal_order_as_Pythons_urlencode_writes_them()
    {
        var message = Message("""{"to":"sms:+46701740687","text":"Probe V31b: a report as a form.","echo":{"probe":"V31b"}}""");

        var form = ReportForm.Write(DeliveryReport.For(message, ReportStatus.Failed, _time.GetUtcNow()).Post());

        form.Should().Be(
            $"article_id=SMS_Sent&conversation_uuid={message.Id}&echo=%7B%22probe%22%3A+%22V31b%22%7D&failed_details=" +
            "&failed_reason=txtFAILED_REASON%3A+txtOPERATOR_ROUTING_ERROR%2C+None&from_address=user_id%3Atester&from_name=" +
            $"&html=Probe+V31b%3A+a+report+as+a+form.&job_uuid={message.JobId}&log_status=txtDELIVERY_FAILED" +
            $"&log_status_code=21&log_uuid={message.Id}&quantity=1&report_time=2026-11-07T22%3A48%3A35.000%2B00%3A00Z" +
            "&subject=&template_optional_line=--------------&text=Probe+V31b%3A+a+report+as+a+form." +
            "&text_linebreaksbr=Probe+V31b%3A+a+report+as+a+form.&to_address=sms%3A%2B46701740687&to_name=&to_protocol=SMS");
    }

    [Fact]
    public void A_form_report_escapes_every_character_but_letters_digits_and_four_marks()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"a b+c/~_.-ö"}""");

        var form = ReportForm.Write(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()).Post());

        form.Should().Contain("&text=a+b%2Bc%2F~_.-%C3%B6&");
    }

    [Fact]
    public void A_form_report_writes_an_echo_object_as_Pythons_json_dumps()
    {
        const string backslash = "\\";
        var message = Message("""{"to":"sms:+46701740605","text":"Hej","echo":{"a":1,"name":"Åsa","n":1.50,"ok":true,"list":[1,null],"q":"say \"hi\"\n","a":2}}""");

        var form = ReportForm.Write(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()).Post());

        QueryHelpers.ParseQuery(form)["echo"].ToString().Should().Be(
            $$"""{"a": 2, "name": "{{backslash}}u00c5sa", "n": 1.5, "ok": true, "list": [1, null], "q": "say \"hi\"\n"}""");
    }

    [Theory]
    [InlineData("\"plain\"", "&echo=plain&")]
    [InlineData("[1,\"x\"]", "&echo=%5B1%2C+%22x%22%5D&")]
    [InlineData("false", "&echo=False&")]
    [InlineData("{}", "&echo=%7B%7D&")]
    [InlineData("null", "&echo=&")]
    public void A_form_report_writes_an_echo_that_is_no_object_as_Python_does(string echo, string pair)
    {
        var message = Message($$"""{"to":"sms:+46701740605","text":"Hej","echo":{{echo}}}""");

        var form = ReportForm.Write(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()).Post());

        form.Should().Contain(pair);
    }

    private Message Message(string json)
    {
        using var document = JsonDocument.Parse(json);
        var request = SendRequestReader.Read(document.RootElement).Should().BeOfType<Accepted>().Subject.Request;
        var factory = new MessageFactory(_time, Options.Create(new EmulatorOptions()));

        return factory
            .Create([request], "tester", json, "application/json")
            .Messages
            .Single();
    }
}
