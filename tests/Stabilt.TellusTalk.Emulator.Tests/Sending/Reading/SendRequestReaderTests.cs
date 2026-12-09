using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Requests;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Tests.Sending.Reading;

public sealed class SendRequestReaderTests
{
    [Theory]
    [InlineData("{\"to\": \"sms:+46701740692\", \"text\": \"Probe V33c: JSON without its closing brace.\"")]
    [InlineData("")]
    [InlineData(" ")]
    public void JSON_that_does_not_parse_and_an_empty_body_are_read_as_an_empty_object_as_k8_does(string body)
    {
        Read(body).Should().Be(new RefusedByTellusTalk("key: to is missing or empty"));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("false")]
    [InlineData("0")]
    [InlineData("\"\"")]
    [InlineData("[]")]
    public void A_body_that_is_false_by_Pythons_truth_test_is_read_as_an_empty_object(string body)
    {
        Read(body).Should().Be(new RefusedByTellusTalk("key: to is missing or empty"));
    }

    [Fact]
    public void A_list_that_is_not_of_objects_is_refused_with_k8s_validation_errors()
    {
        Read("""["sms:+46701740692", "Probe V33d: a JSON list."]""").Should().Be(new RefusedByValidation(
            """[{"type":"dict_type","loc":["dict[any,any]"],"msg":"Input should be a valid dictionary","input":["sms:+46701740692","Probe V33d: a JSON list."]},{"type":"dict_type","loc":["list[dict[any,any]]",0],"msg":"Input should be a valid dictionary","input":"sms:+46701740692"},{"type":"dict_type","loc":["list[dict[any,any]]",1],"msg":"Input should be a valid dictionary","input":"Probe V33d: a JSON list."}]"""));
    }

    [Fact]
    public void A_list_is_refused_with_an_error_for_each_item_that_is_not_an_object()
    {
        Read("""[{"to":"sms:+46701740605","text":"Hej"},5]""").Should().Be(new RefusedByValidation(
            """[{"type":"dict_type","loc":["dict[any,any]"],"msg":"Input should be a valid dictionary","input":[{"to":"sms:+46701740605","text":"Hej"},5]},{"type":"dict_type","loc":["list[dict[any,any]]",1],"msg":"Input should be a valid dictionary","input":5}]"""));
    }

    [Theory]
    [InlineData("\"Hej\"", "\"Hej\"")]
    [InlineData("5", "5")]
    [InlineData("true", "true")]
    public void A_body_that_is_neither_an_object_nor_a_list_is_refused_with_k8s_validation_errors(string body, string input)
    {
        Read(body).Should().Be(new RefusedByValidation(
            $$"""[{"type":"dict_type","loc":["dict[any,any]"],"msg":"Input should be a valid dictionary","input":{{input}}},{"type":"list_type","loc":["list[dict[any,any]]"],"msg":"Input should be a valid list","input":{{input}}}]"""));
    }

    [Fact]
    public void A_list_of_send_objects_is_read_as_a_request_for_each_in_the_lists_order()
    {
        var requests = AcceptedList("""[{"to": "sms:+46701740691", "text": "Probe V33i: the first of a list."}, {"to": "sms:+46701740692", "text": "Probe V33i: the second of a list."}]""");

        requests
            .Select(request => request.Recipients.Single().Address)
            .Should().Equal("+46701740691", "+46701740692");
        requests
            .Select(request => request.Text)
            .Should().Equal("Probe V33i: the first of a list.", "Probe V33i: the second of a list.");
    }

    [Fact]
    public void Each_request_of_a_list_is_warned_about_first_that_the_body_is_a_list()
    {
        var requests = AcceptedList("""[{"to":"sms:+46701740605","text":"Hej","colour":"red"},{"to":"sms:+46701740606","text":"Hej"}]""");

        requests[0].Warnings
            .Select(warning => warning.Code)
            .Should().Equal(WarningCodes.BodyIsAList, WarningCodes.UnknownField);
        requests[1].Warnings.Should().ContainSingle().Which.Should().Be(new Warning(
            WarningCodes.BodyIsAList,
            null,
            "The body is a list of send objects, which TellusTalk's specification does not define; TellusTalk takes the list as one job."));
    }

    [Fact]
    public void Each_request_of_a_list_keeps_its_own_fields()
    {
        var requests = AcceptedList("""[{"to":"sms:+46701740605","text":"Hej","subject":"Acme"},{"to":"sms:+46701740606","text":"Hej"}]""");

        requests[0].Fields.Keys.Should().Equal("to", "text", "subject");
        requests[1].Fields.Keys.Should().Equal("to", "text");
    }

    [Fact]
    public void A_list_of_one_send_object_is_read_as_a_list()
    {
        AcceptedList("""[{"to":"sms:+46701740605","text":"Hej"}]""").Should().ContainSingle();
    }

    [Theory]
    [InlineData("""[{"to":"sms:+46701740605","text":"Hej"},{"text":"Hej"}]""", "key: to is missing or empty")]
    [InlineData("""[{"to":"sms:+46701740605"},{"text":"Hej"}]""", "key: text is missing or empty")]
    public void The_first_send_object_k8_refuses_refuses_the_list(string json, string text)
    {
        Read(json).Should().Be(new RefusedByTellusTalk(text));
    }

    [Fact]
    public void A_send_object_the_emulator_cannot_record_refuses_the_list()
    {
        Read("""[{"to":"sms:+46701740605","text":"Hej"},{"to":"log:+46701740606","text":"Hej"}]""").Should().Be(new Refused(
            "TellusTalk Emulator: the emulator does not handle log: recipients, which TellusTalk answers with a log_href the emulator cannot give. TellusTalk itself accepts them."));
    }

    [Fact]
    public void A_send_object_k8_fails_on_fails_the_list()
    {
        Read("""[{"to":"sms:+46701740605","text":"Hej"},{"to":"sms:+46701740606","text":"Hej","attachments":null}]""")
            .Should().Be(new FailedInTellusTalk("'NoneType' object is not iterable"));
    }

    [Fact]
    public void A_body_k8_does_not_parse_is_refused_with_its_validation_errors_for_its_bytes()
    {
        SendRequestReader.ReadUnparsed(71).Should().Be(new RefusedByValidation(
            """[{"type":"dict_type","loc":["dict[any,any]"],"msg":"Input should be a valid dictionary","input":"<Excluded bytes:len=71>"},{"type":"list_type","loc":["list[dict[any,any]]"],"msg":"Input should be a valid list","input":"<Excluded bytes:len=71>"}]"""));
    }

    [Fact]
    public void An_empty_body_k8_does_not_parse_is_read_as_an_empty_object()
    {
        SendRequestReader.ReadUnparsed(0).Should().Be(new RefusedByTellusTalk("key: to is missing or empty"));
    }

