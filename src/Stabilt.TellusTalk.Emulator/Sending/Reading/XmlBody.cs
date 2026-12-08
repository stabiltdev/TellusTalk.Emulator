using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>
/// An XML send body as K8 reads one. K8 parses it with Python's expat into the structure its JSON path reads, so a body
/// that is not well-formed is answered with expat's error, whose lines count from 1 and columns from 0.
/// </summary>
internal static partial class XmlBody
{
    private const string NoElementFound = "no element found";
    private const string UnboundPrefix = "unbound prefix";
    private const string InvalidToken = "not well-formed (invalid token)";
    private const string UndefinedEntityError = "undefined entity";
    private const string MismatchedTag = "mismatched tag";
    private const string DuplicateAttribute = "duplicate attribute";
    private const string XmlnsPrefix = "xmlns:";

    /// <summary>XML binds the prefix <c>xml</c> in every document, without a declaration.</summary>
    private static readonly IReadOnlyDictionary<string, string> DocumentScope =
        new Dictionary<string, string>(StringComparer.Ordinal) { ["xml"] = "http://www.w3.org/XML/1998/namespace" };

    /// <summary>
    /// The four-byte starts of a UCS-4 body, a byte order mark or a <c>&lt;</c> in each of UCS-4's four byte orders,
    /// with the column of the U+0000 expat meets first. Expat reads each as UTF-16, so it meets one after a byte order
    /// mark or a <c>&lt;</c>, the mark counted, and at once where the body starts <c>00 00</c>. The reader names the
    /// <c>&lt;</c> before a U+0000, and the text it is given has no byte order mark, so such a body is answered before
    /// it is decoded.
    /// </summary>
    private static readonly (byte[] Start, int Column)[] Ucs4Starts =
    [
        ([0x00, 0x00, 0xFE, 0xFF], 0),
        ([0xFF, 0xFE, 0x00, 0x00], 1),
        ([0x00, 0x00, 0xFF, 0xFE], 0),
        ([0xFE, 0xFF, 0x00, 0x00], 1),
        ([0x00, 0x00, 0x00, 0x3C], 0),
        ([0x3C, 0x00, 0x00, 0x00], 1),
        ([0x00, 0x00, 0x3C, 0x00], 0),
        ([0x00, 0x3C, 0x00, 0x00], 1),
    ];

