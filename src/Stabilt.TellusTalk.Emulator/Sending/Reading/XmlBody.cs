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
internal static class XmlBody
{
    private const string NoElementFound = "no element found";
    private const string UnboundPrefix = "unbound prefix";
    private const string InvalidToken = "not well-formed (invalid token)";
    private const string XmlnsPrefix = "xmlns:";

    /// <summary>XML binds the prefix <c>xml</c> in every document, without a declaration.</summary>
    private static readonly IReadOnlySet<string> DocumentScope = new HashSet<string>(StringComparer.Ordinal) { "xml" };

    /// <summary>
    /// The code pages of the encodings expat reads itself. The reader also reads UTF-32 under a declaration, which
    /// expat does not, so such a body is answered as not well-formed.
    /// </summary>
    private static readonly HashSet<int> ExpatsEncodings =
    [
        Encoding.UTF8.CodePage,
        Encoding.Unicode.CodePage,
        Encoding.BigEndianUnicode.CodePage,
        Encoding.Latin1.CodePage,
        Encoding.ASCII.CodePage,
    ];

    /// <summary>
    /// The four-byte starts of a UCS-4 body that the emulator refuses before the reader sees it: a byte order mark or
    /// a <c>&lt;</c>, in each of UCS-4's four byte orders. Each holds U+0000 in every encoding expat reads, so none
    /// starts a well-formed body.
    /// </summary>
    private static readonly byte[][] Ucs4Starts =
    [
        [0x00, 0x00, 0xFE, 0xFF],
        [0xFF, 0xFE, 0x00, 0x00],
        [0x00, 0x00, 0xFF, 0xFE],
        [0xFE, 0xFF, 0x00, 0x00],
        [0x00, 0x00, 0x00, 0x3C],
        [0x3C, 0x00, 0x00, 0x00],
        [0x00, 0x00, 0x3C, 0x00],
        [0x00, 0x3C, 0x00, 0x00],
    ];

