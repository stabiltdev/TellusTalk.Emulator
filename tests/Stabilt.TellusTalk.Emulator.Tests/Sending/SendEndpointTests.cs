using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Requests;
using Stabilt.TellusTalk.Emulator.Tests.Sending.Reading;
using Stabilt.TellusTalk.Emulator.Tests.Support;

namespace Stabilt.TellusTalk.Emulator.Tests.Sending;

public sealed class SendEndpointTests
{
    private const string Uuid1 = "^[0-9a-f]{12}1[0-9a-f]{3}[89ab][0-9a-f]{15}$";

    private const string Probe = """{"to":"sms:+46701740605","text":"Probe 1"}""";

    private const string XmlProbe = "<root><to>sms:+46701740605</to><text>Probe XML</text></root>";

    private const string FormProbe = "to=sms%3A%2B46701740605&text=Probe+form";

    private const string UnauthorizedText =
        "The server could not verify that you are authorized to access the URL requested. You either supplied the wrong " +
        "credentials (e.g. a bad password), or your browser doesn't understand how to supply the credentials required.";

    [Fact]
    public async Task A_send_without_credentials_is_refused_with_TellusTalks_text_and_no_challenge()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(Probe, user: null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be(UnauthorizedText);
        response.Headers.WwwAuthenticate.Should().BeEmpty();
        response.Headers.Contains("X-Request-Id").Should().BeTrue();
    }

    [Fact]
    public async Task Credentials_without_a_colon_are_refused()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await SendWithAuthorization(emulator, "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("no-colon")));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("basic")]
    [InlineData("BASIC")]
    public async Task The_authorization_scheme_is_read_in_any_case(string scheme)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await SendWithAuthorization(emulator, scheme, Convert.ToBase64String(Encoding.UTF8.GetBytes("tester:secret")));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_form_send_is_caught_and_answered_as_a_form_as_K8_answers_it()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(FormProbe, contentType: "application/x-www-form-urlencoded");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/x-www-form-urlencoded");
        (await Body(response)).Should().MatchRegex(
            "^job_id=(?<id>[0-9a-f]{32})&job_size=1&job_uuid=\\k<id>&log_uuid=\\k<id>$");
        var message = Store(emulator).List().Should().ContainSingle().Subject;
        message.Text.Should().Be("Probe form");
        message.RawRequest.Should().Be(FormProbe);
        message.RequestContentType.Should().Be("application/x-www-form-urlencoded");
    }