    [Theory]
    [InlineData("""{"text":"Hej"}""")]
    [InlineData("""{"to":null,"text":"Hej"}""")]
    [InlineData("""{"to":"","text":"Hej"}""")]
    [InlineData("""{"to":[],"text":"Hej"}""")]
    [InlineData("""{"to":0,"text":"Hej"}""")]
    public void A_to_that_is_missing_or_empty_is_refused_as_k8_does(string json)
    {
        Read(json).Should().Be(new RefusedByTellusTalk("key: to is missing or empty"));
    }

    [Theory]
    [InlineData("""{"to":46701740619,"text":"Hej"}""", "int")]
    [InlineData("""{"to":4.5,"text":"Hej"}""", "float")]
    [InlineData("""{"to":true,"text":"Hej"}""", "bool")]
    public void A_to_of_another_type_is_refused_as_k8_does(string json, string type)
    {
        Read(json).Should().Be(new RefusedByTellusTalk($"key: to is of type <class '{type}'> expected (str,dict,list)"));
    }

    [Theory]
    [InlineData("""{"to":"sms:+46701740605"}""")]
    [InlineData("""{"to":"sms:+46701740605","text":null}""")]
    [InlineData("""{"to":"sms:+46701740605","text":""}""")]
    public void A_text_that_is_missing_or_empty_is_refused_as_k8_does(string json)
    {
        Read(json).Should().Be(new RefusedByTellusTalk("key: text is missing or empty"));
    }

    [Theory]
    [InlineData("""{"to":"sms:+46701740605","text":123}""", "int")]
    [InlineData("""{"to":"sms:+46701740605","text":true}""", "bool")]
    [InlineData("""{"to":"sms:+46701740605","text":["Hej"]}""", "list")]
    public void A_text_of_another_type_is_refused_as_k8_does(string json, string type)
    {
        Read(json).Should().Be(new RefusedByTellusTalk($"key: text is of type {type} expected (str)"));
    }

    [Fact]
    public void A_missing_to_is_refused_before_a_missing_text()
    {
        Read("{}").Should().Be(new RefusedByTellusTalk("key: to is missing or empty"));
    }

    [Fact]
    public void K8s_refusal_of_to_comes_before_the_sender_refusals()
    {
        Read("""{"subject":null,"text":"Hej"}""").Should().Be(new RefusedByTellusTalk("key: to is missing or empty"));
    }

    [Theory]
    [InlineData("null", "'NoneType' object is not iterable")]
    [InlineData("12", "'int' object is not iterable")]
    [InlineData("true", "'bool' object is not iterable")]
    [InlineData("\"file\"", "'str' object has no attribute 'pop'")]
    [InlineData("[\"file\"]", "'str' object has no attribute 'pop'")]
    [InlineData("[{\"name\":\"a.txt\"},3]", "'int' object has no attribute 'pop'")]
    [InlineData("[[]]", "pop expected at most 1 argument, got 2")]
    [InlineData("[{\"name\":\"a.txt\"},[1]]", "pop expected at most 1 argument, got 2")]
    [InlineData("[3,[]]", "'int' object has no attribute 'pop'")]
    [InlineData("{\"name\":\"a.txt\"}", "'str' object has no attribute 'pop'")]
    public void Attachments_k8_cannot_take_fail_as_k8_does(string attachments, string text)
    {
        Read($$"""{"to":"sms:+46701740605","text":"Hej","attachments":{{attachments}}}""")
            .Should().Be(new FailedInTellusTalk(text));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("\"\"")]
    [InlineData("[{\"name\":\"a.txt\"}]")]
    public void Attachments_k8_takes_are_accepted(string attachments)
    {
        Read($$"""{"to":"sms:+46701740605","text":"Hej","attachments":{{attachments}}}""")
            .Should().BeOfType<Accepted>();
    }

