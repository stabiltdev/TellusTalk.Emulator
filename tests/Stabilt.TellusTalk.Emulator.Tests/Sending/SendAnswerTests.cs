using Microsoft.Net.Http.Headers;
using Stabilt.TellusTalk.Emulator.Sending.HttpResults;

namespace Stabilt.TellusTalk.Emulator.Tests.Sending;

public sealed class SendAnswerTests
{
    private const string Id = "5d656a5cdafd11f1ba39a2551b38e481";

    private static readonly SendResponse OneRecipient = new(Id, Id, null, null, Id, null, 1);

    private static readonly SendResponse ListsOfOne = new(
        Id,
        Id,
        [new InvalidAddress("not an address", "Unknown Address Type")],
        null,
        null,
        [new InvalidAddress("sms:+4670174067X", "Number Not Numeric")],
        2);

    private static readonly SendResponse ListOfTwo = new(
        Id,
        Id,
        null,
        null,
        null,
        [
            new InvalidAddress("sms:+4670174068X", "Number Not Numeric"),
            new InvalidAddress("sms:+4670174067X", "Number Not Numeric"),
        ],
        2);

    [Theory]
    [InlineData(null, nameof(AnswerFormat.Json), nameof(AnswerFormat.Json))]
    [InlineData(null, nameof(AnswerFormat.Xml), nameof(AnswerFormat.Xml))]
    [InlineData("*/*", nameof(AnswerFormat.Json), nameof(AnswerFormat.Json))]
    [InlineData("*/*", nameof(AnswerFormat.Xml), nameof(AnswerFormat.Xml))]
    [InlineData("application/xml", nameof(AnswerFormat.Json), nameof(AnswerFormat.Xml))]
    [InlineData("application/json", nameof(AnswerFormat.Xml), nameof(AnswerFormat.Json))]
    [InlineData("text/xml", nameof(AnswerFormat.Json), nameof(AnswerFormat.Xml))]
    [InlineData("application/x-www-form-urlencoded", nameof(AnswerFormat.Json), nameof(AnswerFormat.Form))]
    [InlineData(
        "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8",
        nameof(AnswerFormat.Json),
        nameof(AnswerFormat.Xml))]
    [InlineData("application/xml;q=0.5, application/json", nameof(AnswerFormat.Xml), nameof(AnswerFormat.Json))]
    [InlineData("application/xml;q=0", nameof(AnswerFormat.Json), nameof(AnswerFormat.Json))]
    [InlineData("application/xml, application/json", nameof(AnswerFormat.Json), nameof(AnswerFormat.Xml))]
    [InlineData("APPLICATION/XML", nameof(AnswerFormat.Json), nameof(AnswerFormat.Xml))]
    [InlineData("text/html", nameof(AnswerFormat.Xml), nameof(AnswerFormat.Xml))]
    public void The_answer_takes_the_first_format_accept_names_by_quality_else_the_bodys(
        string? accept,
        string body,
        string expected)
    {
        var format = AnswerFormats.Choose(Accept(accept), Enum.Parse<AnswerFormat>(body));

        format.Should().Be(Enum.Parse<AnswerFormat>(expected));
    }

    [Fact]
    public void An_answer_to_one_recipient_is_written_in_XML_as_K8_writes_it()
    {
        var xml = SendAnswer.Write(OneRecipient, AnswerFormat.Xml);

        xml.Should().Be(
            $"<root><job_id>{Id}</job_id><job_uuid>{Id}</job_uuid><log_uuid>{Id}</log_uuid>" +
            "<job_size>1</job_size></root>");
    }

    [Fact]
    public void A_list_of_one_object_is_written_in_XML_as_one_element_holding_its_fields()
    {
        var xml = SendAnswer.Write(ListsOfOne, AnswerFormat.Xml);

        xml.Should().Be(
            $"<root><job_id>{Id}</job_id><job_uuid>{Id}</job_uuid>" +
            "<invalid_report_to><address>not an address</address><error>Unknown Address Type</error>" +
            "</invalid_report_to>" +
            "<invalid_recipients><address>sms:+4670174067X</address><error>Number Not Numeric</error>" +
            "</invalid_recipients>" +
            "<job_size>2</job_size></root>");
    }