    [Theory]
    [InlineData("application/x-www-form-urlencoded; charset=utf-8")]
    [InlineData("APPLICATION/X-WWW-FORM-URLENCODED")]
    public async Task Every_form_type_is_read_as_a_form(string contentType)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(FormProbe, contentType: contentType);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Store(emulator).List().Should().ContainSingle().Which.Text.Should().Be("Probe form");
    }

    [Fact]
    public async Task A_form_with_two_to_is_a_send_to_two_recipients()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            "to=sms%3A%2B46701740605&to=sms%3A%2B46701740606&text=Probe+form",
            contentType: "application/x-www-form-urlencoded");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Body(response)).Should().MatchRegex("^job_id=(?<id>[0-9a-f]{32})&job_size=2&job_uuid=\\k<id>$");
        Store(emulator).List()
            .Select(message => message.To.Address)
            .Should().BeEquivalentTo(["+46701740605", "+46701740606"]);
    }

    [Fact]
    public async Task A_forms_charset_is_ignored_and_its_bytes_are_read_as_UTF_8()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            "to=sms%3A%2B46701740605&text=%C3%A5",
            contentType: "application/x-www-form-urlencoded; charset=iso-8859-1");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Store(emulator).List().Should().ContainSingle().Which.Text.Should().Be("å");
    }

    [Fact]
    public async Task A_form_send_is_answered_in_the_format_Accept_names()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            FormProbe,
            contentType: "application/x-www-form-urlencoded",
            accept: "application/json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
    }

    [Theory]
    [InlineData("to=sms%3A%2B46701740605&text=a&text=b", "key: text is of type list expected (str)")]
    [InlineData("to=sms%3A%2B46701740605", "key: text is missing or empty")]
    public async Task A_form_is_refused_as_K8_refuses_one(string form, string text)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(form, contentType: "application/x-www-form-urlencoded");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be(text);
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_multipart_form_send_is_caught_and_answered_as_a_form()
    {
        await using var emulator = new EmulatorFactory();
        const string body = "--probe\r\nContent-Disposition: form-data; name=\"to\"\r\n\r\nsms:+46701740605\r\n" +
            "--probe\r\nContent-Disposition: form-data; name=\"text\"\r\n\r\nProbe multipart\r\n--probe--\r\n";

        using var response = await emulator.Send(body, contentType: "multipart/form-data; boundary=probe");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/x-www-form-urlencoded");
        var message = Store(emulator).List().Should().ContainSingle().Subject;
        message.Text.Should().Be("Probe multipart");
        message.RawRequest.Should().Be(body);
        message.RequestContentType.Should().Be("multipart/form-data; boundary=probe");
    }

    [Fact]
    public async Task A_multipart_form_is_refused_as_K8_refuses_one()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            "--probeY\r\nContent-Disposition: form-data; name=\"to\"\r\n\r\nsms:+46701740690\r\n" +
            "--probeY\r\nContent-Disposition: form-data; name=\"text\"\r\n\r\nProbe YM1: a multipart form.\r\n" +
            "--probeY\r\nContent-Disposition: form-data; name=\"sms_max_parts\"\r\n\r\nabc\r\n--probeY--\r\n",
            contentType: "multipart/form-data; boundary=probeY");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("Invalid sms_max_parts not an int: abc");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_form_body_that_is_not_UTF_8_is_refused_as_k8_refuses_its_bytes()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            [.. Encoding.ASCII.GetBytes("to=sms%3A%2B46701740605&text="), 0xE5],
            "application/x-www-form-urlencoded");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        (await Body(response)).Should().Be(
            """[{"type":"dict_type","loc":["dict[any,any]"],"msg":"Input should be a valid dictionary","input":"<Excluded bytes:len=30>"},{"type":"list_type","loc":["list[dict[any,any]]"],"msg":"Input should be a valid list","input":"<Excluded bytes:len=30>"}]""" + "\n");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_form_body_of_empty_pairs_is_refused_as_k8_refuses_its_bytes()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("&&", contentType: "application/x-www-form-urlencoded");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        (await Body(response)).Should().Contain("<Excluded bytes:len=2>");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task An_empty_form_body_is_refused_as_an_empty_object()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(string.Empty, contentType: "application/x-www-form-urlencoded");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("key: to is missing or empty");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_forms_count_and_flag_are_read_without_a_wrong_type_warning()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            FormProbe + "&sms_flash=true&sms_max_parts=2",
            contentType: "application/x-www-form-urlencoded");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var message = Store(emulator).List().Should().ContainSingle().Subject;
        message.Request.Flash.Should().BeTrue();
        message.Request.MaxParts.Should().Be(2);
        message.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task A_forms_echo_names_are_its_echo_without_an_unknown_field_warning()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            FormProbe + "&echo_probe=WF2&echo_n=1",
            contentType: "application/x-www-form-urlencoded");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var message = Store(emulator).List().Should().ContainSingle().Subject;
        message.Request.Body.Echo.GetRawText().Should().Be("""{"probe":"WF2","n":"1"}""");
        message.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task A_forms_report_address_carries_its_settings()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            FormProbe + "&report_to=https%3A%7B%22content_type%22%3A%22application%2Fx-www-form-urlencoded%22%7D" +
            "%3A%2F%2Fexample.se%2Freports",
            contentType: "application/x-www-form-urlencoded");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var message = Store(emulator).List().Should().ContainSingle().Subject;
        var address = message.Request.ReportTo.Should().ContainSingle().Subject;
        address.ContentType.Should().Be("application/x-www-form-urlencoded");
        address.Target.Should().Be("https://example.se/reports");
    }

    [Fact]
    public async Task An_XML_send_is_caught_and_answered_in_XML_as_K8_answers_it()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(XmlProbe, contentType: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/xml");
        (await Body(response)).Should().MatchRegex(
            "^<root><job_id>(?<id>[0-9a-f]{32})</job_id><job_uuid>\\k<id></job_uuid><log_uuid>\\k<id></log_uuid>" +
            "<job_size>1</job_size></root>$");
        var message = Store(emulator).List().Should().ContainSingle().Subject;
        message.Text.Should().Be("Probe XML");
        message.RawRequest.Should().Be(XmlProbe);
        message.RequestContentType.Should().Be("application/xml");
    }

    [Theory]
    [InlineData("text/xml")]
    [InlineData("application/xml; charset=utf-8")]
    [InlineData("APPLICATION/XML")]
    public async Task Every_XML_type_is_read_as_XML(string contentType)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(XmlProbe, contentType: contentType);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/xml");
        Store(emulator).List().Should().ContainSingle().Which.Text.Should().Be("Probe XML");
    }

    [Fact]
    public async Task An_XML_send_that_accepts_JSON_is_answered_in_JSON()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(XmlProbe, contentType: "application/xml", accept: "application/json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        (await Answer(response)).Should().Be("""{"job_id":"<id>","job_uuid":"<id>","log_uuid":"<id>","job_size":1}""");
    }

    [Fact]
    public async Task Two_text_elements_are_refused_as_K8_refuses_a_list_of_text()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            "<root><to>sms:+46701740605</to><text>Probe one</text><text>Probe two</text></root>",
            contentType: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("key: text is of type list expected (str)");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task XML_without_text_is_refused_as_K8_refuses_it()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            "<root><to>sms:+46701740605</to></root>",
            contentType: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("key: text is missing or empty");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task XML_without_its_closing_tag_is_answered_500_with_expats_text_and_nothing_is_caught()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(XmlBodyTests.Unclosed, contentType: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("no element found: line 1, column 84");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_prefix_that_is_not_declared_is_answered_500_with_expats_text()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(XmlBodyTests.UndeclaredPrefix, contentType: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("unbound prefix: line 1, column 6");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_declaration_of_another_encoding_than_the_bytes_is_answered_500_with_expats_text()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(XmlBodyTests.Utf16Declared, contentType: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("encoding specified in XML declaration is incorrect: line 1, column 30");
        Store(emulator).List().Should().BeEmpty();
    }

    [Theory]
    [InlineData("x-no-such-encoding", "unknown encoding: x-no-such-encoding")]
    [InlineData("utf-32", "multi-byte encodings are not supported")]
    public async Task An_encoding_K8_cannot_read_is_answered_500_with_Pythons_text_and_nothing_is_caught(
        string declared,
        string text)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            XmlBodyTests.Declaring(declared, "Probe"),
            contentType: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be(text);
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_body_whose_first_bytes_do_not_decode_is_answered_500_and_nothing_is_caught()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send([0x4C, 0x6F, 0xA7, 0x94], "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("not well-formed (invalid token): line 1, column 0");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_UTF_32_body_is_answered_500_at_its_first_U_0000_and_nothing_is_caught()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            Encoding.UTF32.GetBytes(XmlBodyTests.LongElementOfEmoji),
            "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("not well-formed (invalid token): line 1, column 1");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task An_ISO_8859_1_body_is_caught_with_its_text_and_request_decoded()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            Encoding.Latin1.GetBytes(XmlBodyTests.Latin1Declared),
            "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var message = Store(emulator).List().Should().ContainSingle().Subject;
        message.Text.Should().Be("Probe WX2: åäö & <b>CDATA</b>");
        message.RawRequest.Should().Be(XmlBodyTests.Latin1Declared);
    }

    [Theory]
    [InlineData("windows-1252", 1252)]
    [InlineData("cp1252", 1252)]
    [InlineData("ISO-8859-15", 28605)]
    public async Task A_body_in_a_single_byte_encoding_its_declaration_names_is_caught_with_its_text_decoded(
        string declared,
        int codePage)
    {
        await using var emulator = new EmulatorFactory();
        var xml = XmlBodyTests.Declaring(declared, XmlBodyTests.EuroAndSwedish);

        using var response = await emulator.Send(XmlBodyTests.CodePage(codePage).GetBytes(xml), "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var message = Store(emulator).List().Should().ContainSingle().Subject;
        message.Text.Should().Be(XmlBodyTests.EuroAndSwedish);
        message.RawRequest.Should().Be(xml);
    }

    [Fact]
    public async Task The_same_text_to_the_same_number_in_XML_after_JSON_is_held_back()
    {
        await using var emulator = new EmulatorFactory();
        using var first = await emulator.Send("""{"to":"sms:+46701740605","text":"Probe XML"}""");

        using var second = await emulator.Send(XmlProbe, contentType: "application/xml");

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        var held = Store(emulator).List(MessageState.Blocked).Should().ContainSingle().Subject;
        held.RequestContentType.Should().Be("application/xml");
        held.RawRequest.Should().Be(XmlProbe);
    }

    [Fact]
    public async Task A_whole_number_in_sms_max_parts_counts_in_an_XML_send()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            "<root><to>sms:+46701740605</to><text>Probe parts</text><sms_max_parts>1</sms_max_parts></root>",
            contentType: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Store(emulator).List().Should().ContainSingle().Which.Sms!.MaxParts.Should().Be(1);
    }

    [Theory]
    [InlineData(
        "<root><to>sms:+46701740681</to><text>Probe XS1</text><sms_max_parts>abc</sms_max_parts></root>",
        "application/xml",
        "Invalid sms_max_parts not an int: abc")]
    [InlineData(
        "<root><to>sms:+46701740682</to><text>Probe XS2</text><sms_max_parts>1.0</sms_max_parts></root>",
        "application/xml",
        "Invalid sms_max_parts not an int: 1.0")]
    [InlineData(
        "<root><to>sms:+46701740685</to><text>Probe XS5</text><sms_validity_time>abc</sms_validity_time></root>",
        "application/xml",
        "Invalid sms_validity_time not an int: abc")]
    [InlineData(
        """{"to":"sms:+46701740686","text":"Probe XJ1","sms_max_parts":"abc"}""",
        "application/json",
        "Invalid sms_max_parts not an int: abc")]
    [InlineData(
        """{"to":"sms:+46701740689","text":"Probe XJ4","sms_validity_time":"1.0"}""",
        "application/json",
        "Invalid sms_validity_time not an int: 1.0")]
    [InlineData(
        """{"to":"sms:+46701740690","text":"Probe XJ5","sms_max_parts":[1]}""",
        "application/json",
        "Invalid sms_max_parts not an int: [1]")]
    public async Task A_count_Pythons_int_refuses_is_refused_with_k8s_text_as_html(
        string body,
        string contentType,
        string text)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(body, contentType: contentType);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be(text);
        Store(emulator).List().Should().BeEmpty();
    }

    [Theory]
    [InlineData("sms_flash", "<to>sms:+46701740683</to><text>Probe XS3</text>")]
    [InlineData("sms_single_thread", "<to>sms:+46701740684</to><text>Probe XS4</text>")]
    public async Task An_XML_flag_of_yes_is_caught_with_a_warning_that_TellusTalks_reading_is_unknown(
        string field,
        string fields)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            $"<root>{fields}<{field}>yes</{field}></root>",
            contentType: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/xml");
        Store(emulator).List().Should().ContainSingle().Which.Warnings.Should().Equal(new Warning(
            WarningCodes.WrongJsonType,
            field,
            $"'{field}' should be true or false; TellusTalk accepts the request, " +
            "but how it reads the value is unknown."));
    }

    [Fact]
    public async Task A_fraction_in_sms_max_parts_is_caught_with_its_whole_part_as_the_count()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            """{"to":"sms:+46701740687","text":"Probe XJ2","sms_max_parts":1.5}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        var message = Store(emulator).List().Should().ContainSingle().Subject;
        message.Sms!.MaxParts.Should().Be(1);
        message.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task True_in_sms_max_parts_is_caught_with_one_as_the_count_and_a_warning()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            """{"to":"sms:+46701740688","text":"Probe XJ3","sms_max_parts":true}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        var message = Store(emulator).List().Should().ContainSingle().Subject;
        message.Sms!.MaxParts.Should().Be(1);
        message.Warnings.Should().Equal(new Warning(
            WarningCodes.WrongJsonType,
            "sms_max_parts",
            "'sms_max_parts' should be a number; TellusTalk accepts the request, " +
            "but how it reads the value is unknown."));
    }

    [Fact]
    public async Task False_in_sms_max_parts_is_caught_with_the_users_max_number_of_parts_and_warnings()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            """{"to":"sms:+46701740691","text":"Probe false","sms_max_parts":false}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var message = Store(emulator).List().Should().ContainSingle().Subject;
        message.Sms!.MaxParts.Should().Be(8);
        message.Warnings
            .Select(warning => warning.Code)
            .Should().Equal(WarningCodes.WrongJsonType, WarningCodes.MaxPartsInvalid);
    }

    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/octet-stream")]
    public async Task A_body_of_another_type_is_refused_as_k8_refuses_its_bytes(string contentType)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            """{"to":"sms:+46701740692","text":"Probe V33f: JSON sent as text/plain."}""",
            contentType: contentType);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        (await Body(response)).Should().Be(
            """[{"type":"dict_type","loc":["dict[any,any]"],"msg":"Input should be a valid dictionary","input":"<Excluded bytes:len=71>"},{"type":"list_type","loc":["list[dict[any,any]]"],"msg":"Input should be a valid list","input":"<Excluded bytes:len=71>"}]""" + "\n");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_JSON_list_is_refused_as_k8_refuses_it()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""["sms:+46701740692", "Probe V33d: a JSON list."]""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        (await Body(response)).Should().Be(
            """[{"type":"dict_type","loc":["dict[any,any]"],"msg":"Input should be a valid dictionary","input":["sms:+46701740692","Probe V33d: a JSON list."]},{"type":"dict_type","loc":["list[dict[any,any]]",0],"msg":"Input should be a valid dictionary","input":"sms:+46701740692"},{"type":"dict_type","loc":["list[dict[any,any]]",1],"msg":"Input should be a valid dictionary","input":"Probe V33d: a JSON list."}]""" + "\n");
    }

    [Fact]
    public async Task A_JSON_list_64_levels_deep_is_refused_with_each_input_as_sent()
    {
        await using var emulator = new EmulatorFactory();
        var deep = new string('[', 63) + new string(']', 63);

        using var response = await emulator.Send($"[1,{deep}]");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        using var errors = JsonDocument.Parse(await Body(response), new JsonDocumentOptions { MaxDepth = 128 });
        errors.RootElement
            .EnumerateArray()
            .Select(error => error.GetProperty("loc").GetRawText())
            .Should().Equal("""["dict[any,any]"]""", """["list[dict[any,any]]",0]""", """["list[dict[any,any]]",1]""");
        errors.RootElement
            .EnumerateArray()
            .Select(error => error.GetProperty("input").GetRawText())
            .Should().Equal($"[1,{deep}]", "1", deep);
    }

    [Fact]
    public async Task A_JSON_content_type_with_a_charset_is_accepted()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(Probe, contentType: "application/json; charset=utf-8");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("{", "application/json")]
    [InlineData("", "application/json")]
    [InlineData("", "text/plain")]
    public async Task JSON_that_does_not_parse_and_an_empty_body_are_refused_as_k8_refuses_a_body_without_to(
        string body,
        string contentType)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(body, contentType: contentType);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("key: to is missing or empty");
    }

    [Fact]
    public async Task A_JSON_body_64_levels_deep_is_caught()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(DeepJson(64, "Probe 64 levels deep"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Store(emulator).List().Should().ContainSingle().Which.Text.Should().Be("Probe 64 levels deep");
    }

    [Fact]
    public async Task A_JSON_body_65_levels_deep_is_read_as_an_empty_object()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(DeepJson(65, "Probe 65 levels deep"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Body(response)).Should().Be("key: to is missing or empty");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task An_XML_body_64_levels_deep_is_caught()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(DeepXml(64, "Probe 64 levels deep"), contentType: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Store(emulator).List().Should().ContainSingle().Which.Text.Should().Be("Probe 64 levels deep");
    }

    [Fact]
    public async Task An_XML_body_65_levels_deep_is_read_as_an_empty_object()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(DeepXml(65, "Probe 65 levels deep"), contentType: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Body(response)).Should().Be("key: to is missing or empty");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_request_without_a_recipient_is_refused_as_k8_does()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""{"text":"Hej"}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("key: to is missing or empty");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task Attachments_k8_cannot_take_are_answered_500_with_k8s_text()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""{"to":"sms:+46701740605","text":"Hej","attachments":null}""");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("'NoneType' object is not iterable");
        Store(emulator).List().Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, Probe, "application/json", null)]
    [InlineData(HttpStatusCode.OK, FormProbe, "application/x-www-form-urlencoded", "tester")]
    [InlineData(HttpStatusCode.BadRequest, Probe, "text/plain", "tester")]
    [InlineData(HttpStatusCode.BadRequest, "[1]", "application/json", "tester")]
    [InlineData(HttpStatusCode.BadRequest, """{"to":"log:+46701740605","text":"Hej"}""", "application/json", "tester")]
    [InlineData(HttpStatusCode.BadRequest, "{", "application/json", "tester")]
    [InlineData(HttpStatusCode.BadRequest, """{"text":"Hej"}""", "application/json", "tester")]
    [InlineData(HttpStatusCode.BadRequest, """{"to":"sms:+46701740605","text":"Hej","subject":5}""", "application/json", "tester")]
    [InlineData(HttpStatusCode.InternalServerError, """{"to":"sms:+46701740605","text":"Hej","attachments":null}""", "application/json", "tester")]
    [InlineData(HttpStatusCode.OK, Probe, "application/json", "tester")]
    [InlineData(HttpStatusCode.OK, XmlProbe, "application/xml", "tester")]
    [InlineData(HttpStatusCode.InternalServerError, XmlBodyTests.Unclosed, "application/xml", "tester")]
    public async Task Every_answer_to_a_send_carries_TellusTalks_headers_and_a_content_length(
        HttpStatusCode status,
        string json,
        string contentType,
        string? user)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(json, user, contentType);

        response.StatusCode.Should().Be(status);
        await response.ShouldCarryTellusTalksHeadersAndAContentLength();
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task Another_method_than_POST_on_send_v1_is_answered_404_as_k8_answers_a_GET(string method)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await Request(emulator, new HttpMethod(method), "/send/v1");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/plain");
        response.Content.Headers.Allow.Should().Equal("POST");
        (await Body(response)).Should().Be($"Method not supported: {method}");
        await response.ShouldCarryTellusTalksHeadersAndAContentLength();
    }

    [Fact]
    public async Task Another_method_on_send_v1_is_answered_404_without_credentials_too()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await Request(emulator, HttpMethod.Get, "/send/v1", user: null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Body(response)).Should().Be("Method not supported: GET");
    }

    [Theory]
    [InlineData("POST", "/send/v2")]
    [InlineData("GET", "/send")]
    [InlineData("POST", "/sms/send")]
    public async Task A_path_k8_does_not_serve_is_answered_404_with_k8s_text_as_html(string method, string path)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await Request(emulator, new HttpMethod(method), path);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be(
            "The requested URL was not found on the server. If you entered the URL manually please check your spelling and try again.");
        response.Content.Headers.ContentLength.Should().Be(120);
        await response.ShouldCarryTellusTalksHeadersAndAContentLength();
    }

    [Theory]
    [InlineData("GET", "/api/unknown", HttpStatusCode.NotFound)]
    [InlineData("POST", "/api/messages", HttpStatusCode.MethodNotAllowed)]
    [InlineData("POST", "/", HttpStatusCode.MethodNotAllowed)]
    [InlineData("GET", "/css/unknown.css", HttpStatusCode.NotFound)]
    public async Task The_emulators_own_paths_keep_the_frameworks_answers(string method, string path, HttpStatusCode status)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await Request(emulator, new HttpMethod(method), path);

        response.StatusCode.Should().Be(status);
        response.Headers.Contains("X-Request-Id").Should().BeFalse();
    }

    [Fact]
    public async Task A_send_to_other_channels_only_is_answered_and_each_recipient_stored()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""{"to":["email:test.user@example.se","voice:+46701740606"],"text":"Hej"}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var answer = JsonDocument.Parse(await Body(response));
        answer.RootElement.GetProperty("job_size").GetInt32().Should().Be(2);
        Store(emulator).List()
            .Select(message => message.To.Channel)
            .Should().BeEquivalentTo([MessageChannel.Email, MessageChannel.Voice]);
    }

    [Fact]
    public async Task A_send_beside_another_channel_counts_every_recipient_and_stores_each_under_an_id_of_its_own()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""{"to":["sms:+46701740605","email:test.user@example.se"],"text":"Hej"}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var answer = JsonDocument.Parse(await Body(response));
        answer.RootElement.GetProperty("job_size").GetInt32().Should().Be(2);
        var messages = Store(emulator).List();
        messages
            .Select(message => message.To.Address)
            .Should().BeEquivalentTo(["+46701740605", "test.user@example.se"]);
        messages.Should().AllSatisfy(message => message.Id.Should().NotBe(message.JobId));
    }

    [Fact]
    public async Task A_sender_field_TellusTalk_refuses_is_answered_with_its_text_as_html()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            """{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"nonsense","subject":"Acme"}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be(
            "Invalid sms_originator_source: nonsense; must be one of frozenset({'replysms', 'number', 'text', 'subject'})");
        response.Headers.Contains("X-Request-Id").Should().BeTrue();
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_send_is_answered_as_TellusTalk_answers_one()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(Probe);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");

        using var answer = JsonDocument.Parse(await Body(response));
        var root = answer.RootElement;
        root.EnumerateObject()
            .Select(property => property.Name)
            .Should().Equal("job_id", "job_uuid", "log_uuid", "job_size");
        var jobId = root.GetProperty("job_id").GetString();
        jobId.Should().MatchRegex(Uuid1);
        root.GetProperty("job_uuid").GetString().Should().Be(jobId);
        root.GetProperty("log_uuid").GetString().Should().Be(jobId);
        root.GetProperty("job_size").ValueKind.Should().Be(JsonValueKind.Number);
        root.GetProperty("job_size").GetInt32().Should().Be(1);

        var requestId = response.Headers
            .GetValues("X-Request-Id")
            .Single();
        requestId.Should().MatchRegex(Uuid1).And.NotBe(jobId);
        Header(response, "X-Content-Type-Options").Should().Be("nosniff");
        Header(response, "Strict-Transport-Security").Should().Be("max-age=31536000; includeSubDomains");
        Header(response, "Cross-Origin-Opener-Policy").Should().Be("same-origin");
        Header(response, "Referrer-Policy").Should().Be("strict-origin-when-cross-origin");
        Header(response, "Cross-Origin-Resource-Policy").Should().Be("same-origin");
        Header(response, "Permissions-Policy").Should().Be("geolocation=(), camera=(), microphone=()");
        response.Headers.Server.Should().BeEmpty();

        Store(emulator).List().Should().ContainSingle().Which.UserName.Should().Be("tester");
    }

    [Fact]
    public async Task A_JSON_send_that_accepts_XML_is_answered_in_XML()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(Probe, accept: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/xml");
        (await Body(response)).Should().MatchRegex(
            "^<root><job_id>(?<id>[0-9a-f]{32})</job_id><job_uuid>\\k<id></job_uuid><log_uuid>\\k<id></log_uuid>" +
            "<job_size>1</job_size></root>$");
    }

    [Fact]
    public async Task A_JSON_send_that_accepts_a_form_is_answered_as_a_form()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(Probe, accept: "application/x-www-form-urlencoded");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/x-www-form-urlencoded");
        (await Body(response)).Should().MatchRegex(
            "^job_id=(?<id>[0-9a-f]{32})&job_size=1&job_uuid=\\k<id>&log_uuid=\\k<id>$");
    }

    [Fact]
    public async Task A_JSON_send_that_accepts_anything_is_answered_in_JSON()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(Probe, accept: "*/*");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
    }

    [Fact]
    public async Task A_refusal_is_answered_as_html_whatever_accept_names()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""{"text":"Hej"}""", accept: "application/xml");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("key: to is missing or empty");
    }

    [Fact]
    public async Task A_held_back_send_is_answered_as_any_send()
    {
        await using var emulator = new EmulatorFactory();
        using var first = await emulator.Send(Probe);
        using var firstAnswer = JsonDocument.Parse(await Body(first));

        using var second = await emulator.Send(Probe);

        second.StatusCode.Should().Be(HttpStatusCode.OK);
        using var answer = JsonDocument.Parse(await Body(second));
        var root = answer.RootElement;
        root.EnumerateObject()
            .Select(property => property.Name)
            .Should().Equal("job_id", "job_uuid", "log_uuid", "job_size");
        var jobId = root.GetProperty("job_id").GetString();
        jobId.Should().MatchRegex(Uuid1).And.NotBe(firstAnswer.RootElement.GetProperty("job_id").GetString());
        root.GetProperty("job_uuid").GetString().Should().Be(jobId);
        root.GetProperty("log_uuid").GetString().Should().Be(jobId);
        root.GetProperty("job_size").GetInt32().Should().Be(1);
        Store(emulator).List(MessageState.Blocked).Should().ContainSingle();
    }

    [Fact]
    public async Task An_answer_to_several_recipients_has_no_log_uuid()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""{"to":["sms:+46701740605","sms:+46701740606"],"text":"Hej"}""");

        (await Answer(response)).Should().Be("""{"job_id":"<id>","job_uuid":"<id>","job_size":2}""");
    }

    [Fact]
    public async Task A_list_of_send_objects_is_answered_as_one_job_as_k8_answers_it()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            """[{"to": "sms:+46701740691", "text": "Probe V33i: the first of a list."}, {"to": "sms:+46701740692", "text": "Probe V33i: the second of a list."}]""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        (await Answer(response)).Should().Be("""{"job_id":"<id>","job_uuid":"<id>","job_size":2}""");
        var messages = Store(emulator).List(MessageState.Sent);
        messages
            .Select(message => message.Text)
            .Should().BeEquivalentTo(["Probe V33i: the first of a list.", "Probe V33i: the second of a list."]);
        messages.Should().AllSatisfy(message => message.Id.Should().NotBe(message.JobId));
    }

    [Fact]
    public async Task An_answer_to_a_list_lists_what_every_send_object_could_not_use_in_the_lists_order()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            """[{"to":"sms:+4670174062X","text":"The first","report_to":"not an address"},{"to":["sms:+46701740605","sms:+4670174063X"],"text":"The second","report_to":"no address either"}]""");

        (await Answer(response)).Should().Be(
            """{"job_id":"<id>","job_uuid":"<id>","invalid_report_to":[{"address":"not an address","error":"Unknown Address Type"},{"address":"no address either","error":"Unknown Address Type"}],"invalid_recipients":[{"address":"sms:+4670174062X","error":"Number Not Numeric"},{"address":"sms:+4670174063X","error":"Number Not Numeric"}],"job_size":3}""");
    }

    [Fact]
    public async Task A_list_with_a_send_object_k8_refuses_is_refused_and_nothing_in_it_is_caught()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""[{"to":"sms:+46701740605","text":"Hej"},{"text":"Hej"}]""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=utf-8");
        (await Body(response)).Should().Be("key: to is missing or empty");
        Store(emulator).List().Should().BeEmpty();
    }

    [Fact]
    public async Task A_send_object_that_repeats_another_of_its_list_is_held_back()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            """[{"to":"sms:+46701740605","text":"Hej"},{"to":"sms:+46701740605","text":"Hej"}]""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var sent = Store(emulator).List(MessageState.Sent).Should().ContainSingle().Subject;
        Store(emulator).List(MessageState.Blocked)
            .Should().ContainSingle().Which.DuplicateOf.Should().Be(sent.Id);
    }

    [Fact]
    public async Task An_answer_lists_a_report_address_k8_cannot_use_before_the_log_uuid()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            """{"to":"sms:+46701740605","text":"Hej","report_to":"not an address"}""");

        (await Answer(response)).Should().Be(
            """{"job_id":"<id>","job_uuid":"<id>","invalid_report_to":[{"address":"not an address","error":"Unknown Address Type"}],"log_uuid":"<id>","job_size":1}""");
        Store(emulator).List(MessageState.Sent).Should().ContainSingle();
    }

    [Fact]
    public async Task An_answer_lists_a_reply_address_k8_cannot_use_before_the_log_uuid()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            """{"to":"sms:+46701740605","text":"Hej","reply_to":"not an address"}""");

        (await Answer(response)).Should().Be(
            """{"job_id":"<id>","job_uuid":"<id>","invalid_reply_to":[{"address":"not an address","error":"Unknown Address Type"}],"log_uuid":"<id>","job_size":1}""");
        Store(emulator).List(MessageState.Sent).Should().ContainSingle();
    }

    [Fact]
    public async Task An_answer_writes_a_letter_outside_ASCII_as_it_is_and_escapes_an_emoji_and_a_no_break_space()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(
            """{"to":"sms:+46701740605","text":"Hej","report_to":"ingen adress här\u00a0😀"}""");

        (await Answer(response)).Should().Be(
            """{"job_id":"<id>","job_uuid":"<id>","invalid_report_to":[{"address":"ingen adress här\u00A0\uD83D\uDE00","error":"Unknown Address Type"}],"log_uuid":"<id>","job_size":1}""");
    }

    [Fact]
    public async Task A_not_numeric_number_is_listed_in_the_answer()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""{"to":"sms:+4670174062X","text":"Hej"}""");

        (await Answer(response)).Should().Be(
            """{"job_id":"<id>","job_uuid":"<id>","log_uuid":"<id>","invalid_recipients":[{"address":"sms:+4670174062X","error":"Number Not Numeric"}],"job_size":1}""");
        Store(emulator).List(MessageState.Blocked).Should().ContainSingle();
    }

    [Theory]
    [InlineData("sms:+", "Not a Number")]
    [InlineData("sms:", "Missing Address")]
    public async Task A_plus_alone_and_an_empty_number_are_listed_in_the_answer_with_their_errors(
        string address,
        string error)
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send(JsonSerializer.Serialize(new { to = address, text = "Hej" }));

        (await Answer(response)).Should().Be(
            $$"""{"job_id":"<id>","job_uuid":"<id>","log_uuid":"<id>","invalid_recipients":[{"address":"{{address}}","error":"{{error}}"}],"job_size":1}""");
        Store(emulator).List(MessageState.Blocked).Should().ContainSingle();
    }

    [Fact]
    public async Task A_local_number_is_sent_to_its_Swedish_number()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""{"to":"sms:0701740605","text":"Hej"}""");

        (await Answer(response)).Should().Be("""{"job_id":"<id>","job_uuid":"<id>","log_uuid":"<id>","job_size":1}""");
        Store(emulator).List(MessageState.Sent)
            .Should().ContainSingle().Which.To.Address.Should().Be("+46701740605");
    }

    [Fact]
    public async Task A_valid_and_a_not_numeric_number_send_one_and_block_the_other()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""{"to":["sms:+46701740605","sms:+4670174062X"],"text":"Hej"}""");

        (await Answer(response)).Should().Be(
            """{"job_id":"<id>","job_uuid":"<id>","invalid_recipients":[{"address":"sms:+4670174062X","error":"Number Not Numeric"}],"job_size":2}""");
        Store(emulator).List(MessageState.Sent)
            .Should().ContainSingle().Which.To.Address.Should().Be("+46701740605");
        Store(emulator).List(MessageState.Blocked)
            .Should().ContainSingle().Which.To.Address.Should().Be("+4670174062X");
    }

    [Fact]
    public async Task An_unset_DateTime_as_scheduled_time_is_sent_at_once()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""{"to":"sms:+46701740605","text":"Hej","scheduled_send_time":"0001-01-01T00:00:00"}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Store(emulator).List(MessageState.Sent).Should().ContainSingle();
    }

    [Fact]
    public async Task A_send_to_two_numbers_stores_two_messages()
    {
        await using var emulator = new EmulatorFactory();

        using var response = await emulator.Send("""{"to":["sms:+46701740605","sms:+46701740606"],"text":"Hej"}""");

        using var answer = JsonDocument.Parse(await Body(response));
        answer.RootElement.GetProperty("job_size").GetInt32().Should().Be(2);
        Store(emulator).List().Should().HaveCount(2);
    }

    [Fact]
    public async Task A_send_to_more_recipients_than_the_retention_limit_answers_for_all_and_keeps_the_newest()
    {
        await using var emulator = new EmulatorFactory();
        emulator.Settings["Emulator:RetentionLimit"] = "3";

        using var response = await emulator.Send(
            """{"to":["sms:+46701740601","sms:+46701740602","sms:+46701740603","sms:+46701740604","sms:+46701740605"],"text":"Hej"}""");

        using var answer = JsonDocument.Parse(await Body(response));
        answer.RootElement.GetProperty("job_size").GetInt32().Should().Be(5);
        Store(emulator).List()
            .Select(message => message.To.Address)
            .Should().BeEquivalentTo(["+46701740603", "+46701740604", "+46701740605"]);
    }

    [Fact]
    public async Task Parallel_sends_each_store_a_message_of_their_own()
    {
        await using var emulator = new EmulatorFactory();

        var responses = await Task.WhenAll(Enumerable
            .Range(0, 50)
            .Select(index => emulator.Send($$"""{"to":"sms:+46701740605","text":"Probe {{index}}"}""")));

        responses.Should().AllSatisfy(response => response.StatusCode.Should().Be(HttpStatusCode.OK));
        Store(emulator).List()
            .Select(message => message.Id)
            .Should().HaveCount(50).And.OnlyHaveUniqueItems();

        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task Of_identical_sends_made_at_once_only_one_goes_out()
    {
        await using var emulator = new EmulatorFactory();

        var responses = await Task.WhenAll(Enumerable
            .Range(0, 50)
            .Select(_ => emulator.Send(Probe)));

        responses.Should().AllSatisfy(response => response.StatusCode.Should().Be(HttpStatusCode.OK));
        var sent = Store(emulator).List(MessageState.Sent).Should().ContainSingle().Subject;
        var held = Store(emulator).List(MessageState.Blocked);
        held.Should().HaveCount(49);
        held.Should().AllSatisfy(message => message.DuplicateOf.Should().Be(sent.Id));

        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    private static async Task<HttpResponseMessage> SendWithAuthorization(EmulatorFactory emulator, string scheme, string parameter)
    {
        using var client = emulator.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/send/v1", UriKind.Relative))
        {
            Content = new StringContent(Probe, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(scheme, parameter);

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<HttpResponseMessage> Request(EmulatorFactory emulator, HttpMethod method, string path, string? user = "tester")
    {
        using var client = emulator.CreateClient();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative))
        {
            Content = method == HttpMethod.Get ? null : new StringContent(Probe, Encoding.UTF8, "application/json"),
        };

        if (user is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:secret")));
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static MessageStore Store(EmulatorFactory emulator) => emulator.Services.GetRequiredService<MessageStore>();

    private static Task<string> Body(HttpResponseMessage response) =>
        response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

    /// <summary>
    /// The answer as written, with the job's id, which K8 gives for each of its ids, as <c>&lt;id&gt;</c>.
    /// </summary>
    private static async Task<string> Answer(HttpResponseMessage response)
    {
        var body = await Body(response);
        using var answer = JsonDocument.Parse(body);
        var jobId = answer.RootElement.GetProperty("job_id").GetString()!;

        return body.Replace(jobId, "<id>", StringComparison.Ordinal);
    }

    private static string Header(HttpResponseMessage response, string name) => response.Headers.GetValues(name).Single();

    /// <summary>
    /// A send <paramref name="depth"/> levels deep, the send object being the first: its <c>echo</c> is
    /// <see cref="DeepEcho"/>.
    /// </summary>
    internal static string DeepJson(int depth, string text) =>
        $$"""{"to":"sms:+46701740605","text":"{{text}}","echo":{{DeepEcho(depth)}}}""";

    /// <summary>
    /// The same send in XML, whose <c>echo</c> is read as <see cref="DeepEcho"/>: an element holding elements is an
    /// object, and the innermost <c>a</c> holds <c>x</c>.
    /// </summary>
    internal static string DeepXml(int depth, string text) =>
        $"<root><to>sms:+46701740605</to><text>{text}</text><echo>" +
        string.Concat(Enumerable.Repeat("<a>", depth - 1)) + "x" + string.Concat(Enumerable.Repeat("</a>", depth - 1)) +
        "</echo></root>";

    /// <summary>
    /// Objects named <c>a</c>, each inside the one before, down to <c>"x"</c>: one level less than the send.
    /// </summary>
    internal static string DeepEcho(int depth) =>
        string.Concat(Enumerable.Repeat("""{"a":""", depth - 1)) + "\"x\"" + new string('}', depth - 1);
}