    /// <summary>The writer stops at the depth a JSON body is read to.</summary>
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        MaxDepth = SendRequestReader.MaxDepth,
    };

    public static XmlConversion Convert(byte[] body)
    {
        // System.Xml's UCS-4 decoder can throw on the reader's first read, so such a body never reaches the reader.
        if (Ucs4Starts.Any(start => body.AsSpan().StartsWith(start)))
        {
            return Malformed(InvalidToken, 1, 0);
        }

        return Parse(body);
    }

    private static XmlConversion Parse(byte[] body)
    {
        using var stream = new BodyStream(body);

        // The constructor decodes the body's first bytes, so it fails as reading does; and disposing the reader closes
        // the stream, which the catch still reads.
        XmlTextReader? reader = null;
        Encoding? encoding = null;
        var document = new Element(DocumentScope);
        var open = new Stack<Element>();
        open.Push(document);
        try
        {
            reader = Reader(stream);
            while (reader.Read())
            {
                // The reader names its encoding only while it reads, not once it has ended or failed.
                encoding ??= reader.Encoding!;
                if (!ExpatsEncodings.Contains(encoding.CodePage) || DeclaresUcs4(reader))
                {
                    return Malformed(InvalidToken, 1, 0);
                }

                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        if (Open(reader, open) is { } unbound)
                        {
                            var text = Decode(body, encoding, DecoderFallback.ReplacementFallback);
                            var column = ColumnInCharacters(text, unbound.Line, unbound.Column);

                            return Malformed(UnboundPrefix, unbound.Line, column);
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
            return AtFault(body, encoding, exception, stream.Ended);
        }
        finally
        {
            reader?.Dispose();
        }

        // The reader throws on a document without a root element, so the document holds exactly one.
        return Converted(body, encoding!, document.Children[0].Element);
    }

    /// <summary>
    /// System.Xml keeps the bytes' encoding under a declaration of <c>ucs-4</c>, so the reader names an encoding
    /// expat reads for a body that names one it does not.
    /// </summary>
    private static bool DeclaresUcs4(XmlTextReader reader) =>
        reader.NodeType == XmlNodeType.XmlDeclaration
        && string.Equals(reader.GetAttribute("encoding"), "ucs-4", StringComparison.OrdinalIgnoreCase);

    private static XmlTextReader Reader(Stream stream) =>
        new(stream)
        {
            Namespaces = false,

            // Unless it normalizes, the reader keeps a CR LF in text and takes a reference such as &#0;, which expat
            // folds and refuses.
            Normalization = true,

            // Without a DTD no entity is declared. Expanding, the reader refuses every reference to one, as expat
            // does; otherwise a reference in an attribute's value goes unnoticed.
            EntityHandling = EntityHandling.ExpandEntities,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            WhitespaceHandling = WhitespaceHandling.All,
        };

    /// <summary>
    /// The reader leaves undecoded a byte that ends the body partway through a character, which expat refuses, so the
    /// text is decoded strictly, and a byte that does not decode is an invalid token where it stands.
    /// </summary>
    private static XmlConversion Converted(byte[] body, Encoding encoding, Element root)
    {
        try
        {
            return new ConvertedXml(Fields(root), Decode(body, encoding, DecoderFallback.ExceptionFallback));
        }
        catch (DecoderFallbackException exception)
        {
            var (line, column) = End(encoding.GetString(Content(body, encoding)[..exception.Index]));

            return Malformed(InvalidToken, line, column);
        }
    }

    /// <summary>
    /// Adds the element the reader is on to its parent, and opens it unless it is empty, or gives the place of an
    /// unbound prefix in the reader's UTF-16 code units. Namespaces are off in the reader so that a name keeps its
    /// prefix, which is checked here as expat checks it.
    /// </summary>
    private static (int Line, int Column)? Open(XmlTextReader reader, Stack<Element> open)
    {
        // Expat names the 0-based column of the start tag's '<', for an attribute's prefix too; the reader names the
        // 1-based column of the element's name, and moves on to the attributes.
        var line = reader.LineNumber;
        var column = reader.LinePosition - 2;
        var name = reader.Name;
        var empty = reader.IsEmptyElement;
        var parent = open.Peek();
        if (Scope(reader, name, parent.Prefixes) is not { } prefixes)
        {
            return (line, column);
        }

        var element = new Element(prefixes);
        parent.Children.Add((name[(name.LastIndexOf(':', StringComparison.Ordinal) + 1)..], element));
        if (!empty)
        {
            open.Push(element);
        }

        return null;
    }

    /// <summary>
    /// The prefixes in scope inside the element, those it declares itself included, or null when its name or an
    /// attribute's has a prefix outside them.
    /// </summary>
    private static IReadOnlySet<string>? Scope(XmlTextReader reader, string name, IReadOnlySet<string> outer)
    {
        List<string> names = [name];
        HashSet<string>? declared = null;
        while (reader.MoveToNextAttribute())
        {
            if (reader.Name.StartsWith(XmlnsPrefix, StringComparison.Ordinal))
            {
                declared ??= new HashSet<string>(outer, StringComparer.Ordinal);
                declared.Add(reader.Name[XmlnsPrefix.Length..]);
            }
            else
            {
                names.Add(reader.Name);
            }
        }

        var scope = declared ?? outer;

        return names.TrueForAll(item => IsBound(item, scope)) ? scope : null;
    }

    private static bool IsBound(string name, IReadOnlySet<string> scope)
    {
        var colon = name.IndexOf(':', StringComparison.Ordinal);

        return colon < 0 || scope.Contains(name[..colon]);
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
    /// Expat names the body's end when the document stops short, and the reader names that place too. The reader names
    /// no place for a missing root, a DTD, or a UTF-16 declaration without a byte order mark, and only a missing root
    /// is found at the body's end. The others sit before the root, so they are put at the body's start, a choice no
    /// answer of K8's was seen to confirm.
    /// </summary>
    private static MalformedXml AtFault(byte[] body, Encoding? encoding, XmlException exception, bool ended)
    {
        // The reader's UTF-8 throws on an invalid byte, which may be what stopped it, so this decoding replaces one.
        var text = Decode(body, encoding, DecoderFallback.ReplacementFallback);
        var (line, column) = End(text);
        if (exception.LineNumber == 0)
        {
            return ended ? Malformed(NoElementFound, line, column) : Malformed(InvalidToken, 1, 0);
        }

        var place = ColumnInCharacters(text, exception.LineNumber, exception.LinePosition - 1);

        return exception.LineNumber == line && place == column
            ? Malformed(NoElementFound, line, column)
            : Malformed(InvalidToken, exception.LineNumber, place);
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

    /// <summary>
    /// The body without the encoding's byte order mark, decoded with the fallback given; UTF-8 when the reader had no
    /// encoding yet.
    /// </summary>
    private static string Decode(byte[] body, Encoding? encoding, DecoderFallback fallback)
    {
        var decoding = (Encoding)(encoding ?? Encoding.UTF8).Clone();
        decoding.DecoderFallback = fallback;

        return decoding.GetString(Content(body, decoding));
    }

    private static ReadOnlySpan<byte> Content(byte[] body, Encoding encoding) =>
        body.AsSpan().StartsWith(encoding.Preamble) ? body.AsSpan(encoding.Preamble.Length) : body;

    private static MalformedXml Malformed(string error, int line, int column) =>
        new(string.Create(CultureInfo.InvariantCulture, $"{error}: line {line}, column {column}"));

    private sealed class Element(IReadOnlySet<string> prefixes)
    {
        public IReadOnlySet<string> Prefixes { get; } = prefixes;

        public List<(string Name, Element Element)> Children { get; } = [];

        public StringBuilder Text { get; } = new();
    }

    /// <summary>
    /// The body, telling whether the reader has come to its end: asked for more than it holds, or found it empty. The
    /// reader sizes its buffer by the stream's length, so it asks an empty one for nothing.
    /// </summary>
    private sealed class BodyStream(byte[] body) : MemoryStream(body)
    {
        private bool _readPastEnd;

        public bool Ended => _readPastEnd || Length == 0;

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, count);
            _readPastEnd |= count > 0 && read == 0;

            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            var read = base.Read(buffer);
            _readPastEnd |= !buffer.IsEmpty && read == 0;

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
