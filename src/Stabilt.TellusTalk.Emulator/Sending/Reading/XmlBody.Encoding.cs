using System.Text;
using System.Text.RegularExpressions;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>
/// The encoding K8 reads an XML body in. Expat takes one from the body's first bytes and reads its own encodings
/// itself. pyexpat hands any other name a declaration gives to Python's codec of that name, asks it to decode the 256
/// byte values, and reads the body a byte at a time by what it gave.
/// </summary>
internal static partial class XmlBody
{
    /// <summary>
    /// Stands in for a byte the encoding does not decode: it is no XML character, so the reader stops at it, where
    /// expat stops.
    /// </summary>
    private const char Undecodable = char.MaxValue;

    private static readonly DecoderFallback UndecodableFallback =
        new DecoderReplacementFallback(new string(Undecodable, 1));

    /// <summary>The encodings expat reads itself, by names matched without regard to case.</summary>
    private static readonly Dictionary<string, Encoding> ExpatsEncodings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["UTF-8"] = Encoding.UTF8,
        ["UTF-16"] = Encoding.Unicode,
        ["UTF-16LE"] = Encoding.Unicode,
        ["UTF-16BE"] = Encoding.BigEndianUnicode,
        ["ISO-8859-1"] = Encoding.Latin1,
        ["US-ASCII"] = Encoding.ASCII,
    };

    /// <summary>.NET's names for a few of Python's that neither the name as written nor Python's form finds.</summary>
    private static readonly Dictionary<string, string> DotNetNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["latin-1"] = "latin1",
        ["latin"] = "latin1",
        ["mac-roman"] = "macintosh",
        ["macroman"] = "macintosh",
        ["utf8"] = "utf-8",
        ["u8"] = "utf-8",
        ["utf"] = "utf-8",
        ["cp65001"] = "utf-8",
    };

    private static readonly byte[] EveryByte = Enumerable
        .Range(0, 256)
        .Select(value => (byte)value)
        .ToArray();

    private static XmlConversion ReadInItsEncoding(byte[] body)
    {
        var (detected, start) = Detect(body);
        var text = Decode(body, start, detected);
        if (Declaration().Match(text) is not { Success: true } declaration)
        {
            return Parse(text);
        }

        var name = declaration.Groups["name"].Value;
        if (ExpatsEncodings.TryGetValue(name, out var own))
        {
            return Agreeing(name, own, detected) is { } encoding
                ? Parse(Decode(body, start, encoding))
                : Malformed(InvalidToken, 1, 0);
        }

        return Table(name) is { Length: 256 } table && detected is not UnicodeEncoding
            ? Parse(string.Concat(body.Skip(start).Select(item => table[item])))
            : Malformed(InvalidToken, 1, 0);
    }

    /// <summary>
    /// The encoding expat takes from the first bytes, and the length of their byte order mark: UTF-16 from a byte order
    /// mark or a <c>&lt;</c> in either byte order, and UTF-8 from any other.
    /// </summary>
    private static (Encoding Encoding, int Start) Detect(byte[] body) => body switch
    {
        [0xFE, 0xFF, ..] => (Encoding.BigEndianUnicode, 2),
        [0xFF, 0xFE, ..] => (Encoding.Unicode, 2),
        [0x00, 0x3C, ..] => (Encoding.BigEndianUnicode, 0),
        [0x3C, 0x00, ..] => (Encoding.Unicode, 0),
        [0xEF, 0xBB, 0xBF, ..] => (Encoding.UTF8, 3),
        _ => (Encoding.UTF8, 0),
    };

    /// <summary>
    /// The encoding expat's own name gives over the bytes, or null when it disagrees with the one expat took from them:
    /// in its width, or as UTF-16, in its byte order. <c>UTF-16</c> takes the byte order of the bytes.
    /// </summary>
    private static Encoding? Agreeing(string name, Encoding declared, Encoding detected)
    {
        if (declared is UnicodeEncoding != detected is UnicodeEncoding)
        {
            return null;
        }

        if (declared is not UnicodeEncoding)
        {
            return declared;
        }

        return name.Equals("UTF-16", StringComparison.OrdinalIgnoreCase) || declared.CodePage == detected.CodePage
            ? detected
            : null;
    }

    /// <summary>
    /// The 256 byte values as the codec of the name decodes them, each a character where the codec gives one per byte,
    /// or null when no codec has the name.
    /// </summary>
    private static string? Table(string name) => Codec(name) is { } codec ? Decode(EveryByte, 0, codec) : null;

    /// <summary>
    /// Python finds a codec by the name in lower case, each run of characters other than letters, digits and dots
    /// written as one <c>_</c>. .NET, which ignores case, is asked for the name as written, then for Python's form with
    /// <c>-</c> for <c>_</c>, then for its own spelling of that form where it differs: <c>latin-1</c>, <c>utf8</c>
    /// and <c>mac-roman</c> by name, <c>iso8859-</c> as <c>iso-8859-</c>, and <c>cp</c> as <c>windows-</c> or
    /// <c>ibm</c>.
    /// </summary>
    private static Encoding? Codec(string name)
    {
        var python = string.Join('-', name.Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries));

        return new[] { name, python }
            .Concat(DotNetSpellings(python))
            .Select(Lookup)
            .FirstOrDefault(codec => codec is not null);
    }

    private static IEnumerable<string> DotNetSpellings(string python)
    {
        if (DotNetNames.TryGetValue(python, out var name))
        {
            yield return name;
        }

        if (python.StartsWith("iso8859-", StringComparison.OrdinalIgnoreCase))
        {
            yield return $"iso-8859-{python["iso8859-".Length..]}";
        }

        if (python.StartsWith("cp", StringComparison.OrdinalIgnoreCase))
        {
            yield return $"windows-{python[2..]}";
            yield return $"ibm{python[2..]}";
        }
    }

    /// <summary>
    /// The code pages, such as windows-1252, come from their provider without registering it for the whole process; it
    /// gives null for a name it does not know. .NET's own encodings come from
    /// <see cref="Encoding.GetEncoding(string)"/>, which throws for a name it does not know, and for <c>utf-7</c>,
    /// which .NET does not decode.
    /// </summary>
    private static Encoding? Lookup(string name)
    {
        if (CodePagesEncodingProvider.Instance.GetEncoding(name) is { } codePage)
        {
            return codePage;
        }

        try
        {
            return Encoding.GetEncoding(name);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static string Decode(byte[] body, int start, Encoding encoding)
    {
        var decoding = (Encoding)encoding.Clone();
        decoding.DecoderFallback = UndecodableFallback;

        return decoding.GetString(body, start, body.Length - start);
    }

    /// <summary>
    /// The encoding a declaration at the body's very start names, in the shape of XML's encoding name: the version
    /// first, then the encoding, each with optional whitespace around its <c>=</c>.
    /// </summary>
    [GeneratedRegex(
        """
        \A<\?xml [\x20\t\r\n]+ version [\x20\t\r\n]*=[\x20\t\r\n]* (?:"[^"]*"|'[^']*')
        [\x20\t\r\n]+ encoding [\x20\t\r\n]*=[\x20\t\r\n]*
        (?:"(?<name>[A-Za-z][A-Za-z0-9._-]*)"|'(?<name>[A-Za-z][A-Za-z0-9._-]*)')
        """,
        RegexOptions.IgnorePatternWhitespace | RegexOptions.NonBacktracking)]
    private static partial Regex Declaration();
}