    /// <summary>The writer stops at the depth a JSON body is read to.</summary>
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        MaxDepth = SendRequestReader.MaxDepth,
    };

    public static XmlConversion Convert(byte[] body)
    {
        foreach (var (start, column) in Ucs4Starts)
        {
            if (body.AsSpan().StartsWith(start))
            {
                return Malformed(InvalidToken, 1, column);
            }
        }

        return ReadInItsEncoding(body);
    }

    /// <summary>
    /// The reader is given text, so an encoding a declaration names never changes how it reads. The text is the body
    /// without its byte order mark, if it was <paramref name="marked"/> with one, and the body's
    /// <paramref name="ending"/> tells how the stand-in for an undecodable byte at its end came about.
    /// </summary>
    private static XmlConversion Parse(string text, bool marked, Ending ending)
    {
        using var input = new BodyReader(text);

        // The reader reads as it is made, so it is made where a failure to read is caught; and disposing it closes the
        // input, whose end the catch still reads.
        XmlTextReader? reader = null;
        var document = new Element(null, DocumentScope);
        var open = new Stack<Element>();
        open.Push(document);
        int? rootEnd = null;
        try
        {
            reader = Reader(input);
            while (reader.Read())
            {
                rootEnd ??= RootEnd(reader, text, open.Count);
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        if (Open(reader, open) is { } refused)
                        {
                            var column = ColumnInCharacters(text, refused.Line, refused.Column);

                            return Malformed(refused.Error, refused.Line, column, marked);
                        }

                        break;
                    case XmlNodeType.Text
                        or XmlNodeType.CDATA
                        or XmlNodeType.Whitespace
                        or XmlNodeType.SignificantWhitespace:
                        open.Peek().Text.Append(reader.Value);
                        break;
                    case XmlNodeType.EndElement:
                        open.Pop();
                        break;
                }
            }
        }
        catch (XmlException exception)
        {
            var stop = NearTheEnd(text, exception, ending, rootEnd) ?? FaultAt(text, exception, open.Peek().Name);

            return stop is var (error, index)
                ? At(error, text, index, marked)
                : AtFault(text, exception, input.Ended, marked);
        }
        finally
        {
            reader?.Dispose();
        }

        // The reader throws on a document without a root element, so the document holds exactly one.
        return new ConvertedXml(Fields(document.Children[0].Element), text);
    }

    /// <summary>
    /// Where the root element ends, when the reader is on its end, with the elements open at the given depth, the
    /// document counted: after an empty root's start tag, or after the root's end tag. The reader names an element's
    /// name, and moves on to its attributes as the element is opened.
    /// </summary>
    private static int? RootEnd(XmlTextReader reader, string text, int depth) => reader.NodeType switch
    {
        XmlNodeType.Element when depth == 1 && reader.IsEmptyElement =>
            StartTagEnd(text, Offset(text, reader.LineNumber, reader.LinePosition - 1)),
        XmlNodeType.EndElement when depth == 2 =>
            text.IndexOf('>', Offset(text, reader.LineNumber, reader.LinePosition), StringComparison.Ordinal) + 1,
        _ => null,
    };

    private static XmlTextReader Reader(TextReader input) =>
        new(input)
        {
            Namespaces = false,

            // Unless it normalizes, the reader keeps a CR LF in text and takes a reference such as &#0;, which expat
            // folds and refuses.
            Normalization = true,

            // Expanding, the reader refuses a reference to an entity no DTD declares, as expat does; otherwise a
            // reference in an attribute's value goes unnoticed.
            EntityHandling = EntityHandling.ExpandEntities,

            // Expat reads a doctype's internal subset and fetches nothing. Without a resolver the reader fetches
            // nothing either, and reads an external entity as empty. It stops expanding entities at ten million
            // characters.
            DtdProcessing = DtdProcessing.Parse,
            XmlResolver = null,
            WhitespaceHandling = WhitespaceHandling.All,
        };

    /// <summary>
    /// Adds the element the reader is on to its parent, and opens it unless it is empty, or gives what expat refuses
    /// its start tag for and where, in the reader's UTF-16 code units. Namespaces are off in the reader so that a name
    /// keeps its prefix, which is checked here as expat checks it.
    /// </summary>
    private static (string Error, int Line, int Column)? Open(XmlTextReader reader, Stack<Element> open)
    {
        // Expat names the 0-based column of the start tag's '<', for an attribute's prefix too; the reader names the
        // 1-based column of the element's name, and moves on to the attributes.
        var line = reader.LineNumber;
        var column = reader.LinePosition - 2;
        var name = reader.Name;
        var empty = reader.IsEmptyElement;
        var parent = open.Peek();
        var (prefixes, error) = Scope(reader, name, parent.Prefixes);
        if (error is not null)
        {
            return (error, line, column);
        }

        var element = new Element(name, prefixes);
        parent.Children.Add((name[(name.LastIndexOf(':', StringComparison.Ordinal) + 1)..], element));
        if (!empty)
        {
            open.Push(element);
        }

        return null;
    }

    /// <summary>
    /// The prefixes in scope inside the element, those it declares itself included, each with the namespace it is
    /// bound to, and what expat refuses the start tag for, if anything: a prefix outside them, or two attributes of one
    /// local name in one namespace. Expat binds the element's declarations first, then reads its attributes in order,
    /// and its name last. An attribute without a prefix is in no namespace.
    /// </summary>
    private static (IReadOnlyDictionary<string, string> Prefixes, string? Error) Scope(
        XmlTextReader reader,
        string name,
        IReadOnlyDictionary<string, string> outer)
    {
        List<string> attributes = [];
        Dictionary<string, string>? declared = null;
        while (reader.MoveToNextAttribute())
        {
            if (reader.Name.StartsWith(XmlnsPrefix, StringComparison.Ordinal))
            {
                declared ??= new Dictionary<string, string>(outer, StringComparer.Ordinal);
                declared[reader.Name[XmlnsPrefix.Length..]] = reader.Value;
            }
            else
            {
                attributes.Add(reader.Name);
            }
        }

        var scope = declared ?? outer;
        HashSet<(string Namespace, string LocalName)> expanded = [];
        foreach (var attribute in attributes)
        {
            var colon = attribute.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0)
            {
                continue;
            }

            if (!scope.TryGetValue(attribute[..colon], out var space))
            {
                return (scope, UnboundPrefix);
            }

            if (!expanded.Add((space, attribute[(colon + 1)..])))
            {
                return (scope, DuplicateAttribute);
            }
        }

        return (scope, IsBound(name, scope) ? null : UnboundPrefix);
    }

    private static bool IsBound(string name, IReadOnlyDictionary<string, string> scope)
    {
        var colon = name.IndexOf(':', StringComparison.Ordinal);

        return colon < 0 || scope.ContainsKey(name[..colon]);
    }

    private static JsonElement Fields(Element root)
    {
        var buffer = new ArrayBufferWriter<byte>();
        try
        {
            using var writer = new Utf8JsonWriter(buffer, WriterOptions);
            WriteObject(writer, root);
        }
        catch (InvalidOperationException)
        {
            // Nested deeper than the writer goes, the fields are an empty object, as a JSON body that deep is read.
            return JsonElement.Parse("{}");
        }

        using var json = JsonDocument.Parse(buffer.WrittenMemory);

        return json.RootElement.Clone();
    }

    /// <summary>
    /// The children by name, each name at its first place as a Python dict keeps a key; a name that occurs more than
    /// once is a list of its values.
    /// </summary>
    private static void WriteObject(Utf8JsonWriter writer, Element element)
    {
        writer.WriteStartObject();
        foreach (var group in element.Children.GroupBy(child => child.Name, StringComparer.Ordinal))
        {
            writer.WritePropertyName(group.Key);
            var values = group
                .Select(child => child.Element)
                .ToList();

            if (values.Count == 1)
            {
                Write(writer, values[0]);
            }
            else
            {
                writer.WriteStartArray();
                foreach (var value in values)
                {
                    Write(writer, value);
                }

                writer.WriteEndArray();
            }
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// <see cref="string.Trim()"/> removes what Python's <c>str.strip()</c> does of every character XML allows.
    /// </summary>
    private static void Write(Utf8JsonWriter writer, Element element)
    {
        if (element.Children.Count > 0)
        {
            WriteObject(writer, element);
        }
        else
        {
            writer.WriteStringValue(element.Text.ToString().Trim());
        }
    }

    /// <summary>
    /// Where expat stops in a body the reader refused near its end. Once the reader read the root element to its end,
    /// what it refused follows the root. Otherwise it is the token or content the body ends inside, when the reader
    /// read the body to where that begins; the reader names no place for a body without a root element.
    /// </summary>
    private static (string Error, int Index)? NearTheEnd(
        string text,
        XmlException exception,
        Ending ending,
        int? rootEnd)
    {
        if (rootEnd is { } end)
        {
            return AfterRoot(text, end, ending);
        }

        if (Unfinished(text, ending) is not var (error, index, from))
        {
            return null;
        }

        var place = exception.LineNumber == 0
            ? text.Length
            : Offset(text, exception.LineNumber, exception.LinePosition);

        return place >= from ? (error, index) : null;
    }

    /// <summary>
    /// What expat refuses at a fault the reader names, and where, when that is not an invalid token at the reader's
    /// place, given the name of the innermost open element, if any. Expat reads <c>]]&gt;</c> in an element's content
    /// as one invalid token, which it names at the <c>&gt;</c>, and refuses a processing instruction whose target is
    /// xml in another case after the target. The reader refuses an end tag whose name is not the open element's at the
    /// name; expat refuses it there as a mismatched tag, once it has read the end tag as a token, and otherwise where
    /// the token goes wrong. A repeated attribute is a duplicate attribute.
    /// </summary>
    private static (string Error, int Index)? FaultAt(string text, XmlException exception, string? element)
    {
        if (exception.LineNumber == 0)
        {
            return null;
        }

        var place = Offset(text, exception.LineNumber, exception.LinePosition);
        if (element is not null && text.AsSpan(place).StartsWith("]]>", StringComparison.Ordinal))
        {
            return (InvalidToken, place + 2);
        }

        if (place >= 2 && text.AsSpan(place - 2).StartsWith("<?", StringComparison.Ordinal))
        {
            var end = NameEnd(text, place);
            var target = text.AsSpan(place, end - place);
            if (target.Equals("xml", StringComparison.OrdinalIgnoreCase) && target is not "xml")
            {
                return (InvalidToken, end);
            }
        }

        if (element is not null
            && place >= 2
            && text.AsSpan(place - 2).StartsWith("</", StringComparison.Ordinal)
            && XmlConvert.IsStartNCNameChar(text[place]))
        {
            var name = QualifiedNameEnd(text, place + 1);
            var end = SkipSpace(text, name);
            if (end < text.Length && text[end] != '>')
            {
                return (InvalidToken, end);
            }

            if (end < text.Length && !text.AsSpan(place, name - place).SequenceEqual(element))
            {
                return (MismatchedTag, place);
            }
        }

        return RepeatedAttribute(text, place) is { } repeated ? (DuplicateAttribute, repeated) : null;
    }

    /// <summary>
    /// The first attribute whose name as written repeats an earlier one's in the start tag the reader refused at the
    /// place, when the place is that name, or a reference to an entity in the value of it or of a later attribute. The
    /// reader reads every value in a tag before it compares the names; expat compares each name before it reads its
    /// value.
    /// </summary>
    private static int? RepeatedAttribute(string text, int place)
    {
        if (place == text.Length)
        {
            return null;
        }

        if (place >= 1 && text[place - 1] == '&' && XmlConvert.IsStartNCNameChar(text[place]))
        {
            return StartTagAround(text, place - 1) is { } tag ? FirstRepeated(text, tag, place) : null;
        }

        var start = text.LastIndexOf('<', place, StringComparison.Ordinal);

        return start >= 0 && FirstRepeated(text, start, place + 1) == place ? place : null;
    }

    /// <summary>
    /// The first attribute of the start tag at the index that repeats the name of one before it, among those that
    /// begin before the end.
    /// </summary>
    private static int? FirstRepeated(string text, int tag, int end)
    {
        HashSet<string> names = new(StringComparer.Ordinal);
        var at = QualifiedNameEnd(text, tag + 1);
        while (true)
        {
            at = SkipSpace(text, at);
            if (at >= end || at >= text.Length || !XmlConvert.IsStartNCNameChar(text[at]))
            {
                return null;
            }

            if (!names.Add(text[at..QualifiedNameEnd(text, at + 1)]))
            {
                return at;
            }

            at = Attribute(text, at, Ending.Whole);
            if (at < 0)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Expat names the body's end when the document stops short, and the reader names that place too. The reader names
    /// no place for a missing root, found at the body's end, or for entities expanded past its limit, which is put at
    /// the body's start, a choice no answer of K8's was seen to confirm.
    /// </summary>
    private static MalformedXml AtFault(string text, XmlException exception, bool ended, bool marked)
    {
        var (line, column) = End(text);
        if (exception.LineNumber == 0)
        {
            return ended ? Malformed(NoElementFound, line, column, marked) : Malformed(InvalidToken, 1, 0, marked);
        }

        if (UndefinedEntity(text, Offset(text, exception.LineNumber, exception.LinePosition)) is { } reference)
        {
            return At(UndefinedEntityError, text, reference, marked);
        }

        var place = ColumnInCharacters(text, exception.LineNumber, exception.LinePosition - 1);

        return exception.LineNumber == line && place == column
            ? Malformed(NoElementFound, line, column, marked)
            : Malformed(InvalidToken, exception.LineNumber, place, marked);
    }

    /// <summary>The line the text ends on, and the characters on it.</summary>
    private static (int Line, int Column) End(string text)
    {
        var starts = LineStarts(text);

        return (starts.Count, CountCharacters(text.AsSpan(starts[^1])));
    }

    /// <summary>
    /// The reader counts a column in UTF-16 code units and expat in characters, so a surrogate pair before the place
    /// on its line counts as one.
    /// </summary>
    private static int ColumnInCharacters(string text, int line, int column)
    {
        var starts = LineStarts(text);
        var start = starts[Math.Min(line, starts.Count) - 1];
        var before = text.AsSpan(start, Math.Min(column, text.Length - start));

        return column - before.Length + CountCharacters(before);
    }

    /// <summary>The index in the text of a place the reader names, on a line and at a 1-based position.</summary>
    private static int Offset(string text, int line, int position)
    {
        var starts = LineStarts(text);

        return Math.Min(starts[Math.Min(line, starts.Count) - 1] + position - 1, text.Length);
    }

    private static int CountCharacters(ReadOnlySpan<char> text)
    {
        var pairs = 0;
        for (var index = 1; index < text.Length; index++)
        {
            if (char.IsSurrogatePair(text[index - 1], text[index]))
            {
                pairs++;
                index++;
            }
        }

        return text.Length - pairs;
    }

    /// <summary>Where each line of the text starts, a CR LF, a CR or a LF ending the line before it.</summary>
    private static List<int> LineStarts(string text)
    {
        List<int> starts = [0];
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
            {
                index++;
            }

            if (text[index] is '\r' or '\n')
            {
                starts.Add(index + 1);
            }
        }

        return starts;
    }

    private static MalformedXml Malformed(string error, int line, int column) =>
        new(string.Create(CultureInfo.InvariantCulture, $"{error}: line {line}, column {column}"));

    /// <summary>The error at an index into the text.</summary>
    private static MalformedXml At(string error, string text, int index, bool marked)
    {
        var (line, column) = End(text[..index]);

        return Malformed(error, line, column, marked);
    }

    /// <summary>
    /// A place in the text of a body that was <paramref name="marked"/> with a byte order mark, which expat counts as a
    /// column of the first line.
    /// </summary>
    private static MalformedXml Malformed(string error, int line, int column, bool marked) =>
        Malformed(error, line, marked && line == 1 ? column + 1 : column);

    /// <summary>
    /// An element as it is read, by its name with its prefix; the document is an element without a name.
    /// </summary>
    private sealed class Element(string? name, IReadOnlyDictionary<string, string> prefixes)
    {
        public string? Name { get; } = name;

        public IReadOnlyDictionary<string, string> Prefixes { get; } = prefixes;

        public List<(string Name, Element Element)> Children { get; } = [];

        public StringBuilder Text { get; } = new();
    }

    /// <summary>The body's text, telling whether the reader has asked it for more than it holds.</summary>
    private sealed class BodyReader(string text) : StringReader(text)
    {
        public bool Ended { get; private set; }

        public override int Read(char[] buffer, int index, int count)
        {
            var read = base.Read(buffer, index, count);
            Ended |= count > 0 && read == 0;

            return read;
        }

        public override int Read(Span<char> buffer)
        {
            var read = base.Read(buffer);
            Ended |= !buffer.IsEmpty && read == 0;

            return read;
        }
    }
}

internal abstract record XmlConversion;

/// <summary>
/// The fields K8 reads from the body, as a JSON object that outlives any document, and the body decoded in the
/// encoding the parser used, without a byte order mark.
/// </summary>
internal sealed record ConvertedXml(JsonElement Fields, string Text) : XmlConversion;

/// <summary>A body that is not well-formed, with the error expat gives for it.</summary>
internal sealed record MalformedXml(string Error) : XmlConversion;
