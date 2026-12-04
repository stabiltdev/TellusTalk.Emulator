using System.Buffers;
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
    private const string IncorrectEncoding = "encoding specified in XML declaration is incorrect";

    // Python raises these from pyexpat's handler, so unlike expat's errors they name no place in the body. Expat gives
    // its own "unknown encoding", at the name, for a table it refuses.
    private const string UnknownEncoding = "unknown encoding";
    private const string MultiByteEncodings = "multi-byte encodings are not supported";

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
        ["latin_1"] = "latin1",
        ["latin"] = "latin1",
        ["mac_roman"] = "macintosh",
        ["macroman"] = "macintosh",
    };

    /// <summary>
    /// Python's names for its UTF-8 codecs, with and without a signature, which decode the 256 byte values to ASCII's
    /// characters and a replacement for each byte from <c>80</c> up, in the form Python looks a name up in.
    /// </summary>
    private static readonly HashSet<string> PythonsUtf8Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "utf_8", "cp65001", "u8", "utf", "utf8", "utf8_ucs2", "utf8_ucs4",
        "utf_8_sig",
    };

    /// <summary>
    /// Python's names for its codecs of UTF-16, UTF-32 and UTF-7, which decode the 256 byte values to other than 256
    /// characters, in the form Python looks a name up in.
    /// </summary>
    private static readonly HashSet<string> PythonsMultiByteNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "utf_16", "u16", "utf16",
        "utf_16_be", "unicodebigunmarked", "utf_16be",
        "utf_16_le", "unicodelittleunmarked", "utf_16le",
        "utf_32", "u32", "utf32",
        "utf_32_be", "utf_32be",
        "utf_32_le", "utf_32le",
        "utf_7", "u7", "unicode_1_1_utf_7", "utf7",
    };

    private static readonly byte[] EveryByte = Enumerable
        .Range(0, 256)
        .Select(value => (byte)value)
        .ToArray();

    /// <summary>
    /// The ASCII characters expat reads as syntax: every one but <c>$@\^`{}~</c>, DEL and those that are no XML
    /// character.
    /// </summary>
    private static readonly SearchValues<char> ExpatsSyntax = SearchValues.Create(
        "\t\n\r !\"#%&'()*+,-./0123456789:;<=>?ABCDEFGHIJKLMNOPQRSTUVWXYZ[]_abcdefghijklmnopqrstuvwxyz|");

    /// <summary>
    /// The bytes Python's codec reads otherwise than .NET's code page of the same number, where expat would tell them
    /// apart: Python's cp864 reads <c>25</c> as the Arabic percent sign, and .NET's as <c>%</c>.
    /// </summary>
    private static readonly Dictionary<int, (byte Byte, char Character)[]> PythonsReadings = new()
    {
        [864] = [(0x25, (char)0x066A)],
    };

    private static XmlConversion ReadInItsEncoding(byte[] body)
    {
        var (detected, start) = Detect(body);
        var text = Decode(body, start, detected);
        if (Declaration().Match(text) is not { Success: true } declaration)
        {
            return Parse(text);
        }

        var name = declaration.Groups["name"];
        var marked = start > 0;
        if (ExpatsEncodings.TryGetValue(name.Value, out var own))
        {
            return Agreeing(name.Value, own, detected) is { } encoding
                ? Parse(Decode(body, start, encoding))
                : AtName(IncorrectEncoding, text, name.Index, marked);
        }

        var python = PythonsForm(name.Value);
        if (PythonsMultiByteNames.Contains(python))
        {
            return new MalformedXml(MultiByteEncodings);
        }

        return Table(name.Value, python) switch
        {
            null => new MalformedXml($"{UnknownEncoding}: {name.Value}"),
            { Length: not 256 } => new MalformedXml(MultiByteEncodings),
            { } table when MovesExpatsSyntax(table) => AtName(UnknownEncoding, text, name.Index, marked),
            _ when detected is UnicodeEncoding => Utf16InATable(body, start, text),
            { } table => Parse(Decode(body, start, table)),
        };
    }

    /// <summary>Expat names where the name begins, a byte order mark on its line counted as a column.</summary>
    private static MalformedXml AtName(string error, string text, int name, bool marked)
    {
        var (line, column) = End(text[..name]);

        return Malformed(error, line, marked && line == 1 ? column + 1 : column);
    }

    /// <summary>
    /// Expat reads on in the table after the declaration it read as UTF-16, and meets a byte <c>00</c>, which is no XML
    /// character in any table, as soon as the body goes on in ASCII; without one, the body ends before an element. It
    /// counts the place over every byte of the body in the table, one column each, a byte order mark's and the
    /// declaration's too.
    /// </summary>
    private static MalformedXml Utf16InATable(byte[] body, int start, string text)
    {
        var close = text.IndexOf("?>", StringComparison.Ordinal);
        var end = Math.Min(start + (2 * (close < 0 ? text.Length : close + 2)), body.Length);
        var zero = Array.IndexOf(body, (byte)0, end);

        // Latin-1 gives a character for each byte, so the text's lines and columns are the bytes'.
        var (line, column) = End(Encoding.Latin1.GetString(body, 0, zero < 0 ? body.Length : zero));

        return Malformed(zero < 0 ? NoElementFound : InvalidToken, line, column);
    }

    /// <summary>
    /// Whether the table maps a byte to a character of expat's syntax other than the byte's own, or the byte of one to
    /// another character; expat refuses such a table.
    /// </summary>
    private static bool MovesExpatsSyntax(string table) =>
        table
            .Select((character, value) => (Character: character, Byte: (char)value))
            .Where(pair => pair.Character != pair.Byte)
            .Any(pair => ExpatsSyntax.Contains(pair.Character) || ExpatsSyntax.Contains(pair.Byte));

    /// <summary>
    /// The encoding expat takes from the first bytes, and the length of their byte order mark: a byte order mark's
    /// encoding; without one, UTF-16BE from a first byte <c>00</c> and UTF-16LE from a second, a <c>&lt;</c> in either
    /// byte order among them; and UTF-8 from any other start.
    /// </summary>
    private static (Encoding Encoding, int Start) Detect(byte[] body) => body switch
    {
        [0xFE, 0xFF, ..] => (Encoding.BigEndianUnicode, 2),
        [0xFF, 0xFE, ..] => (Encoding.Unicode, 2),
        [0xEF, 0xBB, 0xBF, ..] => (Encoding.UTF8, 3),
        [0x00, _, ..] => (Encoding.BigEndianUnicode, 0),
        [_, 0x00, ..] => (Encoding.Unicode, 0),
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
    /// The 256 byte values as Python's codec of the name decodes them, each a character where the codec gives one per
    /// byte, or null when Python has no codec of the name. Python's lists hold every name it has for its Unicode
    /// codecs, so a name .NET gives one of its Unicode encodings for, such as <c>unicode</c>, is not one of Python's.
    /// </summary>
    private static string? Table(string name, string python)
    {
        if (PythonsUtf8Names.Contains(python))
        {
            return Decode(EveryByte, 0, Encoding.UTF8);
        }

        var codec = Codec(name, python);
        if (codec is null or UTF8Encoding or UnicodeEncoding or UTF32Encoding)
        {
            return null;
        }

        char[] table = [.. Decode(EveryByte, 0, codec)];
        foreach (var (value, character) in PythonsReadings.GetValueOrDefault(codec.CodePage, []))
        {
            table[value] = character;
        }

        return new string(table);
    }

    /// <summary>
    /// The name as Python looks it up, each run of <c>-</c> and <c>_</c>, the only characters in an encoding's name
    /// other than letters, digits and dots, written as one <c>_</c>. Python also writes it in lower case, where the
    /// emulator matches it without regard to case.
    /// </summary>
    private static string PythonsForm(string name) =>
        string.Join('_', name.Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// .NET stands in for Python's codec of the name. It is asked, without regard to case, for the name as written,
    /// then for Python's form of it with <c>-</c> for <c>_</c>, then for its own spelling of that form where it
    /// differs: a few names, such as <c>latin_1</c> and <c>mac_roman</c>, <c>iso8859_</c> as <c>iso-8859-</c>, and
    /// <c>cp</c> as <c>windows-</c> or <c>ibm</c>.
    /// </summary>
    private static Encoding? Codec(string name, string python) =>
        new[] { name, python.Replace('_', '-') }
            .Concat(DotNetSpellings(python))
            .Select(Lookup)
            .FirstOrDefault(codec => codec is not null);

    private static IEnumerable<string> DotNetSpellings(string python)
    {
        if (DotNetNames.TryGetValue(python, out var name))
        {
            yield return name;
        }

        if (python.StartsWith("iso8859_", StringComparison.OrdinalIgnoreCase))
        {
            yield return $"iso-8859-{python["iso8859_".Length..]}";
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

    private static string Decode(byte[] body, int start, string table)
    {
        var characters = body
            .Skip(start)
            .Select(item => table[item]);

        return string.Concat(characters);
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
