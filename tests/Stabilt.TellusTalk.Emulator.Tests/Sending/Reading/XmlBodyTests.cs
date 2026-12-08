using System.Text;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Tests.Sending.Reading;

public sealed class XmlBodyTests
{
    internal const string Unclosed =
        "<root><to>sms:+46701740678</to><text>Probe WX14: XML without its closing tag.</text>";

    internal const string UndeclaredPrefix =
        "<root><x:to>sms:+46701740678</x:to><text>Probe WN2: a prefix that is not declared.</text></root>";

    internal const string Latin1Declared =
        "<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>\n" +
        "<root>\n" +
        "  <to>sms:+46701740662</to>\n" +
        "  <text><![CDATA[Probe WX2: åäö & <b>CDATA</b>]]></text>\n" +
        "  <report_to>https://example.se/reports</report_to>\n" +
        "</root>\n";

    internal const string EchoAsElements =
        "<root><to>sms:+46701740664</to><text>Probe WX4: echo as elements.</text>" +
        "<echo><probe>WX4</probe><n>1</n><flag>true</flag><none/><list>a</list><list>b</list></echo></root>";

    internal const string Utf16Declared =
        "<?xml version=\"1.0\" encoding=\"UTF-16\"?><root><to>sms:+46701740605</to><text>Probe UTF-16</text></root>";

    internal const string EuroAndSwedish = "€ and åäö";

    private const string Utf32Probe = "<root><to>sms:+46701740605</to><text>Probe UTF-32 😀</text></root>";

    /// <summary>Long enough that the reader's first read decodes a run of emoji, each two UTF-16 code units.</summary>
    internal static readonly string LongElementOfEmoji =
        $"<{new string('a', 3100)}>{string.Concat(Enumerable.Repeat("😀", 1000))}</{new string('a', 3100)}>";

    [Fact]
    public void The_roots_children_are_the_fields_in_order()
    {
        var fields = Fields("<root><to>sms:+46701740605</to><text>Hej</text></root>");

        fields.Should().Be("""{"to":"sms:+46701740605","text":"Hej"}""");
    }

    [Fact]
    public void The_roots_name_is_ignored()
    {
        var fields = Fields("<send><to>sms:+46701740605</to><text>Hej</text></send>");

        fields.Should().Be("""{"to":"sms:+46701740605","text":"Hej"}""");
    }

    [Fact]
    public void A_repeated_element_is_a_list_at_its_first_place()
    {
        Fields("<root><to>a</to><text>t</text><to>b</to></root>").Should().Be("""{"to":["a","b"],"text":"t"}""");
    }

    [Fact]
    public void An_element_with_children_is_an_object_of_strings()
    {
        var echo = Converted(Encoding.UTF8.GetBytes(EchoAsElements)).Fields.GetProperty("echo");

        echo.GetRawText().Should().Be("""{"probe":"WX4","n":"1","flag":"true","none":"","list":["a","b"]}""");
    }

    [Fact]
    public void Text_is_stripped_and_its_references_decoded()
    {
        Text("<root><text>  Probe &amp; a line\nbreak  </text></root>").Should().Be("Probe & a line\nbreak");
    }

    [Fact]
    public void An_element_holding_only_whitespace_is_an_empty_string()
    {
        Fields("<root><text> \t\n </text></root>").Should().Be("""{"text":""}""");
    }

    [Fact]
    public void CDATA_is_read_with_the_text_beside_it()
    {
        Text("<root><text>a <![CDATA[<b>]]> c</text></root>").Should().Be("a <b> c");
    }

    [Fact]
    public void Whitespace_between_CDATA_sections_is_part_of_the_text()
    {
        Text("<root><text><![CDATA[a]]> <![CDATA[b]]></text></root>").Should().Be("a b");
    }

    [Fact]
    public void Attributes_comments_and_processing_instructions_are_ignored()
    {
        Fields("<root><text lang=\"sv\"><!-- c --><?pi x?>Hej</text></root>").Should().Be("""{"text":"Hej"}""");
    }

    [Fact]
    public void Text_beside_child_elements_is_dropped()
    {
        Fields("<root><echo>x<a>1</a>y</echo></root>").Should().Be("""{"echo":{"a":"1"}}""");
    }

    [Fact]
    public void A_root_without_child_elements_is_an_empty_object()
    {
        Fields("<root>text</root>").Should().Be("{}");
    }

    [Fact]
    public void A_pretty_printed_body_drops_the_whitespace_between_elements()
    {
        var fields = Fields(
            "<?xml version=\"1.0\"?>\r\n<root>\r\n  <to>a</to>\r\n  <text>one\r\ntwo</text>\r\n</root>\r\n");

        fields.Should().Be("""{"to":"a","text":"one\ntwo"}""");
    }

    [Fact]
    public void A_field_in_a_default_namespace_is_named_by_its_local_name()
    {
        Fields("<root xmlns=\"urn:probe\"><to>a</to><text>b</text></root>").Should().Be("""{"to":"a","text":"b"}""");
    }

    [Fact]
    public void A_field_with_a_declared_prefix_is_named_by_its_local_name()
    {
        Fields("<root xmlns:p=\"urn:x\"><p:to>a</p:to></root>").Should().Be("""{"to":"a"}""");
    }

    [Fact]
    public void A_prefix_declared_on_the_element_itself_is_bound()
    {
        Fields("<root><p:to xmlns:p=\"urn:x\">a</p:to></root>").Should().Be("""{"to":"a"}""");
    }

    [Fact]
    public void The_xml_prefix_is_always_bound()
    {
        Fields("<root><text xml:lang=\"sv\">Hej</text></root>").Should().Be("""{"text":"Hej"}""");
    }

    [Fact]
    public void A_declared_ISO_8859_1_body_is_read_and_its_text_decoded()
    {
        var converted = Converted(Encoding.Latin1.GetBytes(Latin1Declared));

        converted.Fields.GetProperty("text").GetString().Should().Be("Probe WX2: åäö & <b>CDATA</b>");
        converted.Text.Should().Be(Latin1Declared);
    }

    [Theory]
    [InlineData("windows-1252", 1252)]
    [InlineData("cp1252", 1252)]
    [InlineData("ISO-8859-15", 28605)]
    public void A_body_in_a_single_byte_encoding_its_declaration_names_is_read_in_it(string declared, int codePage)
    {
        var xml = Declaring(declared, EuroAndSwedish);

        var converted = Converted(CodePage(codePage).GetBytes(xml));

        converted.Fields.GetProperty("text").GetString().Should().Be(EuroAndSwedish);
        converted.Text.Should().Be(xml);
    }

    [Theory]
    [InlineData("windows_1252", "80", "€")]
    [InlineData("ISO_8859_15", "A4", "€")]
    [InlineData("latin-1", "E5", "å")]
    [InlineData("Latin_1", "E5", "å")]
    [InlineData("latin", "E5", "å")]
    [InlineData("l1", "E5", "å")]
    [InlineData("iso8859_15", "A4", "€")]
    [InlineData("mac-roman", "8C", "å")]
    [InlineData("macroman", "8C", "å")]
    [InlineData("cp1250", "B9", "ą")]
    [InlineData("cp775", "86", "å")]
    public void A_name_in_Pythons_spelling_is_read_in_the_codec_Python_finds_for_it(
        string declared,
        string bytes,
        string text)
    {
        var converted = Converted(Declaring(declared, Convert.FromHexString(bytes)));

        converted.Fields.GetProperty("text").GetString().Should().Be(text);
    }