    [Fact]
    public void A_list_of_two_objects_is_written_in_XML_as_an_element_each_in_order()
    {
        var xml = SendAnswer.Write(ListOfTwo, AnswerFormat.Xml);

        xml.Should().Be(
            $"<root><job_id>{Id}</job_id><job_uuid>{Id}</job_uuid>" +
            "<invalid_recipients><address>sms:+4670174068X</address><error>Number Not Numeric</error>" +
            "</invalid_recipients>" +
            "<invalid_recipients><address>sms:+4670174067X</address><error>Number Not Numeric</error>" +
            "</invalid_recipients>" +
            "<job_size>2</job_size></root>");
    }

    [Fact]
    public void Text_in_an_XML_answer_is_escaped_and_written_in_ASCII()
    {
        var response = new SendResponse(
            Id,
            Id,
            null,
            null,
            Id,
            [new InvalidAddress("sms:<å&>", "Number Not Numeric")],
            1);

        var xml = SendAnswer.Write(response, AnswerFormat.Xml);

        xml.Should().Contain("<address>sms:&lt;&#229;&amp;&gt;</address>");
    }

    [Fact]
    public void An_empty_value_in_an_XML_answer_is_written_as_an_empty_element()
    {
        var response = new SendResponse(
            Id,
            Id,
            [new InvalidAddress(string.Empty, "Unknown Address Type")],
            null,
            Id,
            null,
            1);

        var xml = SendAnswer.Write(response, AnswerFormat.Xml);

        xml.Should().Contain("<invalid_report_to><address /><error>Unknown Address Type</error></invalid_report_to>");
    }

    [Fact]
    public void An_answer_to_one_recipient_is_written_as_a_form_as_K8_writes_it()
    {
        var form = SendAnswer.Write(OneRecipient, AnswerFormat.Form);

        form.Should().Be($"job_id={Id}&job_size=1&job_uuid={Id}&log_uuid={Id}");
    }

    [Fact]
    public void A_list_of_one_object_is_written_as_a_form_pair_of_its_json_dumps()
    {
        var form = SendAnswer.Write(ListsOfOne, AnswerFormat.Form);

        form.Should().Be(
            "invalid_recipients=%7B%22address%22%3A+%22sms%3A%2B4670174067X%22%2C+" +
            "%22error%22%3A+%22Number+Not+Numeric%22%7D" +
            "&invalid_report_to=%7B%22address%22%3A+%22not+an+address%22%2C+" +
            "%22error%22%3A+%22Unknown+Address+Type%22%7D" +
            $"&job_id={Id}&job_size=2&job_uuid={Id}");
    }

    [Fact]
    public void A_list_of_two_objects_is_written_as_a_form_pair_each_in_order()
    {
        var form = SendAnswer.Write(ListOfTwo, AnswerFormat.Form);

        form.Should().Be(
            "invalid_recipients=%7B%22address%22%3A+%22sms%3A%2B4670174068X%22%2C+" +
            "%22error%22%3A+%22Number+Not+Numeric%22%7D" +
            "&invalid_recipients=%7B%22address%22%3A+%22sms%3A%2B4670174067X%22%2C+" +
            "%22error%22%3A+%22Number+Not+Numeric%22%7D" +
            $"&job_id={Id}&job_size=2&job_uuid={Id}");
    }

    [Fact]
    public void An_answer_to_one_recipient_is_written_in_JSON_as_K8_writes_it()
    {
        var json = SendAnswer.Write(OneRecipient, AnswerFormat.Json);

        json.Should().Be($$"""{"job_id":"{{Id}}","job_uuid":"{{Id}}","log_uuid":"{{Id}}","job_size":1}""");
    }

    private static IList<MediaTypeHeaderValue> Accept(string? header) =>
        header is null ? [] : MediaTypeHeaderValue.ParseList([header]);
}
