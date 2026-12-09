using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Reports;
using Stabilt.TellusTalk.Emulator.Requests;
using Stabilt.TellusTalk.Emulator.Sending.Reading;
using Stabilt.TellusTalk.Emulator.Tests.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Tests.Reports;

public sealed class DeliveryReportTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 7, 22, 48, 35, TimeSpan.Zero));

    [Fact]
    public void A_delivered_report_has_TellusTalks_fields_in_TellusTalks_order()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Probe 1","sms_originator_source":"text","sms_originator_text":"Probe","echo":{"probe":"1-delivered"}}""");

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Delivered, new DateTimeOffset(2026, 11, 7, 22, 48, 42, 209, TimeSpan.Zero)));

        report.RootElement
            .EnumerateObject()
            .Select(field => field.Name)
            .Should().Equal(
                "log_status", "log_status_code", "failed_reason", "article_id", "to_protocol", "to_address", "to_name",
                "from_address", "from_name", "subject", "text", "html", "echo", "quantity", "log_uuid", "conversation_uuid",
                "job_uuid", "report_time", "failed_details", "text_linebreaksbr", "template_optional_line");

        var root = report.RootElement;
        root.GetProperty("log_status").GetString().Should().Be("txtDELIVERED");
        root.GetProperty("log_status_code").GetInt32().Should().Be(22);
        root.GetProperty("failed_reason").GetString().Should().BeEmpty();
        root.GetProperty("article_id").GetString().Should().Be("SMS_Sent");
        root.GetProperty("to_protocol").GetString().Should().Be("SMS");
        root.GetProperty("to_address").GetString().Should().Be("sms:+46701740605");
        root.GetProperty("to_name").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("from_address").GetString().Should().Be("user_id:tester");
        root.GetProperty("from_name").GetString().Should().BeEmpty();
        root.GetProperty("subject").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("text").GetString().Should().Be("Probe 1");
        root.GetProperty("html").GetString().Should().Be("Probe 1");
        root.GetProperty("echo").GetProperty("probe").GetString().Should().Be("1-delivered");
        root.GetProperty("quantity").GetInt32().Should().Be(1);
        root.GetProperty("log_uuid").GetString().Should().Be(message.Id);
        root.GetProperty("conversation_uuid").GetString().Should().Be(message.Id);
        root.GetProperty("job_uuid").GetString().Should().Be(message.JobId);
        root.GetProperty("report_time").GetString().Should().Be("2026-11-07T22:48:42.209Z");
        root.GetProperty("failed_details").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("text_linebreaksbr").GetString().Should().Be("Probe 1");
        root.GetProperty("template_optional_line").GetString().Should().Be("--------------");
    }

    [Fact]
    public void A_failed_report_says_the_operator_could_not_route_it()
    {
        var message = Message("""{"to":"sms:+46701740699","text":"Probe 2"}""");

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Failed, _time.GetUtcNow()));

        var root = report.RootElement;
        root.GetProperty("log_status").GetString().Should().Be("txtDELIVERY_FAILED");
        root.GetProperty("log_status_code").GetInt32().Should().Be(21);
        root.GetProperty("failed_reason").GetString().Should().Be("txtFAILED_REASON: txtOPERATOR_ROUTING_ERROR, None");
    }

    [Fact]
    public void A_blocked_report_names_the_message_it_duplicates_and_has_no_report_time()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Hej","echo":{"probe":"D1"}}""") with { DuplicateOf = "c21c0924e06111f19631aa670948fe16" };

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Blocked, _time.GetUtcNow()));

        report.RootElement
            .EnumerateObject()
            .Select(field => field.Name)
            .Should().Equal(
                "log_status", "log_status_code", "failed_reason", "article_id", "to_protocol", "to_address", "to_name",
                "from_address", "from_name", "subject", "text", "html", "echo", "quantity", "log_uuid", "conversation_uuid",
                "job_uuid", "report_time", "failed_details", "text_linebreaksbr", "template_optional_line");

        var root = report.RootElement;
        root.GetProperty("log_status").GetString().Should().Be("txtBLOCKED");
        root.GetProperty("log_status_code").GetInt32().Should().Be(1);
        root.GetProperty("failed_reason").GetString().Should().Be("txtFAILED_REASON: txtDUPLICATE_MESSAGE, Duplicate of message c21c0924e06111f19631aa670948fe16 sent within 5 minutes.");
        root.GetProperty("failed_details").GetString().Should().Be("Duplicate of message c21c0924e06111f19631aa670948fe16 sent within 5 minutes.");
        root.GetProperty("report_time").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("article_id").GetString().Should().Be("SMS_Sent");
        root.GetProperty("to_address").GetString().Should().Be("sms:+46701740605");
        root.GetProperty("echo").GetProperty("probe").GetString().Should().Be("D1");
    }

    [Theory]
    [InlineData("sms:+4670174068X", "txtNUMBER_NOT_NUMERIC")]
    [InlineData("sms:+46 70 174 06 8X", "txtNUMBER_NOT_NUMERIC")]
    [InlineData("sms:+", "txtNOT_A_NUMBER")]
    [InlineData("sms:", "txtMISSING_ADDRESS")]
    public void A_number_K8_blocks_is_reported_blocked_with_the_address_as_sent(string address, string code)
    {
        var message = Message(JsonSerializer.Serialize(new { to = address, text = "Probe V31c: a number K8 blocks." }));

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Blocked, _time.GetUtcNow()));

        report.RootElement
            .EnumerateObject()
            .Select(field => field.Name)
            .Should().Equal(
                "log_status", "log_status_code", "failed_reason", "article_id", "to_protocol", "to_address", "to_name",
                "from_address", "from_name", "subject", "text", "html", "echo", "quantity", "log_uuid", "conversation_uuid",
                "job_uuid", "report_time", "failed_details", "text_linebreaksbr", "template_optional_line");

        var root = report.RootElement;
        root.GetProperty("log_status").GetString().Should().Be("txtBLOCKED");
        root.GetProperty("log_status_code").GetInt32().Should().Be(1);
        root.GetProperty("failed_reason").GetString().Should().Be($"txtFAILED_REASON: {code}, {address}");
        root.GetProperty("failed_details").GetString().Should().Be(address);
        root.GetProperty("to_address").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("subject").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("echo").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("report_time").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("text").GetString().Should().Be("Probe V31c: a number K8 blocks.");
        root.GetProperty("quantity").GetInt32().Should().Be(1);
    }

    [Fact]
    public void Quantity_counts_the_parts()
    {
        var text = "Rad ett\nrad två " + new string('a', 160);
        var message = Message(JsonSerializer.Serialize(new { to = "sms:+46701740605", text }));

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()));

        report.RootElement.GetProperty("quantity").GetInt32().Should().Be(2);
    }

    [Theory]
    [InlineData(70, 70, 1)]
    [InlineData(71, 71, 2)]
    [InlineData(133, 126, 2)]
    [InlineData(134, 126, 2)]
    [InlineData(135, 135, 3)]
    [InlineData(200, 189, 3)]
    [InlineData(201, 189, 3)]
    public void A_ucs2_text_of_several_parts_is_reported_with_63_characters_a_part(
        int length,
        int reportedLength,
        int quantity)
    {
        var text = "ł" + new string('a', length - 1);
        var message = Message(JsonSerializer.Serialize(new { to = "sms:+46701740605", text }));

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()));

        report.RootElement.GetProperty("text").GetString().Should().Be(text[..reportedLength]);
        report.RootElement.GetProperty("quantity").GetInt32().Should().Be(quantity);
    }

    [Fact]
    public void A_gsm_text_of_several_parts_is_reported_whole()
    {
        var text = new string('a', 307);
        var message = Message(JsonSerializer.Serialize(new { to = "sms:+46701740605", text }));

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()));

        report.RootElement.GetProperty("text").GetString().Should().Be(text);
        report.RootElement.GetProperty("quantity").GetInt32().Should().Be(3);
    }

    [Fact]
    public void A_subject_heads_the_text_with_a_blank_line()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Your order has shipped.","subject":"Acme"}""");

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()));

        report.RootElement.GetProperty("text").GetString().Should().Be("Acme\n\nYour order has shipped.");
    }

    [Fact]
    public void An_empty_subject_leaves_the_text_as_the_message()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Your order has shipped.","subject":""}""");

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()));

        report.RootElement.GetProperty("text").GetString().Should().Be("Your order has shipped.");
    }

    [Fact]
    public void Html_and_text_linebreaksbr_keep_each_line_break_after_a_br()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Line one\nline two","subject":"Acme"}""");

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()));

        report.RootElement.GetProperty("html").GetString().Should().Be("Acme<br>\n<br>\nLine one<br>\nline two");
        report.RootElement.GetProperty("text_linebreaksbr").GetString().Should().Be("Acme<br>\n<br>\nLine one<br>\nline two");
    }

    [Fact]
    public void The_text_leaves_the_header_out_and_the_quantity_counts_it()
    {
        var message = Message(
            JsonSerializer.Serialize(new { to = "sms:+46701740605", text = new string('a', 158), sms_header = "H" }));

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()));

        report.RootElement.GetProperty("text").GetString().Should().Be(new string('a', 158));
        report.RootElement.GetProperty("quantity").GetInt32().Should().Be(2);
    }

    [Fact]
    public void Html_is_the_text_also_when_the_request_has_an_html_of_its_own()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Probe text.","html":"<p><b>Probe</b> html.</p>"}""");

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()));

        report.RootElement.GetProperty("html").GetString().Should().Be("Probe text.");
    }

    [Fact]
    public void A_request_without_echo_reports_null()
    {
        var message = Message("""{"to":"sms:+46701740605","text":"Hej"}""");

        using var report = Serialize(DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow()));

        report.RootElement.GetProperty("echo").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public void An_XML_sends_echo_is_reported_as_the_strings_K8_read()
    {
        var converted = XmlBody.Convert(Encoding.UTF8.GetBytes(XmlBodyTests.EchoAsElements))
            .Should().BeOfType<ConvertedXml>().Subject;
        var request = SendRequestReader.ReadConverted(converted.Fields).Should().BeOfType<Accepted>().Subject.Request;
        var message = new MessageFactory(_time, Options.Create(new EmulatorOptions()))
            .Create([request], "tester", converted.Text, "application/xml")
            .Messages
            .Single();

        var report = DeliveryReport.For(message, ReportStatus.Delivered, _time.GetUtcNow());

        PythonJson.Dumps(report.Post().Fields).Should().Contain(
            """
            "echo": {"probe": "WX4", "n": "1", "flag": "true", "none": "", "list": ["a", "b"]}
            """);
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

    private static JsonDocument Serialize(DeliveryReport report) => JsonDocument.Parse(report.Post().Fields.GetRawText());
}