    [Theory]
    [InlineData("utf8")]
    [InlineData("utf_8")]
    [InlineData("u8")]
    [InlineData("utf")]
    [InlineData("cp65001")]
    [InlineData("utf8_ucs2")]
    [InlineData("Utf_8")]
    [InlineData("UTF8")]
    [InlineData("utf-8-sig")]
    public void A_UTF_8_name_other_than_expats_own_reads_ASCII(string declared)
    {
        var converted = Converted(Declaring(declared, "Hej"u8.ToArray()));

        converted.Fields.GetProperty("text").GetString().Should().Be("Hej");
    }

    [Theory]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf8\"?><text>å</text>", 43)]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf8\"?><root><text>Probe YU1: åäö under utf8.</text></root>", 60)]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf-8-sig\"?><r>åäö</r>", 45)]
    public void A_UTF_8_name_other_than_expats_own_refuses_a_byte_outside_ASCII_where_it_stands(
        string xml,
        int column)
    {
        Error(xml).Should().Be($"not well-formed (invalid token): line 1, column {column}");
    }

    [Fact]
    public void A_body_in_ASCII_under_utf_8_sig_is_read()
    {
        var result = XmlBody.Convert("<?xml version=\"1.0\" encoding=\"utf-8-sig\"?><r>abc</r>"u8.ToArray());

        result.Should().BeOfType<ConvertedXml>();
    }

    [Fact]
    public void A_UTF_16_body_with_a_byte_order_mark_under_a_UTF_16_declaration_is_read_as_written()
    {
        var xml = Declaring("UTF-16", "Hej åäö");

        var converted = Converted([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml)]);

        converted.Fields.GetProperty("text").GetString().Should().Be("Hej åäö");
        converted.Text.Should().Be(xml);
    }

    [Fact]
    public void A_UTF_16LE_body_without_a_byte_order_mark_or_a_declaration_is_read()
    {
        const string xml = "<root><to>sms:+46701740605</to><text>Hej åäö</text></root>";

        Converted(Encoding.Unicode.GetBytes(xml)).Text.Should().Be(xml);
    }

    [Theory]
    [InlineData(false, "\n<root><to>x</to><text>Hej</text></root>")]
    [InlineData(true, "\n<root><to>x</to><text>Hej</text></root>")]
    [InlineData(false, " <r/>")]
    public void A_UTF_16_body_without_a_byte_order_mark_is_known_by_a_byte_00_among_its_first_two(
        bool bigEndian,
        string xml)
    {
        var converted = Converted(new UnicodeEncoding(bigEndian, byteOrderMark: false).GetBytes(xml));

        converted.Text.Should().Be(xml);
    }

    [Fact]
    public void The_text_of_a_UTF_8_body_is_the_body()
    {
        const string xml = "<root><to>sms:+46701740605</to><text>Hej åäö</text></root>";

        Converted(Encoding.UTF8.GetBytes(xml)).Text.Should().Be(xml);
    }

    [Fact]
    public void A_byte_order_mark_is_not_part_of_the_text()
    {
        const string xml = "<root><to>sms:+46701740605</to><text>Hej åäö</text></root>";

        Converted([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(xml)]).Text.Should().Be(xml);
    }

    [Theory]
    [InlineData(
        "<root><text>Probe YX4: a byte order mark.</text>&</root>",
        "not well-formed (invalid token): line 1, column 50")]
    [InlineData("<root><x:to>a</x:to></root>", "unbound prefix: line 1, column 7")]
    [InlineData("<root><to>a</to>", "no element found: line 1, column 17")]
    [InlineData("", "no element found: line 1, column 1")]
    [InlineData("\n<root>&</root>", "not well-formed (invalid token): line 2, column 7")]
    public void A_byte_order_mark_counts_as_a_column_of_the_first_line(string xml, string error)
    {
        var result = XmlBody.Convert([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(xml)]);

        result.Should().Be(new MalformedXml(error));
    }

    [Fact]
    public void A_body_nested_as_deep_as_a_JSON_body_is_read_keeps_its_fields()
    {
        var expected = string.Concat(Enumerable.Repeat("""{"a":""", 64)) + "\"x\"" + new string('}', 64);

        Fields(Nested(65)).Should().Be(expected);
    }

    [Fact]
    public void A_body_nested_deeper_than_a_JSON_body_is_read_is_an_empty_object()
    {
        var body = Nested(66);

        var converted = Converted(Encoding.UTF8.GetBytes(body));

        converted.Fields.GetRawText().Should().Be("{}");
        converted.Text.Should().Be(body);
    }

    [Fact]
    public void A_body_ending_before_its_document_is_no_element_found_at_the_end()
    {
        Error(Unclosed).Should().Be("no element found: line 1, column 84");
    }

    [Fact]
    public void An_empty_body_is_no_element_found()
    {
        Error(string.Empty).Should().Be("no element found: line 1, column 0");
    }

    [Fact]
    public void The_end_is_counted_on_the_last_line()
    {
        Error("<root>\n  <to>a</to>\n").Should().Be("no element found: line 3, column 0");
    }

    [Theory]
    [InlineData("<r>", "line 1, column 3")]
    [InlineData("\n<r>", "line 2, column 3")]
    [InlineData("<r>a", "line 1, column 4")]
    [InlineData("<r>   ", "line 1, column 6")]
    [InlineData("<r><a>x</a>", "line 1, column 11")]
    [InlineData("<r>abc]", "line 1, column 7")]
    [InlineData("<r>]]", "line 1, column 5")]
    [InlineData("<r>abc]x", "line 1, column 8")]
    [InlineData("<r>abc\r\n", "line 2, column 0")]
    [InlineData("<!-- c --><r><![CDATA[x]]><a>&amp;</a>  ", "line 1, column 40")]
    [InlineData("<r><a b=\"1\"/><c></c>&#65;<?pi?><!---->", "line 1, column 38")]
    public void A_body_that_ends_in_an_elements_content_is_no_element_found_at_its_end(string xml, string place)
    {
        Error(xml).Should().Be($"no element found: {place}");
    }

    [Theory]
    [InlineData("<r>abc\r", "line 1, column 6")]
    [InlineData("<r>a\r\n\r", "line 2, column 0")]
    public void A_body_that_ends_in_a_CR_in_an_elements_content_is_no_element_found_at_the_CR(string xml, string place)
    {
        Error(xml).Should().Be($"no element found: {place}");
    }

    [Theory]
    [InlineData("<root><text>Probe YX3: a closing tag without its end.</text></root", "line 1, column 60")]
    [InlineData("<", "line 1, column 0")]
    [InlineData("<r", "line 1, column 0")]
    [InlineData("<ro", "line 1, column 0")]
    [InlineData("<r/", "line 1, column 0")]
    [InlineData("<!", "line 1, column 0")]
    [InlineData("<!DOC", "line 1, column 0")]
    [InlineData("<!-- c", "line 1, column 0")]
    [InlineData("<?pi x", "line 1, column 0")]
    [InlineData("<?xml version=\"1.0\"", "line 1, column 0")]
    [InlineData("<!DOCTYPE r><r", "line 1, column 12")]
    [InlineData("<r>\n<a", "line 2, column 0")]
    [InlineData("<r><x:a", "line 1, column 3")]
    [InlineData("<r><a b", "line 1, column 3")]
    [InlineData("<r><a b =", "line 1, column 3")]
    [InlineData("<r><a b= '", "line 1, column 3")]
    [InlineData("<r><a b=\"1", "line 1, column 3")]
    [InlineData("<r><a b=\"&amp", "line 1, column 3")]
    [InlineData("<r><a b='1' c=\"2", "line 1, column 3")]
    [InlineData("<r><a b=\"1\" c", "line 1, column 3")]
    [InlineData("<r><a b=\"1\"/", "line 1, column 3")]
    [InlineData("<r></", "line 1, column 3")]
    [InlineData("<r></a ", "line 1, column 3")]
    [InlineData("<r><a></a", "line 1, column 6")]
    [InlineData("<r><!", "line 1, column 3")]
    [InlineData("<r><!-", "line 1, column 3")]
    [InlineData("<r><!-- a --", "line 1, column 3")]
    [InlineData("<r><![CDA", "line 1, column 3")]
    [InlineData("<r><?pi", "line 1, column 3")]
    [InlineData("<r><?pi x?", "line 1, column 3")]
    [InlineData("<r><?xml ", "line 1, column 3")]
    [InlineData("<r>&", "line 1, column 3")]
    [InlineData("<r>&amp", "line 1, column 3")]
    [InlineData("<r>&#", "line 1, column 3")]
    [InlineData("<r>&#12", "line 1, column 3")]
    [InlineData("<r>&#x", "line 1, column 3")]
    [InlineData("<r>&#x1F", "line 1, column 3")]
    public void A_body_that_ends_inside_a_token_is_an_unclosed_token_where_the_token_begins(string xml, string place)
    {
        Error(xml).Should().Be($"unclosed token: {place}");
    }

    [Theory]
    [InlineData("<r><a b=\"1\" =", 12)]
    [InlineData("<r>a\u0001", 4)]
    [InlineData("<r><a b=\"<", 9)]
    [InlineData("<r><a b=\"1\"c", 11)]
    [InlineData("<r>&a b", 5)]
    public void A_body_that_ends_after_what_starts_no_token_is_an_invalid_token_where_expat_stops(
        string xml,
        int column)
    {
        Error(xml).Should().Be($"not well-formed (invalid token): line 1, column {column}");
    }

    [Theory]
    [InlineData("<r><![CDATA[abc", "line 1, column 15")]
    [InlineData("<r><![CDATA[abc]", "line 1, column 15")]
    [InlineData("<r><![CDATA[abc]]", "line 1, column 15")]
    [InlineData("<r><![CDATA[a]]]", "line 1, column 14")]
    [InlineData("<r><![CDATA[abc\r", "line 1, column 15")]
    [InlineData("<r><![CDATA[a\r\n", "line 2, column 0")]
    public void A_body_that_ends_in_a_CDATA_section_is_an_unclosed_CDATA_section_where_expat_stops(
        string xml,
        string place)
    {
        Error(xml).Should().Be($"unclosed CDATA section: {place}");
    }

    [Theory]
    [InlineData("<r>", "line 1, column 3")]
    [InlineData("<r>a]", "line 1, column 5")]
    [InlineData("<r>a\r", "line 2, column 0")]
    [InlineData("<r><![CDATA[a", "line 1, column 13")]
    [InlineData("<r><![CDATA[a]", "line 1, column 14")]
    [InlineData("<?xml version=\"1.0\"?>", "line 1, column 21")]
    [InlineData("", "line 1, column 0")]
    public void A_UTF_8_body_that_ends_inside_a_character_between_tokens_is_a_partial_character_there(
        string xml,
        string place)
    {
        var result = XmlBody.Convert([.. Encoding.UTF8.GetBytes(xml), 0xC3]);

        result.Should().Be(new MalformedXml($"partial character: {place}"));
    }

    [Theory]
    [InlineData("<r><a")]
    [InlineData("<r><a b=\"")]
    [InlineData("<r>&a")]
    public void A_UTF_8_body_that_ends_inside_a_character_in_a_token_is_a_partial_character_where_the_token_begins(
        string xml)
    {
        var result = XmlBody.Convert([.. Encoding.UTF8.GetBytes(xml), 0xC3]);

        result.Should().Be(new MalformedXml("partial character: line 1, column 3"));
    }

    [Theory]
    [InlineData("", "unclosed token: line 1, column 1")]
    [InlineData("<r", "unclosed token: line 1, column 1")]
    [InlineData("<r>", "unclosed token: line 1, column 4")]
    [InlineData("<r>a", "unclosed token: line 1, column 5")]
    [InlineData("<r><a", "unclosed token: line 1, column 4")]
    [InlineData("<r>a\r\n", "unclosed token: line 2, column 0")]
    [InlineData("<r>\r", "no element found: line 1, column 4")]
    [InlineData("<r>a]", "no element found: line 1, column 6")]
    [InlineData("<r>a]]", "no element found: line 1, column 7")]
    [InlineData("<r><![CDATA[a", "unclosed CDATA section: line 1, column 14")]
    [InlineData("<r><![CDATA[a]", "unclosed CDATA section: line 1, column 14")]
    [InlineData("<r><![CDATA[a]]", "unclosed CDATA section: line 1, column 14")]
    [InlineData("<r><![CDATA[a\r", "unclosed CDATA section: line 1, column 14")]
    public void A_UTF_16_body_with_a_byte_left_over_is_refused_where_expat_stops_short_of_the_byte(
        string xml,
        string error)
    {
        byte[] body = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml), 0x41];

        XmlBody.Convert(body).Should().Be(new MalformedXml(error));
    }

    [Theory]
    [InlineData("<!DOCTYPE", "line 1, column 0")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"ab", "line 1, column 24")]
    [InlineData("<!DOCTYPE r [<!ENTITY e 'å", "line 1, column 24")]
    [InlineData("<!DOCTYPE r SYSTEM \"x", "line 1, column 19")]
    [InlineData("<!DOCTYPE r [<!ATTLIST r a CDATA \"x", "line 1, column 33")]
    [InlineData("<!DOCTYPE r [<!--x", "line 1, column 13")]
    [InlineData("<!DOCTYPE r [<!-- x --", "line 1, column 13")]
    [InlineData("<!DOCTYPE r [<?pi x", "line 1, column 13")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"x\"><?XML", "line 1, column 28")]
    [InlineData("<!DOCTYPE r [<!ENT", "line 1, column 13")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"abc\"><!ELEMENT", "line 1, column 30")]
    [InlineData("<!DOCTYPE r [<", "line 1, column 13")]
    [InlineData("<!DOCTYPE r [<!", "line 1, column 13")]
    [InlineData("<!DOCTYPE r [<!-", "line 1, column 13")]
    [InlineData("<!DOCTYPE r [%", "line 1, column 13")]
    [InlineData("<!DOCTYPE r [%pe", "line 1, column 13")]
    [InlineData("<!DOCTYPE r [<!ENTITY %", "line 1, column 22")]
    public void A_body_that_ends_inside_a_token_of_its_doctype_is_an_unclosed_token_where_the_token_begins(
        string xml,
        string place)
    {
        Error(xml).Should().Be($"unclosed token: {place}");
    }

    [Theory]
    [InlineData("<!DOCTYPE r", "line 1, column 11")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"abc\">", "line 1, column 30")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"abc\">\r", "line 2, column 0")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"abc\">]\r", "line 2, column 0")]
    [InlineData("<!DOCTYPE r [<!ELEMENT r (#PCDATA", "line 1, column 33")]
    [InlineData("<!DOCTYPE r [<!ELEMENT r (a|b)", "line 1, column 30")]
    [InlineData("<!DOCTYPE r [<!ELEMENT r (a)?", "line 1, column 29")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"x\"><!-- c -->", "line 1, column 38")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"x\"><!-- c --><?pi?>", "line 1, column 44")]
    public void A_body_that_ends_between_the_tokens_of_its_doctype_is_no_element_found_at_its_end(
        string xml,
        string place)
    {
        Error(xml).Should().Be($"no element found: {place}");
    }

    [Theory]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"a", "line 1, column 24")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"abc\">", "line 1, column 30")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"x\">]", "line 1, column 29")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"x\">\r", "line 2, column 0")]
    [InlineData("<!DOCTYPE r", "line 1, column 10")]
    [InlineData("<!DOCTYPE r [<!ELEMENT r (#PCDATA", "line 1, column 26")]
    [InlineData("<!DOCTYPE r [%pe", "line 1, column 13")]
    public void A_UTF_8_body_that_ends_inside_a_character_in_its_doctype_is_a_partial_character_where_expat_stops(
        string xml,
        string place)
    {
        var result = XmlBody.Convert([.. Encoding.UTF8.GetBytes(xml), 0xC3]);

        result.Should().Be(new MalformedXml($"partial character: {place}"));
    }

    [Theory]
    [InlineData("<!DOCTYPE", "unclosed token: line 1, column 1")]
    [InlineData("<!DOCTYPE r ", "unclosed token: line 1, column 13")]
    [InlineData("<!DOCTYPE r [", "unclosed token: line 1, column 14")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"x", "unclosed token: line 1, column 25")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"x\">\r", "unclosed token: line 2, column 0")]
    [InlineData("<!DOCTYPE r [<!ELEMENT r (a)*", "unclosed token: line 1, column 30")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"abc\">]", "no element found: line 1, column 32")]
    [InlineData("<!DOCTYPE r [<!ELEMENT r (a)", "no element found: line 1, column 29")]
    [InlineData("<!DOCTYPE r", "no element found: line 1, column 12")]
    [InlineData("<!DOCTYPE p:r", "no element found: line 1, column 14")]
    [InlineData("<!DOCTYPE r [<!ENTITY % pe", "no element found: line 1, column 27")]
    [InlineData("<!DOCTYPE r [<!NOTATION n", "no element found: line 1, column 26")]
    [InlineData("<!DOCTYPE r [<!ELEMENT r (a,b", "no element found: line 1, column 30")]
    [InlineData("<!DOCTYPE r [<!ELEMENT r (#PCDATA|a", "no element found: line 1, column 36")]
    [InlineData("<!DOCTYPE r [<!ATTLIST r a (x|y", "no element found: line 1, column 32")]
    [InlineData("<!DOCTYPE r [<!ATTLIST r a", "no element found: line 1, column 27")]
    [InlineData("<!DOCTYPE r [<!ATTLIST r a CDATA #IMPLIED b", "no element found: line 1, column 44")]
    [InlineData("<!DOCTYPE r [<!ENTITY e SYSTEM \"u\" NDATA n", "no element found: line 1, column 43")]
    public void A_UTF_16_body_with_a_byte_left_over_in_its_doctype_is_refused_where_expat_stops_short_of_the_byte(
        string xml,
        string error)
    {
        byte[] body = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml), 0x41];

        XmlBody.Convert(body).Should().Be(new MalformedXml(error));
    }

    [Theory]
    [InlineData("<!DOCTYPE r SYSTEM", 19)]
    [InlineData("<!DOCTYPE r [<!ELEMENT r EMPTY", 31)]
    [InlineData("<!DOCTYPE r [<!ATTLIST r a CDATA", 33)]
    [InlineData("<!DOCTYPE r [<!ATTLIST r a CDATA #IMPLIED", 42)]
    [InlineData("<!DOCTYPE r [<!ENTITY e SYSTEM \"u\" NDATA", 41)]
    public void A_keyword_that_a_byte_left_over_from_UTF_16_follows_in_a_doctype_is_refused_as_the_reader_refuses_it(
        string xml,
        int column)
    {
        byte[] body = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml), 0x41];

        var result = XmlBody.Convert(body);

        result.Should().Be(new MalformedXml($"not well-formed (invalid token): line 1, column {column}"));
    }

    [Fact]
    public void A_prefix_that_is_not_declared_is_unbound_at_its_elements_start()
    {
        Error(UndeclaredPrefix).Should().Be("unbound prefix: line 1, column 6");
    }

    [Fact]
    public void A_prefix_that_is_not_declared_on_an_attribute_is_unbound_at_its_elements_start()
    {
        Error("<root><text x:lang=\"sv\">Hej</text></root>").Should().Be("unbound prefix: line 1, column 6");
    }

    [Fact]
    public void A_prefix_is_unbound_after_the_element_that_declared_it()
    {
        Error("<root><a xmlns:p=\"urn:x\"/><p:to>b</p:to></root>").Should().Be("unbound prefix: line 1, column 26");
    }

    [Fact]
    public void A_declaration_without_a_root_is_no_element_found_at_the_end()
    {
        Error("<?xml version=\"1.0\"?>\n").Should().Be("no element found: line 2, column 0");
    }

    [Fact]
    public void Whitespace_comments_and_processing_instructions_after_the_root_element_are_read()
    {
        Fields("<r><t>a</t></r> <!-- c --> <!----> <?pi x?>\r\n\r").Should().Be("""{"t":"a"}""");
    }

    [Theory]
    [InlineData(
        "<root><text>Probe YX1: an element after the root.</text></root><x/>",
        "junk after document element: line 1, column 63")]
    [InlineData("<root/>x", "junk after document element: line 1, column 7")]
    [InlineData("<r/>å", "junk after document element: line 1, column 4")]
    [InlineData("<r/>\n\n  <x/>", "junk after document element: line 3, column 2")]
    [InlineData("<r/> <!-- c --> <!DOCTYPE x>", "junk after document element: line 1, column 16")]
    [InlineData("<r/><![CDATA[x]]>", "junk after document element: line 1, column 4")]
    [InlineData("<r/>]]>", "junk after document element: line 1, column 4")]
    [InlineData("<r/>\"abc\" x", "junk after document element: line 1, column 4")]
    [InlineData("<r/><?xml version=\"1.0\"?>", "junk after document element: line 1, column 4")]
    [InlineData("<r/>%x;", "junk after document element: line 1, column 4")]
    [InlineData("<r/><x\u0001", "junk after document element: line 1, column 4")]
    public void Markup_after_the_root_element_is_junk_where_it_begins(string xml, string error)
    {
        Error(xml).Should().Be(error);
    }

    [Theory]
    [InlineData("<r/>&", 4)]
    [InlineData("<r/>&amp;", 4)]
    [InlineData("<r/></x>", 5)]
    [InlineData("<r/><:x/>", 5)]
    [InlineData("<r/>=", 4)]
    [InlineData("<r/>/", 4)]
    [InlineData("<r/>€", 4)]
    [InlineData("<r/>😀", 4)]
    [InlineData("<r/>\u0001", 4)]
    [InlineData("<r/>x\u0001", 5)]
    [InlineData("<r/><!-x", 7)]
    [InlineData("<r/><!DOCTYPE>", 13)]
    [InlineData("<r/><!-- a -- b -->", 13)]
    [InlineData("<r/><?XML x?>", 9)]
    public void After_the_root_element_what_starts_no_token_is_an_invalid_token_where_expat_stops(
        string xml,
        int column)
    {
        Error(xml).Should().Be($"not well-formed (invalid token): line 1, column {column}");
    }

    [Theory]
    [InlineData("<r/><!-- c")]
    [InlineData("<r/><!-->")]
    [InlineData("<r/><")]
    [InlineData("<r/><!")]
    [InlineData("<r/><!-")]
    [InlineData("<r/><!DOCTYPE")]
    [InlineData("<r/><?pi")]
    [InlineData("<r/>\"abc")]
    public void A_token_after_the_root_element_that_the_body_ends_inside_is_unclosed_where_it_begins(string xml)
    {
        Error(xml).Should().Be("unclosed token: line 1, column 4");
    }

    [Theory]
    [InlineData(
        "<root><text>Probe YX2: half a character at the end.</text></root>",
        "C3",
        "partial character: line 1, column 65")]
    [InlineData("<r/>  ", "C3", "partial character: line 1, column 6")]
    [InlineData("<r>abc</r>", "F09F98", "partial character: line 1, column 10")]
    [InlineData("<r/><!-- ", "C3", "partial character: line 1, column 4")]
    [InlineData("<r/><", "C3", "junk after document element: line 1, column 4")]
    [InlineData("<r/>", "FF", "not well-formed (invalid token): line 1, column 4")]
    public void A_UTF_8_body_that_ends_inside_a_character_after_the_root_element_is_refused_as_expat_refuses_it(
        string xml,
        string end,
        string error)
    {
        var result = XmlBody.Convert([.. Encoding.UTF8.GetBytes(xml), .. Convert.FromHexString(end)]);

        result.Should().Be(new MalformedXml(error));
    }

    [Fact]
    public void The_end_counts_a_surrogate_pair_as_one_character()
    {
        Error("<root><text>😀</text>").Should().Be("no element found: line 1, column 20");
    }

    [Theory]
    [InlineData("<root><text>😀</text><x:to>a</x:to></root>", "unbound prefix: line 1, column 20")]
    [InlineData("<root><text>😀</text><to>a</root>", "mismatched tag: line 1, column 27")]
    public void A_place_the_reader_names_counts_a_surrogate_pair_before_it_as_one_character(string xml, string error)
    {
        Error(xml).Should().Be(error);
    }

    [Fact]
    public void A_byte_left_over_at_the_end_of_a_UTF_16_body_is_an_unclosed_token_there()
    {
        byte[] body = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("<root/>"), 0x41];

        XmlBody.Convert(body).Should().Be(new MalformedXml("unclosed token: line 1, column 8"));
    }

    [Fact]
    public void Half_a_surrogate_pair_at_the_end_of_a_UTF_16_body_is_a_partial_character_there()
    {
        byte[] body = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("<r/>"), 0x3D, 0xD8];

        XmlBody.Convert(body).Should().Be(new MalformedXml("partial character: line 1, column 5"));
    }

    [Fact]
    public void A_byte_that_does_not_decode_in_an_elements_text_is_an_invalid_token_where_it_stands()
    {
        var body = Encoding.Latin1.GetBytes("<root><text>Probe YX6: a byte Ã that is not UTF-8.</text></root>");

        XmlBody.Convert(body).Should().Be(new MalformedXml("not well-formed (invalid token): line 1, column 30"));
    }

    [Theory]
    [InlineData("4C6FA794", 0)]
    [InlineData("EFBBBF80", 1)]
    [InlineData("80", 0)]
    public void A_body_whose_first_bytes_do_not_decode_is_an_invalid_token_at_its_start(string bytes, int column)
    {
        var result = XmlBody.Convert(Convert.FromHexString(bytes));

        result.Should().Be(new MalformedXml($"not well-formed (invalid token): line 1, column {column}"));
    }

    [Theory]
    [InlineData(false, true, Utf32Probe, 1)]
    [InlineData(false, false, Utf32Probe, 1)]
    [InlineData(true, true, Utf32Probe, 0)]
    [InlineData(true, false, Utf32Probe, 0)]
    [InlineData(false, true, "<root><to>sms:+46701740605</to><text>Probe UTF-32</root>", 1)]
    [InlineData(false, false, "<root", 1)]
    public void A_UTF_32_body_is_an_invalid_token_at_the_first_U_0000_expat_meets(
        bool bigEndian,
        bool byteOrderMark,
        string xml,
        int column)
    {
        var encoding = new UTF32Encoding(bigEndian, byteOrderMark);

        var result = XmlBody.Convert([.. encoding.GetPreamble(), .. encoding.GetBytes(xml)]);

        result.Should().Be(new MalformedXml($"not well-formed (invalid token): line 1, column {column}"));
    }

    [Theory]
    [InlineData("FFFE0000", 1)]
    [InlineData("3C000000", 1)]
    [InlineData("FEFF0000", 1)]
    [InlineData("003C0000", 1)]
    [InlineData("0000FEFF", 0)]
    [InlineData("0000FFFE", 0)]
    [InlineData("0000003C", 0)]
    [InlineData("00003C00", 0)]
    public void A_UCS_4_start_is_an_invalid_token_after_what_expat_reads_as_UTF_16_or_at_once(string start, int column)
    {
        var result = XmlBody.Convert([.. Convert.FromHexString(start), .. "<root/>"u8]);

        result.Should().Be(new MalformedXml($"not well-formed (invalid token): line 1, column {column}"));
    }

    [Theory]
    [InlineData(false, false, 1)]
    [InlineData(false, true, 1)]
    [InlineData(true, false, 0)]
    [InlineData(true, true, 0)]
    public void A_long_UTF_32_body_of_emoji_is_an_invalid_token_at_its_first_U_0000(
        bool bigEndian,
        bool byteOrderMark,
        int column)
    {
        var encoding = new UTF32Encoding(bigEndian, byteOrderMark);

        var result = XmlBody.Convert([.. encoding.GetPreamble(), .. encoding.GetBytes(LongElementOfEmoji)]);

        result.Should().Be(new MalformedXml($"not well-formed (invalid token): line 1, column {column}"));
    }

    [Fact]
    public void A_UTF_32LE_body_with_a_byte_order_mark_under_a_UTF_32_declaration_is_an_invalid_token_at_column_1()
    {
        var encoding = new UTF32Encoding(bigEndian: false, byteOrderMark: true);

        var result = XmlBody.Convert([.. encoding.GetPreamble(), .. encoding.GetBytes(Declaring("UTF-32", "Probe"))]);

        result.Should().Be(new MalformedXml("not well-formed (invalid token): line 1, column 1"));
    }

    [Theory]
    [InlineData("utf-32")]
    [InlineData("UTF-32")]
    [InlineData("utf_32")]
    [InlineData("utf32")]
    [InlineData("u32")]
    [InlineData("utf16")]
    [InlineData("u16")]
    [InlineData("utf_16_be")]
    [InlineData("utf-16-le")]
    [InlineData("utf-7")]
    [InlineData("utf7")]
    [InlineData("unicode-1-1-utf-7")]
    [InlineData("shift_jis")]
    [InlineData("gbk")]
    public void A_name_of_more_than_one_byte_per_character_is_refused_as_multi_byte(string declared)
    {
        var result = XmlBody.Convert(Encoding.UTF8.GetBytes(Declaring(declared, "Probe")));

        result.Should().Be(new MalformedXml("multi-byte encodings are not supported"));
    }

    [Theory]
    [InlineData("x-no-such-encoding")]
    [InlineData("ucs-4")]
    [InlineData("UCS-4")]
    [InlineData("mac-cyrillic")]
    [InlineData("unicode")]
    [InlineData("unicode-1-1-utf-8")]
    [InlineData("ucs-2")]
    public void A_name_without_a_codec_is_an_unknown_encoding_by_its_name_as_written(string declared)
    {
        var result = XmlBody.Convert(Encoding.UTF8.GetBytes(Declaring(declared, "Probe")));

        result.Should().Be(new MalformedXml($"unknown encoding: {declared}"));
    }

    [Fact]
    public void A_UTF_16_body_declaring_UCS_4_is_an_unknown_encoding()
    {
        var xml = Declaring("UCS-4", "Probe");

        var result = XmlBody.Convert([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml)]);

        result.Should().Be(new MalformedXml("unknown encoding: UCS-4"));
    }

    [Fact]
    public void A_UTF_16_declaration_over_UTF_8_is_incorrect_at_the_names_first_character()
    {
        Error(Utf16Declared).Should().Be("encoding specified in XML declaration is incorrect: line 1, column 30");
    }

    [Theory]
    [InlineData("utf-16le", "ISO-8859-1")]
    [InlineData("utf-16le", "UTF-8")]
    [InlineData("utf-16le", "UTF-16BE")]
    [InlineData("utf-16be", "UTF-16LE")]
    [InlineData("utf-8", "UTF-16LE")]
    public void A_declaration_whose_kind_disagrees_with_the_bytes_is_incorrect_at_its_name(
        string bytes,
        string declared)
    {
        var result = XmlBody.Convert(Encoding.GetEncoding(bytes).GetBytes(Declaring(declared, "Probe")));

        result.Should().Be(new MalformedXml("encoding specified in XML declaration is incorrect: line 1, column 30"));
    }

    [Theory]
    [InlineData(
        "<?xml version=\"1.0\"\r\n  encoding=\"UTF-16\"?><root/>",
        "encoding specified in XML declaration is incorrect: line 2, column 12")]
    [InlineData("<?xml version=\"1.0\"\nencoding=\"cp037\"?><root/>", "unknown encoding: line 2, column 10")]
    public void A_refusal_at_the_name_is_placed_on_the_line_the_name_stands_on(string xml, string error)
    {
        Error(xml).Should().Be(error);
    }

    [Theory]
    [InlineData("utf-16le", "ISO-8859-1", "encoding specified in XML declaration is incorrect")]
    [InlineData("utf-16le", "UTF-8", "encoding specified in XML declaration is incorrect")]
    [InlineData("utf-16le", "UTF-16BE", "encoding specified in XML declaration is incorrect")]
    [InlineData("utf-16be", "US-ASCII", "encoding specified in XML declaration is incorrect")]
    [InlineData("utf-8", "UTF-16", "encoding specified in XML declaration is incorrect")]
    [InlineData("utf-16le", "cp037", "unknown encoding")]
    [InlineData("utf-8", "cp037", "unknown encoding")]
    public void A_refusal_at_the_name_counts_a_byte_order_mark_before_it_as_a_column(
        string bytes,
        string declared,
        string error)
    {
        var encoding = Encoding.GetEncoding(bytes);

        var result = XmlBody.Convert([.. encoding.GetPreamble(), .. encoding.GetBytes(Declaring(declared, "Probe"))]);

        result.Should().Be(new MalformedXml($"{error}: line 1, column 31"));
    }

    [Theory]
    [InlineData("cp037")]
    [InlineData("cp864")]
    public void A_table_that_moves_a_character_expat_reads_as_syntax_is_expats_unknown_encoding_at_the_name(
        string declared)
    {
        Error(Declaring(declared, "Probe")).Should().Be("unknown encoding: line 1, column 30");
    }

    [Theory]
    [InlineData(false, false, "", 1, 91)]
    [InlineData(false, true, "", 1, 93)]
    [InlineData(true, false, "", 1, 90)]
    [InlineData(true, true, "", 1, 92)]
    [InlineData(false, false, "\n", 2, 0)]
    [InlineData(false, false, "\r\n", 2, 0)]
    [InlineData(false, false, "é", 1, 91)]
    public void An_8_bit_name_over_UTF_16_is_an_invalid_token_at_the_first_byte_00_after_the_declaration(
        bool bigEndian,
        bool byteOrderMark,
        string between,
        int line,
        int column)
    {
        var encoding = new UnicodeEncoding(bigEndian, byteOrderMark);
        var xml = $"<?xml version=\"1.0\" encoding=\"windows-1252\"?>{between}<r>x</r>";

        var result = XmlBody.Convert([.. encoding.GetPreamble(), .. encoding.GetBytes(xml)]);

        result.Should().Be(new MalformedXml($"not well-formed (invalid token): line {line}, column {column}"));
    }

    [Theory]
    [InlineData(false, false, 90)]
    [InlineData(false, true, 92)]
    [InlineData(true, false, 90)]
    public void An_8_bit_name_over_UTF_16_with_nothing_after_the_declaration_is_no_element_found_at_the_end(
        bool bigEndian,
        bool byteOrderMark,
        int column)
    {
        var encoding = new UnicodeEncoding(bigEndian, byteOrderMark);
        const string xml = "<?xml version=\"1.0\" encoding=\"windows-1252\"?>";

        var result = XmlBody.Convert([.. encoding.GetPreamble(), .. encoding.GetBytes(xml)]);

        result.Should().Be(new MalformedXml($"no element found: line 1, column {column}"));
    }

    [Theory]
    [InlineData("x-no-such", "unknown encoding: x-no-such")]
    [InlineData("utf-32", "multi-byte encodings are not supported")]
    public void A_name_Python_refuses_is_refused_with_Pythons_text_over_UTF_16_too(string declared, string error)
    {
        var xml = Declaring(declared, "Probe");

        var result = XmlBody.Convert([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(xml)]);

        result.Should().Be(new MalformedXml(error));
    }

    [Fact]
    public void A_bare_ampersand_is_an_invalid_token_at_the_character_after_it_counted_in_characters()
    {
        Error("<root><text>åäöåäö</text>&</root>").Should().Be("not well-formed (invalid token): line 1, column 26");
    }

    [Theory]
    [InlineData("<r>a]]>b</r>", "line 1, column 6")]
    [InlineData("<r>]]></r>", "line 1, column 5")]
    [InlineData("<r>a]]]>b</r>", "line 1, column 7")]
    [InlineData("<r>a\n]]>b</r>", "line 2, column 2")]
    [InlineData("<r><a/>]]><b/></r>", "line 1, column 9")]
    [InlineData("<r>å]]></r>", "line 1, column 6")]
    [InlineData("<r>]]>", "line 1, column 5")]
    public void The_end_of_a_CDATA_section_in_an_elements_content_is_an_invalid_token_at_its_greater_than_sign(
        string xml,
        string place)
    {
        Error(xml).Should().Be($"not well-formed (invalid token): {place}");
    }

    [Theory]
    [InlineData("<r><?XML x?></r>", "line 1, column 8")]
    [InlineData("<r><?Xml?></r>", "line 1, column 8")]
    [InlineData("<r><?xML?></r>", "line 1, column 8")]
    [InlineData("<r><?XML\nx?></r>", "line 1, column 8")]
    [InlineData("<r><?XML?", "line 1, column 8")]
    [InlineData("<?XML x?><r/>", "line 1, column 5")]
    [InlineData("<!DOCTYPE r [<?XML x?>]><r/>", "line 1, column 18")]
    public void A_processing_instruction_whose_target_is_xml_in_another_case_is_an_invalid_token_after_the_target(
        string xml,
        string place)
    {
        Error(xml).Should().Be($"not well-formed (invalid token): {place}");
    }

    [Fact]
    public void A_doctype_is_read()
    {
        var fields = Fields("<!DOCTYPE root><root><text>Probe YD1: a doctype alone.</text></root>");

        fields.Should().Be("""{"text":"Probe YD1: a doctype alone."}""");
    }

    [Fact]
    public void An_entity_declared_in_the_doctype_is_expanded_where_it_is_used()
    {
        var fields = Fields(
            "<!DOCTYPE root [<!ENTITY e \"abc\">]><root><to>sms:+46701740690</to>" +
            "<text>Probe YD3: an entity in sms_max_parts.</text><sms_max_parts>&e;</sms_max_parts></root>");

        fields.Should().Be(
            """{"to":"sms:+46701740690","text":"Probe YD3: an entity in sms_max_parts.","sms_max_parts":"abc"}""");
    }

    [Fact]
    public void An_entity_holding_elements_and_other_entities_is_expanded()
    {
        var fields = Fields(
            "<!DOCTYPE r [<!ENTITY e \"<t>a&f;b</t>\"><!ENTITY f \"c\"><!-- c --><?pi?>]><r>&e;</r>");

        fields.Should().Be("""{"t":"acb"}""");
    }

    [Theory]
    [InlineData(
        "<root><text>Probe YD4: an entity &e; with no declaration.</text></root>",
        "undefined entity: line 1, column 33")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"x\">]><r>&f;</r>", "undefined entity: line 1, column 33")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"x\">]>\n<r>\n<t>&f;</t></r>", "undefined entity: line 3, column 3")]
    [InlineData("<r><t>😀&e;</t></r>", "undefined entity: line 1, column 7")]
    public void An_entity_that_is_not_declared_is_undefined_at_its_reference(string xml, string error)
    {
        Error(xml).Should().Be(error);
    }

    [Theory]
    [InlineData("<r a=\"&e;\"><t>x</t></r>", "undefined entity: line 1, column 0")]
    [InlineData("<!DOCTYPE r [<!ENTITY e \"x\">]><r a=\"&f;\"><t>x</t></r>", "undefined entity: line 1, column 30")]
    [InlineData("<r><t b=\">\" a='&e;'>x</t></r>", "undefined entity: line 1, column 3")]
    public void An_entity_that_is_not_declared_in_an_attribute_is_undefined_at_its_elements_start(
        string xml,
        string error)
    {
        Error(xml).Should().Be(error);
    }

    [Fact]
    public void An_external_entity_is_never_fetched()
    {
        var fields = Fields(
            "<!DOCTYPE root [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><root><text>&x;</text></root>");

        fields.Should().Be("""{"text":""}""");
    }

    [Fact]
    public void Entities_expanding_past_ten_million_characters_are_refused()
    {
        var declarations = string.Concat(
            Enumerable
                .Range(1, 8)
                .Select(level => $"<!ENTITY a{level} \"{string.Concat(Enumerable.Repeat($"&a{level - 1};", 10))}\">"));
        var body = $"<!DOCTYPE r [<!ENTITY a0 \"aaaaaaaaaa\">{declarations}]><r><t>&a8;</t></r>";

        XmlBody.Convert(Encoding.UTF8.GetBytes(body)).Should().BeOfType<MalformedXml>();
    }

    [Theory]
    [InlineData("<root><to>a</root>", "line 1, column 13")]
    [InlineData("<r></a>", "line 1, column 5")]
    [InlineData("<r><a></b ></r>", "line 1, column 8")]
    [InlineData("<r><a></ab></r>", "line 1, column 8")]
    [InlineData("<r><ab></a></r>", "line 1, column 9")]
    [InlineData("<r><a></A></r>", "line 1, column 8")]
    [InlineData("<r>\n<a>\n  </b>\n</r>", "line 3, column 4")]
    [InlineData("<r><a></b\n></r>", "line 1, column 8")]
    [InlineData("<r>å😀<a></b></r>", "line 1, column 10")]
    [InlineData("<r><p:a xmlns:p=\"u\"></q:a></r>", "line 1, column 22")]
    [InlineData("<r xmlns:p=\"u\" xmlns:q=\"u\"><p:a></q:a></r>", "line 1, column 34")]
    [InlineData("<r><a></b>", "line 1, column 8")]
    [InlineData("<r><a></b>&undefined;</r>", "line 1, column 8")]
    public void An_end_tag_that_does_not_match_its_start_tag_is_a_mismatched_tag_at_its_name(string xml, string place)
    {
        Error(xml).Should().Be($"mismatched tag: {place}");
    }

    [Theory]
    [InlineData("<r><a></b x></r>", 10)]
    [InlineData("<r><a></b/></r>", 9)]
    [InlineData("<r><a></b\u0001></r>", 9)]
    public void An_end_tag_that_does_not_match_is_first_an_invalid_token_where_expat_stops_reading_it(
        string xml,
        int column)
    {
        Error(xml).Should().Be($"not well-formed (invalid token): line 1, column {column}");
    }

    [Theory]
    [InlineData("<r><a x=\"1\" x=\"2\"/></r>", "line 1, column 12")]
    [InlineData("<r x=\"1\" x=\"2\"/>", "line 1, column 9")]
    [InlineData("<r><a x=\"1\" y=\"2\" x=\"3\"/></r>", "line 1, column 18")]
    [InlineData("<r><a x=\"1\" x=\"2\" x=\"3\"/></r>", "line 1, column 12")]
    [InlineData("<r><a x=\"1\"\n   x=\"2\"/></r>", "line 2, column 3")]
    [InlineData("<r><a x=\"1\" x=\"2\"></r>", "line 1, column 12")]
    [InlineData("<r><a xmlns:p=\"u\" xmlns:p=\"v\"/></r>", "line 1, column 18")]
    [InlineData("<r><a xml:lang=\"a\" xml:lang=\"b\"/></r>", "line 1, column 19")]
    [InlineData("<r><a p:x=\"1\" p:x=\"2\"/></r>", "line 1, column 14")]
    [InlineData("<r><a x=\"1\" x=\"&e;\"/></r>", "line 1, column 12")]
    public void An_attribute_named_as_one_before_it_in_its_tag_is_a_duplicate_attribute_at_its_name(
        string xml,
        string place)
    {
        Error(xml).Should().Be($"duplicate attribute: {place}");
    }

    [Theory]
    [InlineData("<r xmlns:p=\"u\" xmlns:q=\"u\"><a p:x=\"1\" q:x=\"2\"/></r>", "line 1, column 27")]
    [InlineData("<r xmlns:p=\"u\"><a xmlns:q=\"u\" p:x=\"1\" q:x=\"2\"/></r>", "line 1, column 15")]
    [InlineData("<r xmlns:p=\"u\"><a xmlns:q=\"&#117;\" p:x=\"1\" q:x=\"2\"/></r>", "line 1, column 15")]
    [InlineData("<r xmlns:p=\"u\"><a xmlns:p=\"v\" xmlns:q=\"v\" p:x=\"1\" q:x=\"2\"/></r>", "line 1, column 15")]
    [InlineData("<r xmlns:p=\"u\" xmlns:q=\"u\">\n  <a\n    p:x=\"1\"\n    q:x=\"2\"/></r>", "line 2, column 2")]
    [InlineData("<r xmlns:p=\"u\" xmlns:q=\"u\" p:x=\"1\" q:x=\"2\"/>", "line 1, column 0")]
    [InlineData("<r xmlns:p=\"u\" xmlns:q=\"u\"><a q:x=\"1\" p:x=\"2\" z:y=\"3\"/></r>", "line 1, column 27")]
    [InlineData("<r xmlns:p=\"u\" xmlns:q=\"u\"><z:a p:x=\"1\" q:x=\"2\"/></r>", "line 1, column 27")]
    [InlineData("<r xmlns:p=\"u\" xmlns:q=\"u\"><a p:x=\"1\" q:x=\"2\">", "line 1, column 27")]
    public void Two_attributes_of_one_name_in_one_namespace_are_a_duplicate_attribute_at_their_tags_start(
        string xml,
        string place)
    {
        Error(xml).Should().Be($"duplicate attribute: {place}");
    }

    [Fact]
    public void A_prefix_that_is_not_declared_on_an_attribute_before_a_duplicate_is_unbound()
    {
        var error = Error("<r xmlns:p=\"u\" xmlns:q=\"u\"><a z:y=\"0\" p:x=\"1\" q:x=\"2\"/></r>");

        error.Should().Be("unbound prefix: line 1, column 27");
    }

    [Theory]
    [InlineData("<r xmlns:p=\"u\"><a p:x=\"1\" x=\"2\"/></r>")]
    [InlineData("<r xmlns=\"u\" xmlns:p=\"u\"><a p:x=\"1\" x=\"2\"/></r>")]
    public void An_attribute_without_a_prefix_is_in_no_namespace(string xml)
    {
        Fields(xml).Should().Be("""{"a":""}""");
    }

    [Theory]
    [InlineData("<r><a x=\"1\" x=\"2\" !/></r>", 18)]
    [InlineData("<r><a x=\"1\" x=\"2\"y=\"3\"/></r>", 17)]
    [InlineData("<r xmlns:p=\"u\" xmlns:q=\"u\"><a p:x=\"1\" q:x=\"2\" !/></r>", 46)]
    public void A_tag_with_a_duplicate_attribute_is_first_an_invalid_token_where_expat_stops_reading_it(
        string xml,
        int column)
    {
        Error(xml).Should().Be($"not well-formed (invalid token): line 1, column {column}");
    }

    [Theory]
    [InlineData("<r><a></a x></r>")]
    public void Other_xml_that_is_not_well_formed_is_an_invalid_token(string xml)
    {
        Error(xml).Should().MatchRegex(@"^not well-formed \(invalid token\): line 1, column \d+$");
    }

    /// <summary>A send whose declaration names the encoding, its <c>text</c> holding the text given.</summary>
    internal static string Declaring(string encoding, string text) =>
        $"<?xml version=\"1.0\" encoding=\"{encoding}\"?><root><to>sms:+46701740605</to><text>{text}</text></root>";

    internal static Encoding CodePage(int codePage) => CodePagesEncodingProvider.Instance.GetEncoding(codePage)!;

    /// <summary>A send in ASCII declaring the encoding, its <c>text</c> holding the bytes given.</summary>
    private static byte[] Declaring(string encoding, byte[] text) =>
    [
        .. Encoding.ASCII.GetBytes(
            $"<?xml version=\"1.0\" encoding=\"{encoding}\"?><root><to>sms:+46701740605</to><text>"),
        .. text,
        .. "</text></root>"u8,
    ];

    private static ConvertedXml Converted(byte[] body) => XmlBody.Convert(body).Should().BeOfType<ConvertedXml>().Which;

    private static string Fields(string xml) => Converted(Encoding.UTF8.GetBytes(xml)).Fields.GetRawText();

    private static string? Text(string xml) =>
        Converted(Encoding.UTF8.GetBytes(xml)).Fields.GetProperty("text").GetString();

    /// <summary>Elements named <c>a</c>, each inside the one before, the innermost holding <c>x</c>.</summary>
    private static string Nested(int depth) =>
        string.Concat(Enumerable.Repeat("<a>", depth)) + "x" + string.Concat(Enumerable.Repeat("</a>", depth));

    private static string Error(string xml) =>
        XmlBody.Convert(Encoding.UTF8.GetBytes(xml)).Should().BeOfType<MalformedXml>().Which.Error;
}