    [Fact]
    public void Attachments_fail_before_k8s_refusals_of_the_other_fields()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","attachments":null,"sms_header":null}""")
            .Should().Be(new FailedInTellusTalk("'NoneType' object is not iterable"));
    }

    [Theory]
    [InlineData("reply_to", "null", "NoneType")]
    [InlineData("reply_to", "123", "int")]
    [InlineData("reply_to", "false", "bool")]
    [InlineData("report_to", "null", "NoneType")]
    [InlineData("report_to", "123", "int")]
    [InlineData("report_to", "1.5", "float")]
    public void An_address_list_of_another_type_is_refused_as_k8_does(string field, string value, string type)
    {
        Read($$"""{"to":"sms:+46701740605","text":"Hej","{{field}}":{{value}}}""")
            .Should().Be(new RefusedByTellusTalk($"400 Bad Request: {field} is of type <class '{type}'>. Expected (list,dict,str)"));
    }

    [Theory]
    [InlineData("sms_validity_time")]
    [InlineData("sms_max_parts")]
    public void A_null_count_is_refused_as_k8_does(string field)
    {
        Read($$"""{"to":"sms:+46701740605","text":"Hej","{{field}}":null}""")
            .Should().Be(new RefusedByTellusTalk($"Invalid {field} not an int: None"));
    }

    [Theory]
    [InlineData("sms_max_parts", "\"abc\"", "abc")]
    [InlineData("sms_validity_time", "\"1.0\"", "1.0")]
    [InlineData("sms_max_parts", "[1]", "[1]")]
    [InlineData("sms_validity_time", "\"abc\"", "abc")]
    public void A_count_k8_was_seen_to_refuse_is_refused_with_its_text(string field, string value, string shown)
    {
        Read($$"""{"to":"sms:+46701740605","text":"Hej","{{field}}":{{value}}}""")
            .Should().Be(new RefusedByTellusTalk($"Invalid {field} not an int: {shown}"));
    }

    [Theory]
    [InlineData("sms_max_parts", "\"2\"")]
    [InlineData("sms_validity_time", "\"60\"")]
    public void A_count_written_as_a_string_is_accepted_with_a_warning(string field, string value)
    {
        var request = Accepted($$"""{"to":"sms:+46701740605","text":"Hej","{{field}}":{{value}}}""");

        request.Warnings.Should().ContainSingle().Which.Should().Match<Warning>(warning =>
            warning.Code == WarningCodes.WrongJsonType && warning.Field == field);
    }

    [Theory]
    [InlineData("null", "None")]
    [InlineData("123", "123")]
    [InlineData("true", "True")]
    public void A_header_that_is_no_string_is_refused_as_k8_does(string value, string shown)
    {
        Read($$"""{"to":"sms:+46701740605","text":"Hej","sms_header":{{value}}}""")
            .Should().Be(new RefusedByTellusTalk($"Invalid sms_header not a string: {shown}"));
    }

    [Fact]
    public void Reply_to_is_refused_before_report_to()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","report_to":123,"reply_to":123}""")
            .Should().Be(new RefusedByTellusTalk("400 Bad Request: reply_to is of type <class 'int'>. Expected (list,dict,str)"));
    }

    [Fact]
    public void The_validity_time_is_refused_before_the_max_parts()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","sms_max_parts":null,"sms_validity_time":null}""")
            .Should().Be(new RefusedByTellusTalk("Invalid sms_validity_time not an int: None"));
    }

    [Fact]
    public void A_billing_id_is_refused_before_the_sender_fields()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","sms_originator_text":null,"billing_id":"a b"}""")
            .Should().Be(new RefusedByTellusTalk("Invalid billing_id a b"));
    }

    [Fact]
    public void The_sender_fields_are_refused_before_the_max_parts()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","sms_max_parts":"abc","sms_originator_text":null}""")
            .Should().Be(new RefusedByTellusTalk("Invalid sms_originator_text not a string: None"));
    }

    [Fact]
    public void The_validity_time_is_refused_before_report_to()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","report_to":null,"sms_validity_time":"abc"}""")
            .Should().Be(new RefusedByTellusTalk("Invalid sms_validity_time not an int: abc"));
    }

    [Fact]
    public void The_max_parts_are_refused_before_the_header()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","sms_header":123,"sms_max_parts":null}""")
            .Should().Be(new RefusedByTellusTalk("Invalid sms_max_parts not an int: None"));
    }

    [Fact]
    public void Report_to_is_refused_before_the_header()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","sms_header":123,"report_to":123}""")
            .Should().Be(new RefusedByTellusTalk("400 Bad Request: report_to is of type <class 'int'>. Expected (list,dict,str)"));
    }

    [Theory]
    [InlineData("""{"sms_character_set":1}""", "Invalid sms_character_set not a string: 1")]
    [InlineData("""{"sms_format":1}""", "Invalid sms_character_set not a string: 1")]
    [InlineData("""{"sms_character_set":"latin1"}""", "Invalid sms_character_set: latin1; must be one of frozenset({'optimize', 'unicode', 'binary', 'gsm'})")]
    [InlineData("""{"sms_character_set":null,"sms_format":"latin1"}""", "Invalid sms_character_set: latin1; must be one of frozenset({'optimize', 'unicode', 'binary', 'gsm'})")]
    [InlineData("""{"sms_character_set":"binary"}""", "400 Bad Request: Binary sms_format missing sms_udh")]
    [InlineData("""{"sms_character_set":"binary","sms_udh":""}""", "400 Bad Request: Binary sms_format missing sms_udh")]
    [InlineData("""{"billing_id":"billing id-1"}""", "Invalid billing_id billing id-1")]
    [InlineData("""{"billing_id":"abc_123"}""", "Invalid billing_id abc_123")]
    [InlineData("""{"billing_id":"abc.123"}""", "Invalid billing_id abc.123")]
    public void Character_sets_binary_headers_and_billing_ids_k8_refuses_are_refused_with_its_text(string fields, string text)
    {
        Read($$"""{"to":"sms:+46701740605","text":"48656C6C6F",{{fields[1..]}}""")
            .Should().Be(new RefusedByTellusTalk(text));
    }

    [Fact]
    public void The_character_set_decides_over_an_invalid_sms_format()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_character_set":"gsm","sms_format":"latin1"}""");

        request.CharacterSet.Should().Be("gsm");
    }

    [Fact]
    public void An_empty_character_set_is_accepted_as_none_given()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_character_set":""}""");

        request.CharacterSet.Should().BeNull();
    }

    [Fact]
    public void An_empty_character_set_leaves_the_deprecated_sms_format_to_decide()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","sms_character_set":"","sms_format":"latin1"}""")
            .Should().Be(new RefusedByTellusTalk("Invalid sms_character_set: latin1; must be one of frozenset({'optimize', 'unicode', 'binary', 'gsm'})"));
    }

    [Fact]
    public void An_empty_billing_id_is_accepted()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","billing_id":""}""").Should().BeOfType<Accepted>();
    }

    [Theory]
    [InlineData("abc123")]
    [InlineData("åbc123")]
    [InlineData("Ж1")]
    public void A_billing_id_of_letters_and_digits_in_any_script_is_accepted(string id)
    {
        Read($$"""{"to":"sms:+46701740605","text":"Hej","billing_id":"{{id}}"}""").Should().BeOfType<Accepted>();
    }

    [Fact]
    public void The_character_set_is_refused_before_the_header()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","sms_header":123,"sms_character_set":1}""")
            .Should().Be(new RefusedByTellusTalk("Invalid sms_character_set not a string: 1"));
    }

    [Theory]
    [InlineData("""{"to":"sms:+46701740615","text":"Probe R-T0: every other field null.","html":null,"echo":null,"scheduled_send_time":null,"billing_id":null,"report_to":null,"reply_to":null,"sms_max_parts":null,"sms_header":null,"sms_flash":null,"sms_validity_time":null,"sms_single_thread":null,"sms_format":null,"sms_character_set":null,"sms_udh":null,"attachments":null}""", "'NoneType' object is not iterable")]
    [InlineData("""{"to":"sms:+46701740618","text":"Probe R-T3: every other field of another type.","html":123,"scheduled_send_time":1763400000,"billing_id":123,"report_to":123,"reply_to":123,"sms_max_parts":"2","sms_header":123,"sms_flash":1,"sms_validity_time":"60","sms_single_thread":"true","sms_format":1,"sms_character_set":1,"sms_udh":123,"attachments":"file"}""", "'str' object has no attribute 'pop'")]
    public void A_request_breaking_several_rules_fails_on_attachments_as_k8_did(string json, string text)
    {
        Read(json).Should().Be(new FailedInTellusTalk(text));
    }

    [Theory]
    [InlineData("""{"to":"sms:+46701740639","text":"Probe R-T0a: every other field null but the lists.","html":null,"echo":null,"scheduled_send_time":null,"billing_id":null,"sms_max_parts":null,"sms_header":null,"sms_flash":null,"sms_validity_time":null,"sms_single_thread":null,"sms_format":null,"sms_character_set":null,"sms_udh":null}""", "Invalid sms_validity_time not an int: None")]
    [InlineData("""{"to":"sms:+46701740643","text":"Probe R-T0e: every other field null but the lists and the validity time.","html":null,"echo":null,"scheduled_send_time":null,"billing_id":null,"sms_max_parts":null,"sms_header":null,"sms_flash":null,"sms_single_thread":null,"sms_format":null,"sms_character_set":null,"sms_udh":null}""", "Invalid sms_max_parts not an int: None")]
    [InlineData("""{"to":"sms:+46701740644","text":"Probe R-T0f: every other field null but the lists, the validity time and the max parts.","html":null,"echo":null,"scheduled_send_time":null,"billing_id":null,"sms_header":null,"sms_flash":null,"sms_single_thread":null,"sms_format":null,"sms_character_set":null,"sms_udh":null}""", "Invalid sms_header not a string: None")]
    [InlineData("""{"to":"sms:+46701740646","text":"Probe R-T3a: every other field of another type but attachments.","html":123,"scheduled_send_time":1763400000,"billing_id":123,"report_to":123,"reply_to":123,"sms_max_parts":"2","sms_header":123,"sms_flash":1,"sms_validity_time":"60","sms_single_thread":"true","sms_format":1,"sms_character_set":1,"sms_udh":123}""", "400 Bad Request: reply_to is of type <class 'int'>. Expected (list,dict,str)")]
    [InlineData("""{"to":"sms:+46701740648","text":"Probe R-T3c: other types, without attachments and reply_to.","html":123,"scheduled_send_time":1763400000,"billing_id":123,"report_to":123,"sms_max_parts":"2","sms_header":123,"sms_flash":1,"sms_validity_time":"60","sms_single_thread":"true","sms_format":1,"sms_character_set":1,"sms_udh":123}""", "400 Bad Request: report_to is of type <class 'int'>. Expected (list,dict,str)")]
    [InlineData("""{"to":"sms:+46701740649","text":"Probe R-T3d: other types, without the lists.","html":123,"scheduled_send_time":1763400000,"billing_id":123,"sms_max_parts":"2","sms_header":123,"sms_flash":1,"sms_validity_time":"60","sms_single_thread":"true","sms_format":1,"sms_character_set":1,"sms_udh":123}""", "Invalid sms_character_set not a string: 1")]
    [InlineData("""{"to":"sms:+46701740650","text":"Probe R-T3e: other types, without the lists and the character set.","html":123,"scheduled_send_time":1763400000,"billing_id":123,"sms_max_parts":"2","sms_header":123,"sms_flash":1,"sms_validity_time":"60","sms_single_thread":"true","sms_format":1,"sms_udh":123}""", "Invalid sms_character_set not a string: 1")]
    [InlineData("""{"to":"sms:+46701740651","text":"Probe R-T3f: other types, without the lists and the character sets.","html":123,"scheduled_send_time":1763400000,"billing_id":123,"sms_max_parts":"2","sms_header":123,"sms_flash":1,"sms_validity_time":"60","sms_single_thread":"true","sms_udh":123}""", "Invalid sms_header not a string: 123")]
    public void A_request_breaking_several_rules_meets_the_refusal_k8_gave_it(string json, string text)
    {
        Read(json).Should().Be(new RefusedByTellusTalk(text));
    }

    [Theory]
    [InlineData("""{"to":"sms:+46701740645","text":"Probe R-T0g: the remaining fields null.","html":null,"echo":null,"scheduled_send_time":null,"billing_id":null,"sms_flash":null,"sms_single_thread":null,"sms_format":null,"sms_character_set":null,"sms_udh":null}""")]
    [InlineData("""{"to":"sms:+46701740652","text":"Probe R-T3g: other types, without the lists, the character sets and the header.","html":123,"scheduled_send_time":1763400000,"billing_id":123,"sms_max_parts":"2","sms_flash":1,"sms_validity_time":"60","sms_single_thread":"true","sms_udh":123}""")]
    public void Fields_k8_took_as_null_or_of_another_type_are_accepted(string json)
    {
        Read(json).Should().BeOfType<Accepted>();
    }

    [Fact]
    public void To_as_a_string_gives_one_recipient()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej"}""");

        request.Recipients.Should().Equal(new Recipient(MessageChannel.Sms, "+46701740605", "sms:+46701740605"));
    }

    [Fact]
    public void To_as_a_list_gives_one_recipient_per_address()
    {
        var request = Accepted("""{"to":["sms:+46701740605","sms:+46701740606"],"text":"Hej"}""");

        request.Recipients.Should().Equal(
            new Recipient(MessageChannel.Sms, "+46701740605", "sms:+46701740605"),
            new Recipient(MessageChannel.Sms, "+46701740606", "sms:+46701740606"));
    }

    [Theory]
    [InlineData("sms:+46701740605", nameof(MessageChannel.Sms), "+46701740605")]
    [InlineData("email:test.user@example.se", nameof(MessageChannel.Email), "test.user@example.se")]
    [InlineData("fax:+46701740606", nameof(MessageChannel.Fax), "+46701740606")]
    [InlineData("mms:+46701740606", nameof(MessageChannel.Mms), "+46701740606")]
    [InlineData("voice:+46701740606", nameof(MessageChannel.Voice), "+46701740606")]
    [InlineData("group:box.abc123", nameof(MessageChannel.Group), "box.abc123")]
    public void Each_prefix_gives_its_channel_and_the_address_after_it(string address, string channel, string read)
    {
        var request = Accepted(JsonSerializer.Serialize(new { to = address, text = "Hej" }));

        request.Recipients.Should().Equal(new Recipient(Enum.Parse<MessageChannel>(channel), read, address));
        request.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void A_request_with_recipients_on_other_channels_only_is_accepted()
    {
        var request = Accepted("""{"to":["email:test.user@example.se","fax:+46701740606"],"text":"Hej"}""");

        request.Recipients
            .Select(recipient => recipient.Channel)
            .Should().Equal(MessageChannel.Email, MessageChannel.Fax);
    }

    [Theory]
    [InlineData("fax:+46 70 174 06 06")]
    [InlineData("mms:+46 70 174 06 06")]
    [InlineData("voice:+46 70 174 06 06")]
    public void Spaces_in_a_fax_mms_or_voice_number_are_removed_with_a_warning(string address)
    {
        var request = Accepted(JsonSerializer.Serialize(new { to = address, text = "Hej" }));

        request.Recipients.Single().Address.Should().Be("+46701740606");
        var warning = request.Warnings.Should().ContainSingle().Subject;
        warning.Code.Should().Be(WarningCodes.SpacesRemoved);
        warning.Field.Should().Be("to");
        warning.Text.Should().NotContain("TellusTalk removes");
    }

    [Fact]
    public void A_fax_mms_or_voice_number_of_other_characters_than_digits_is_kept_with_a_warning()
    {
        var request = Accepted("""{"to":"voice:+4670abc","text":"Hej"}""");

        request.Recipients.Single().Address.Should().Be("+4670abc");
        request.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.NotDigits);
    }

    [Theory]
    [InlineData("email:test.user")]
    [InlineData("email:@example.se")]
    [InlineData("email:test.user@")]
    public void An_e_mail_address_without_a_name_at_and_domain_is_kept_with_a_warning(string address)
    {
        var request = Accepted(JsonSerializer.Serialize(new { to = address, text = "Hej" }));

        request.Recipients.Should().Equal(new Recipient(MessageChannel.Email, address["email:".Length..], address));
        request.Warnings.Should().ContainSingle().Which.Should().Match<Warning>(warning =>
            warning.Code == WarningCodes.EmailInvalid && warning.Field == "to");
    }

    [Fact]
    public void A_bare_e_mail_address_is_read_as_an_sms_number_with_warnings()
    {
        var request = Accepted("""{"to":"test.user@example.se","text":"Hej"}""");

        request.Recipients.Should().Equal(new Recipient(MessageChannel.Sms, "test.user@example.se", "test.user@example.se"));
        request.Warnings
            .Select(warning => warning.Code)
            .Should().Equal(WarningCodes.MissingPrefix, WarningCodes.NotDigits);
    }

    [Fact]
    public void The_sender_and_encoding_rules_are_kept_apart_from_the_requests_warnings()
    {
        var request = Accepted("""{"to":"email:test.user@example.se","subject":"Your order has shipped","text":"Hej","sms_format":"unicode","scheduled_send_time":"tomorrow"}""");

        request.Warnings
            .Select(warning => warning.Code)
            .Should().Equal(WarningCodes.ScheduledTimeInvalid);
        request.SmsWarnings
            .Select(warning => warning.Code)
            .Should().Equal(WarningCodes.SubjectTooLong, WarningCodes.FormatDeprecated);
    }

    [Theory]
    [InlineData("""{"to":"log:job1.sign","text":"Hej"}""")]
    [InlineData("""{"to":["sms:+46701740605","log:job1.sign"],"text":"Hej"}""")]
    public void A_log_recipient_is_refused_as_the_emulators_limit(string json)
    {
        Read(json).Should().Be(new Refused("TellusTalk Emulator: the emulator does not handle log: recipients, which TellusTalk answers with a log_href the emulator cannot give. TellusTalk itself accepts them."));
    }

    [Fact]
    public void Recipient_objects_are_refused_as_the_emulators_limit()
    {
        Read("""{"to":[{"address":"sms:+46701740605","login_options":{"method":"bankid"}}],"text":"Hej"}""")
            .Should().Be(new Refused("TellusTalk Emulator: the emulator handles plain recipients only, not recipient objects. TellusTalk itself accepts them."));
    }

    [Fact]
    public void A_to_that_is_one_recipient_object_is_refused_as_the_emulators_limit()
    {
        Read("""{"to":{"address":"sms:+46701740605"},"text":"Hej"}""")
            .Should().Be(new Refused("TellusTalk Emulator: the emulator handles plain recipients only, not recipient objects. TellusTalk itself accepts them."));
    }

    [Fact]
    public void A_to_list_holding_something_other_than_an_address_is_refused_as_the_emulators_limit()
    {
        Read("""{"to":["sms:+46701740605",46701740606],"text":"Hej"}""")
            .Should().Be(new Refused("TellusTalk Emulator: 'to' must be an address or a list of addresses."));
    }

    [Fact]
    public void Spaces_in_a_number_are_removed_with_a_warning()
    {
        var request = Accepted("""{"to":"sms:+46 70 174 06 05","text":"Hej"}""");

        request.Recipients.Should().Equal(new Recipient(MessageChannel.Sms, "+46701740605", "sms:+46 70 174 06 05"));
        request.Warnings.Should().ContainSingle().Which.Should().Match<Warning>(warning => warning.Code == WarningCodes.SpacesRemoved && warning.Field == "to");
    }

    [Fact]
    public void Hyphens_in_a_number_are_removed_with_a_warning()
    {
        var request = Accepted("""{"to":"sms:+46-70-174-06-21","text":"Hej"}""");

        request.Recipients.Should().Equal(new Recipient(MessageChannel.Sms, "+46701740621", "sms:+46-70-174-06-21"));
        request.Warnings.Should().Equal(new Warning(
            WarningCodes.HyphensRemoved,
            "to",
            "'sms:+46-70-174-06-21' contains hyphens; TellusTalk removes them, and so does the emulator."));
    }

    [Theory]
    [InlineData("fax:+46-70-174-06-21")]
    [InlineData("mms:+46-70-174-06-21")]
    [InlineData("voice:+46-70-174-06-21")]
    public void Hyphens_in_a_fax_mms_or_voice_number_are_removed_with_a_warning(string address)
    {
        var request = Accepted(JsonSerializer.Serialize(new { to = address, text = "Hej" }));

        request.Recipients.Single().Address.Should().Be("+46701740621");
        request.Warnings.Should().Equal(new Warning(
            WarningCodes.HyphensRemoved,
            "to",
            $"'{address}' contains hyphens; the emulator removes them, as TellusTalk does in an SMS number."));
    }

    [Fact]
    public void A_number_without_the_sms_prefix_is_read_as_an_sms_recipient_with_a_warning()
    {
        var request = Accepted("""{"to":"+46701740605","text":"Hej"}""");

        request.Recipients.Should().Equal(new Recipient(MessageChannel.Sms, "+46701740605", "+46701740605"));
        request.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.MissingPrefix);
    }

    [Fact]
    public void An_sms_number_with_other_characters_than_digits_is_not_numeric_with_a_warning()
    {
        var request = Accepted("""{"to":"sms:+4670abc","text":"Hej"}""");

        request.Recipients.Should().Equal(
            new Recipient(MessageChannel.Sms, "+4670abc", "sms:+4670abc") { Invalid = InvalidNumber.NotNumeric });
        request.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.NotDigits);
    }

    [Fact]
    public void An_sms_number_is_not_numeric_once_its_spaces_and_hyphens_are_removed()
    {
        var request = Accepted("""{"to":"sms:+46 70-174 06 2X","text":"Hej"}""");

        request.Recipients.Single().Should().Be(
            new Recipient(MessageChannel.Sms, "+4670174062X", "sms:+46 70-174 06 2X")
            {
                Invalid = InvalidNumber.NotNumeric,
            });
    }

    [Theory]
    [InlineData("sms:+", nameof(InvalidNumber.NotANumber))]
    [InlineData("sms:", nameof(InvalidNumber.Missing))]
    [InlineData("sms: ", nameof(InvalidNumber.Missing))]
    public void A_plus_alone_and_an_empty_sms_number_are_invalid_with_a_warning(string address, string expected)
    {
        var request = Accepted(JsonSerializer.Serialize(new { to = address, text = "Hej" }));

        request.Recipients.Single().Invalid.Should().Be(Enum.Parse<InvalidNumber>(expected));
        request.Warnings.Should().Contain(warning => warning.Code == WarningCodes.NotDigits);
    }

    [Theory]
    [InlineData("sms:0701740605", "0701740605")]
    [InlineData("sms:46701740605", "46701740605")]
    [InlineData("sms:070-174 06 05", "0701740605")]
    [InlineData("0701740605", "0701740605")]
    public void A_local_number_and_one_of_46_without_a_plus_are_read_as_Swedish_with_a_warning(
        string address,
        string digits)
    {
        var request = Accepted(JsonSerializer.Serialize(new { to = address, text = "Hej" }));

        request.Recipients.Single().Should().Be(new Recipient(MessageChannel.Sms, "+46701740605", address));
        request.Warnings.Should().Contain(new Warning(
            WarningCodes.NotDigits,
            "to",
            $"'{digits}' is not '+' followed by digits, as the specification asks of an SMS number; TellusTalk " +
            "reads it as '+46701740605', and so does the emulator."));
    }

    [Theory]
    [InlineData("sms:00467017406050")]
    [InlineData("sms:4512345678")]
    [InlineData("sms:701740605")]
    public void Other_digits_without_a_plus_are_kept_as_written_with_a_warning(string address)
    {
        var request = Accepted(JsonSerializer.Serialize(new { to = address, text = "Hej" }));

        request.Recipients.Single().Should().Be(new Recipient(MessageChannel.Sms, address["sms:".Length..], address));
        request.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.NotDigits);
    }

    [Fact]
    public void A_local_fax_number_is_kept_as_written()
    {
        var request = Accepted("""{"to":"fax:0701740605","text":"Hej"}""");

        request.Recipients.Single().Address.Should().Be("0701740605");
    }

    [Fact]
    public void A_bare_address_is_never_invalid()
    {
        var request = Accepted("""{"to":"test.user@example.se","text":"Hej"}""");

        request.Recipients.Single().Invalid.Should().BeNull();
    }

    [Fact]
    public void A_field_no_schema_defines_is_accepted_with_a_warning_that_names_it()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_orginator_text":"Probe"}""");

        request.Warnings.Should().ContainSingle().Which.Should().Match<Warning>(warning => warning.Code == WarningCodes.UnknownField && warning.Field == "sms_orginator_text");
        request.Fields.Should().ContainKey("sms_orginator_text");
    }

    [Fact]
    public void A_string_where_the_schema_says_boolean_is_kept_as_sent_with_a_warning()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_flash":"true"}""");

        request.Warnings.Should().ContainSingle().Which.Should().Match<Warning>(warning => warning.Code == WarningCodes.WrongJsonType && warning.Field == "sms_flash");
        request.Fields["sms_flash"].GetString().Should().Be("true");
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void The_strings_true_and_false_in_sms_flash_are_warned_about_with_how_TellusTalk_reads_them(string value, bool flash)
    {
        var request = Accepted($$"""{"to":"sms:+46701740605","text":"Hej","sms_flash":"{{value}}"}""");

        request.Flash.Should().Be(flash);
        request.Warnings.Should().ContainSingle().Which.Should().Be(new Warning(
            WarningCodes.WrongJsonType,
            "sms_flash",
            $"'sms_flash' should be true or false; TellusTalk reads the string \"{value}\" as {value}."));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("null", false)]
    [InlineData("1", false)]
    [InlineData("\"True\"", false)]
    [InlineData("\"yes\"", false)]
    public void Flash_is_what_TellusTalk_was_seen_to_send_as_flash(string value, bool flash)
    {
        Accepted($$"""{"to":"sms:+46701740605","text":"Hej","sms_flash":{{value}}}""").Flash.Should().Be(flash);
    }

    [Fact]
    public void A_request_without_sms_flash_is_no_flash()
    {
        Accepted("""{"to":"sms:+46701740605","text":"Hej"}""").Flash.Should().BeFalse();
    }

    [Fact]
    public void Another_string_in_sms_flash_is_warned_about_as_read_in_a_way_unknown()
    {
        Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_flash":"yes"}""")
            .Warnings.Should().ContainSingle().Which.Text.Should().Be(
                "'sms_flash' should be true or false; TellusTalk accepts the request, but how it reads the value is unknown.");
    }

    [Theory]
    [InlineData("3", 3)]
    [InlineData(" 3 ", 3)]
    [InlineData("+3", 3)]
    [InlineData("-3", -3)]
    [InlineData("007", 7)]
    [InlineData("1_0", 10)]
    [InlineData("1_000_000", 1000000)]
    [InlineData("٢", 2)]
    [InlineData("１２", 12)]
    [InlineData("1٢", 12)]
    [InlineData("𝟐", 2)]
    public void A_string_in_sms_max_parts_counts_as_Pythons_int_reads_it(string value, int count)
    {
        Accepted(WithMaxParts(value)).MaxParts.Should().Be(count);
    }

    [Theory]
    [InlineData(0x09)]
    [InlineData(0x0A)]
    [InlineData(0x85)]
    [InlineData(0xA0)]
    [InlineData(0x2028)]
    [InlineData(0x3000)]
    public void Whitespace_Pythons_int_skips_around_a_string_in_sms_max_parts_is_ignored(int whitespace)
    {
        var space = char.ConvertFromUtf32(whitespace);

        Accepted(WithMaxParts($"{space}3{space}")).MaxParts.Should().Be(3);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("+")]
    [InlineData("abc")]
    [InlineData("three")]
    [InlineData("1.0")]
    [InlineData("3.0")]
    [InlineData("1e3")]
    [InlineData("0x10")]
    [InlineData("1__0")]
    [InlineData("_1")]
    [InlineData("1_")]
    [InlineData("+_1")]
    [InlineData("+ 1")]
    [InlineData("1 0")]
    [InlineData("²")]
    [InlineData("−1")]
    public void A_string_in_sms_max_parts_that_Pythons_int_refuses_is_refused_as_k8_does(string value)
    {
        Read(WithMaxParts(value)).Should().Be(new RefusedByTellusTalk($"Invalid sms_max_parts not an int: {value}"));
    }

    [Theory]
    [InlineData(0x00)]
    [InlineData(0x1C)]
    [InlineData(0x1F)]
    [InlineData(0x200B)]
    [InlineData(0xFEFF)]
    public void A_character_Pythons_int_does_not_skip_beside_a_string_in_sms_max_parts_refuses_it(int character)
    {
        var value = $"{char.ConvertFromUtf32(character)}3";

        Read(WithMaxParts(value)).Should().Be(new RefusedByTellusTalk($"Invalid sms_max_parts not an int: {value}"));
    }

    [Fact]
    public void A_string_in_sms_max_parts_of_more_digits_than_Pythons_int_reads_is_refused()
    {
        var digits = new string('1', 4301);

        Read(WithMaxParts(digits)).Should().Be(new RefusedByTellusTalk($"Invalid sms_max_parts not an int: {digits}"));
    }

    [Fact]
    public void Underscores_and_the_sign_do_not_count_toward_the_digits_Pythons_int_reads()
    {
        var digits = "-" + string.Join('_', Enumerable.Repeat("1111", 1075));

        Accepted(WithMaxParts(digits)).MaxParts.Should().Be(int.MinValue);
    }

    [Theory]
    [InlineData("1.5", 1)]
    [InlineData("-1.5", -1)]
    [InlineData("0.99999999999999999", 1)]
    [InlineData("1e3", 1000)]
    [InlineData("true", 1)]
    [InlineData("false", 0)]
    public void A_number_or_a_boolean_in_sms_max_parts_counts_as_Pythons_int_reads_it(string value, int count)
    {
        Accepted($$"""{"to":"sms:+46701740605","text":"Hej","sms_max_parts":{{value}}}""").MaxParts.Should().Be(count);
    }

    [Theory]
    [InlineData("\"99999999999\"", int.MaxValue)]
    [InlineData("\"-99999999999\"", int.MinValue)]
    [InlineData("2147483648", int.MaxValue)]
    [InlineData("1e300", int.MaxValue)]
    public void A_count_beyond_the_range_of_an_int_is_read_as_the_nearest_int(string value, int count)
    {
        Accepted($$"""{"to":"sms:+46701740605","text":"Hej","sms_max_parts":{{value}}}""").MaxParts.Should().Be(count);
    }

    [Fact]
    public void An_object_in_sms_max_parts_is_refused_with_its_python_text()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","sms_max_parts":{"n": 1}}""")
            .Should().Be(new RefusedByTellusTalk("Invalid sms_max_parts not an int: {'n': 1}"));
    }

    [Theory]
    [InlineData("sms_max_parts", "1e400")]
    [InlineData("sms_max_parts", "-1e400")]
    [InlineData("sms_validity_time", "1e400")]
    public void A_number_too_large_for_a_float_is_refused_with_pythons_overflow_text_alone(string field, string value)
    {
        Read($$"""{"to":"sms:+46701740605","text":"Hej","{{field}}":{{value}}}""")
            .Should().Be(new RefusedByTellusTalk("cannot convert float infinity to integer"));
    }

    [Fact]
    public void A_fraction_in_sms_max_parts_counts_its_whole_part_without_a_warning()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_max_parts":1.5}""");

        request.MaxParts.Should().Be(1);
        request.Warnings.Should().BeEmpty();
        request.SmsWarnings.Should().BeEmpty();
    }

    [Fact]
    public void True_in_sms_max_parts_counts_one_with_a_warning_that_TellusTalks_reading_is_unknown()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_max_parts":true}""");

        request.MaxParts.Should().Be(1);
        request.Warnings.Should().Equal(new Warning(
            WarningCodes.WrongJsonType,
            "sms_max_parts",
            "'sms_max_parts' should be a number; TellusTalk accepts the request, " +
            "but how it reads the value is unknown."));
        request.SmsWarnings.Should().BeEmpty();
    }

    [Fact]
    public void False_in_sms_max_parts_counts_zero_which_is_warned_about_as_below_one()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_max_parts":false}""");

        request.MaxParts.Should().Be(0);
        request.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.WrongJsonType);
        request.SmsWarnings.Should().Equal(new Warning(
            WarningCodes.MaxPartsInvalid,
            "sms_max_parts",
            "sms_max_parts is 0; the specification's minimum is 1, so the emulator uses the " +
            "user's Max number of parts."));
    }

    [Theory]
    [InlineData("3", 3)]
    [InlineData("99999999999", int.MaxValue)]
    public void A_whole_number_written_as_a_string_in_sms_max_parts_is_warned_about_with_how_the_emulator_reads_it(
        string value,
        int count)
    {
        Accepted(WithMaxParts(value))
            .Warnings.Should().ContainSingle().Which.Should().Be(new Warning(
                WarningCodes.WrongJsonType,
                "sms_max_parts",
                $"'sms_max_parts' should be a number; the emulator counts the string \"{value}\" as {count}, " +
                "reading it as Python's int() does."));
    }

    [Fact]
    public void A_whole_number_written_as_a_string_in_sms_validity_time_is_warned_about_with_how_the_emulator_reads_it()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_validity_time":" 60 "}""");

        request.ValidityTime.Should().Be(60);
        request.Warnings.Should().Equal(new Warning(
            WarningCodes.WrongJsonType,
            "sms_validity_time",
            "'sms_validity_time' should be a number; the emulator counts the string \" 60 \" as 60, " +
            "reading it as Python's int() does."));
    }

    [Fact]
    public void An_XML_bodys_strings_in_number_and_boolean_fields_are_not_warned_about()
    {
        var request = AcceptedXml(
            """
            {"to":"sms:+46701740605","text":"Hej","sms_max_parts":"1","sms_flash":"true","sms_validity_time":"60"}
            """);

        request.Warnings.Should().NotContain(warning => warning.Code == WarningCodes.WrongJsonType);
        request.Flash.Should().BeTrue();
        request.MaxParts.Should().Be(1);
    }

    [Theory]
    [InlineData("sms_flash", "true")]
    [InlineData("sms_flash", "false")]
    [InlineData("sms_single_thread", "true")]
    [InlineData("sms_single_thread", "false")]
    public void An_XML_bodys_flag_of_true_or_false_is_not_warned_about(string field, string value)
    {
        AcceptedXml($$"""{"to":"sms:+46701740605","text":"Hej","{{field}}":"{{value}}"}""")
            .Warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("sms_flash", "yes")]
    [InlineData("sms_flash", "True")]
    [InlineData("sms_flash", "")]
    [InlineData("sms_single_thread", "yes")]
    public void An_XML_bodys_flag_other_than_true_or_false_is_warned_about_as_read_in_a_way_unknown(
        string field,
        string value)
    {
        AcceptedXml($$"""{"to":"sms:+46701740605","text":"Hej","{{field}}":"{{value}}"}""")
            .Warnings.Should().Equal(new Warning(
                WarningCodes.WrongJsonType,
                field,
                $"'{field}' should be true or false; TellusTalk accepts the request, " +
                "but how it reads the value is unknown."));
    }

    [Fact]
    public void An_XML_bodys_list_where_a_string_is_due_is_warned_about()
    {
        var request = AcceptedXml("""{"to":"sms:+46701740605","text":"Hej","html":["a","b"]}""");

        request.Warnings.Should().Contain(warning =>
            warning.Code == WarningCodes.WrongJsonType && warning.Field == "html");
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("\"true\"", true)]
    [InlineData("\"false\"", false)]
    [InlineData("\"True\"", false)]
    [InlineData("1", false)]
    public void Single_thread_is_read_from_true_and_the_string_true(string value, bool singleThread)
    {
        Accepted($$"""{"to":"sms:+46701740605","text":"Hej","sms_single_thread":{{value}}}""")
            .SingleThread.Should().Be(singleThread);
    }

    [Theory]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"subject"}""", "400 Bad Request: Missing/invalid 'subject'. Expected non-empty string, got 'None'.")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"subject","subject":""}""", "400 Bad Request: Missing/invalid 'subject'. Expected non-empty string, got ''.")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"text"}""", "400 Bad Request: Missing/invalid 'sms_originator_text'. Expected string, got 'None'")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"text","sms_originator_text":""}""", "400 Bad Request: Missing/invalid 'sms_originator_text'. Expected string, got ''")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"number"}""", "400 Bad Request: Missing/invalid 'sms_originator_number'. Expected number, got 'None'")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","subject":null}""", "Invalid subject not a string: None")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":null}""", "Invalid sms_originator_source not a string: None")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_text":null}""", "Invalid sms_originator_text not a string: None")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_number":null}""", "Invalid sms_originator_number not a string: None")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","subject":123}""", "Invalid subject not a string: 123")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"nonsense"}""", "Invalid sms_originator_source: nonsense; must be one of frozenset({'replysms', 'number', 'text', 'subject'})")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"text","sms_originator_text":"Acme","subject":null}""", "Invalid subject not a string: None")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"text","sms_originator_text":"Acme","sms_originator_number":46701740699}""", "Invalid sms_originator_number not a string: 46701740699")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"Text"}""", "Invalid sms_originator_source: Text; must be one of frozenset({'replysms', 'number', 'text', 'subject'})")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":""}""", "Invalid sms_originator_source: ; must be one of frozenset({'replysms', 'number', 'text', 'subject'})")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","sms_originator_source":"number","sms_originator_number":""}""", "400 Bad Request: Missing/invalid 'sms_originator_number'. Expected number, got ''")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","subject":true}""", "Invalid subject not a string: True")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","subject":1.50}""", "Invalid subject not a string: 1.5")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","subject":["Acme", 1, null]}""", "Invalid subject not a string: ['Acme', 1, None]")]
    [InlineData("""{"to":"sms:+46701740605","text":"Hej","subject":{"name": "Acme", "on": true}}""", "Invalid subject not a string: {'name': 'Acme', 'on': True}")]
    public void A_sender_rule_TellusTalk_enforces_refuses_the_request_with_its_text(string json, string text)
    {
        Read(json).Should().Be(new RefusedByTellusTalk(text));
    }

    [Fact]
    public void Sender_refusals_come_before_the_emulators_own_limits()
    {
        Read("""{"to":"email:a@example.se","text":"Hej","subject":null}""")
            .Should().Be(new RefusedByTellusTalk("Invalid subject not a string: None"));
    }

    [Fact]
    public void The_type_of_each_sender_field_is_checked_in_order()
    {
        Read("""{"to":"sms:+46701740605","text":"Hej","sms_originator_number":null,"subject":null}""")
            .Should().Be(new RefusedByTellusTalk("Invalid subject not a string: None"));
    }

    [Fact]
    public void Null_in_a_field_that_is_no_sender_field_is_read_as_absent()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_udh":null,"scheduled_send_time":null}""");

        request.Udh.Should().BeNull();
        request.ScheduledSendTime.Should().BeNull();
    }

    [Fact]
    public void A_number_where_the_schema_says_string_is_read_as_its_json_text_with_a_warning()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_udh":123}""");

        request.Udh.Should().Be("123");
        request.Warnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.WrongJsonType);
    }

    [Fact]
    public void A_request_of_known_fields_with_their_schemas_types_gives_no_warning()
    {
        var request = Accepted("""
            {
              "to": ["sms:+46701740605"],
              "text": "Hej",
              "sms_header": "[Test] ",
              "sms_originator_source": "replysms",
              "sms_originator_text": "Probe",
              "sms_max_parts": 3,
              "sms_flash": false,
              "sms_single_thread": true,
              "sms_validity_time": 3600,
              "sms_character_set": "optimize",
              "billing_id": "team1",
              "scheduled_send_time": "2026-11-08T00:10:00",
              "report_to": "https://example.se/reports",
              "reply_to": ["https://example.se/replies"],
              "attachments": [],
              "echo": { "probe": "1" }
            }
            """);

        request.Warnings.Should().BeEmpty();
        request.Should().Match<SendRequest>(read =>
            read.Text == "Hej" &&
            read.Header == "[Test] " &&
            read.OriginatorSource == "replysms" &&
            read.OriginatorText == "Probe" &&
            read.MaxParts == 3 &&
            read.SingleThread &&
            read.CharacterSet == "optimize" &&
            read.ScheduledSendTime == "2026-11-08T00:10:00");
    }

    [Fact]
    public void A_report_address_in_none_of_the_forms_is_left_out_with_a_warning()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","report_to":["https://example.se/r","reports"]}""");

        request.ReportTo.Should().ContainSingle().Which.Target.Should().Be("https://example.se/r");
        request.Warnings.Should().ContainSingle().Which.Should().Match<Warning>(warning =>
            warning.Code == WarningCodes.ReportAddressInvalid && warning.Field == "report_to");
    }

    [Fact]
    public void A_reply_address_is_read_like_a_report_address()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","reply_to":"email:ops@example.se"}""");

        request.ReplyTo.Should().ContainSingle().Which.Kind.Should().Be(ReportAddressKind.Email);
    }

    [Fact]
    public void The_deprecated_sms_format_stands_in_for_the_character_set_with_a_warning()
    {
        var request = Accepted("""{"to":"sms:+46701740605","text":"Hej","sms_format":"unicode"}""");

        request.CharacterSet.Should().Be("unicode");
        request.SmsWarnings.Should().ContainSingle().Which.Code.Should().Be(WarningCodes.FormatDeprecated);
    }

    private static ReadResult Read(string json) => SendRequestReader.Read(json);

    private static SendRequest Accepted(string json) =>
        Read(json).Should().BeOfType<Accepted>().Subject.Request;

    /// <summary>A send whose <c>sms_max_parts</c> is the string given, escaped as JSON needs it.</summary>
    private static string WithMaxParts(string value) =>
        JsonSerializer.Serialize(new { to = "sms:+46701740605", text = "Hej", sms_max_parts = value });

    private static IReadOnlyList<SendRequest> AcceptedList(string json) =>
        Read(json).Should().BeOfType<AcceptedList>().Subject.Requests;

    /// <summary>The fields as the XML conversion gives them, written as JSON.</summary>
    private static SendRequest AcceptedXml(string fields) =>
        SendRequestReader.ReadConverted(JsonElement.Parse(fields)).Should().BeOfType<Accepted>().Subject.Request;
}
