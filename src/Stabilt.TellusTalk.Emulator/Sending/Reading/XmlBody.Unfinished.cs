using System.Xml;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>
/// Where expat stops in a body that ends before its root element does. Expat reads a body token by token, so it refuses
/// the token the body ends inside, or the content left open, only when it read every token before it without fault.
/// </summary>
internal static partial class XmlBody
{
    private const string UnclosedCdataSection = "unclosed CDATA section";
    private const string CdataStart = "<![CDATA[";

    // What scanning a token gives in place of the index after it.
    private const int Partial = -1;
    private const int Invalid = -2;

    /// <summary>
    /// What expat refuses in a body whose root element does not end, and where the token it refuses begins, which the
    /// reader must have read the body to for the answer to be expat's. Null where expat refuses a token before the end,
    /// or the body ends before anything, where the reader's answer stands.
    /// </summary>
    private static (string Error, int Index, int From)? Unfinished(string text, Ending ending)
    {
        var index = PrologEnd(text, 0);
        if (text.AsSpan(index).StartsWith(DoctypeStart, StringComparison.Ordinal))
        {
            if (DoctypeEnd(text) is not { } doctypeEnd)
            {
                return InDoctype(text, index, ending);
            }

            index = PrologEnd(text, doctypeEnd);
        }

        if (index == text.Length)
        {
            return null;
        }

        var rest = text.AsSpan(index);
        if (rest[0] == '<' && !rest.StartsWith("<?", StringComparison.Ordinal)
            && !rest.StartsWith("<!", StringComparison.Ordinal))
        {
            return InRoot(text, index, ending);
        }

        var token = AtEnd(text, index, ending) ? Partial
            : rest.StartsWith("<?", StringComparison.Ordinal) ? ProcessingInstruction(text, index, ending)
            : DoctypeStart.AsSpan().StartsWith(Before(text, index, ending), StringComparison.Ordinal) ? Partial
            : rest.StartsWith("<!", StringComparison.Ordinal) ? Comment(text, index, ending)
            : Invalid;

        return token == Partial ? From(Unclosed(index, ending), index) : null;
    }

    /// <summary>
    /// What expat refuses in a body whose root element begins at the index and does not end: the token the body ends
    /// inside, or else the content left open, which begins where the last token ended.
    /// </summary>
    private static (string Error, int Index, int From)? InRoot(string text, int root, Ending ending)
    {
        var depth = 0;
        var index = root;
        var from = root;
        while (!AtEnd(text, index, ending))
        {
            if (text[index] is not ('<' or '&'))
            {
                var length = XmlCharacterLength(text, index);
                if (length == 0 || text.AsSpan(index).StartsWith("]]>", StringComparison.Ordinal))
                {
                    return null;
                }

                index += length;
                continue;
            }

            if (text.AsSpan(index).StartsWith(CdataStart, StringComparison.Ordinal))
            {
                var content = index + CdataStart.Length;
                var close = text.IndexOf("]]>", content, StringComparison.Ordinal);
                if (!AllXml(text, content, close < 0 ? Available(text, ending) : close))
                {
                    return null;
                }

                if (close < 0)
                {
                    return From(InSection(text, content, ending), index);
                }

                index = close + 3;
            }
            else
            {
                var (next, opens) = Markup(text, index, ending);
                if (next == Partial)
                {
                    return From(Unclosed(index, ending), index);
                }

                depth += opens;
                if (next == Invalid || depth <= 0)
                {
                    return null;
                }

                index = next;
            }

            from = index;
        }

        // The reader refuses a root element that begins among the body's last three characters where it begins.
        return From(InContent(text, ending), text.Length - root < 4 ? root : from);
    }

    /// <summary>
    /// Where expat stops in an element's content at the body's end. It holds back a CR, which may begin a CR LF, and a
    /// bracket, which may begin the end of a CDATA section, and refuses the document there as one without an element,
    /// as it does at the end; a byte left over from UTF-16 after other content is an unclosed token.
    /// </summary>
    private static (string Error, int Index) InContent(string text, Ending ending)
    {
        if (ending == Ending.PartialCharacter)
        {
            return (PartialCharacter, text.Length - 1);
        }

        var end = Available(text, ending);
        if (text[end - 1] == '\r')
        {
            return (NoElementFound, end - 1);
        }

        return ending == Ending.LeftOverByte && text[end - 1] != ']' ? (UnclosedToken, end) : (NoElementFound, end);
    }

    /// <summary>
    /// Where expat stops in a CDATA section whose content begins at the index and does not end: where it holds back a
    /// CR, or the brackets that may begin the section's end, and otherwise at the end.
    /// </summary>
    private static (string Error, int Index) InSection(string text, int content, Ending ending)
    {
        if (ending == Ending.PartialCharacter)
        {
            return (PartialCharacter, text.Length - 1);
        }

        var section = text.AsSpan(content, Available(text, ending) - content);
        var held = section.EndsWith("\r", StringComparison.Ordinal) ? 1
            : section.EndsWith("]]", StringComparison.Ordinal) ? 2
            : section.EndsWith("]", StringComparison.Ordinal) ? 1
            : 0;

        return (UnclosedCdataSection, content + section.Length - held);
    }

    /// <summary>
    /// A token in an element's content that begins with <c>&lt;</c> or <c>&amp;</c>, other than the start of a CDATA
    /// section, and how many elements it leaves open.
    /// </summary>
    private static (int Next, int Opens) Markup(string text, int index, Ending ending)
    {
        var rest = text.AsSpan(index);
        if (rest[0] == '&')
        {
            return (Reference(text, index, ending), 0);
        }

        if (rest.StartsWith("</", StringComparison.Ordinal))
        {
            return (EndTag(text, index, ending), -1);
        }

        if (rest.StartsWith("<?", StringComparison.Ordinal))
        {
            return (ProcessingInstruction(text, index, ending), 0);
        }

        if (rest.StartsWith("<![", StringComparison.Ordinal))
        {
            var start = CdataStart.AsSpan().StartsWith(Before(text, index, ending), StringComparison.Ordinal);

            return (start ? Partial : Invalid, 0);
        }

        if (rest.StartsWith("<!", StringComparison.Ordinal))
        {
            return (Comment(text, index, ending), 0);
        }

        var next = StartTag(text, index, ending);

        return (next, next > 0 && text[next - 2] != '/' ? 1 : 0);
    }

    private static int StartTag(string text, int index, Ending ending)
    {
        var at = index + 1;
        if (AtEnd(text, at, ending))
        {
            return Partial;
        }

        if (!XmlConvert.IsStartNCNameChar(text[at]))
        {
            return Invalid;
        }

        at = QualifiedNameEnd(text, at + 1);
        while (!AtEnd(text, at, ending))
        {
            switch (text[at])
            {
                case '>':
                    return at + 1;
                case '/':
                    return AtEnd(text, at + 1, ending) ? Partial : text[at + 1] == '>' ? at + 2 : Invalid;
                case var space when IsSpace(space):
                    at = Attribute(text, SkipSpace(text, at), ending);
                    if (at < 0)
                    {
                        return at;
                    }

                    break;
                default:
                    return Invalid;
            }
        }

        return Partial;
    }

    /// <summary>
    /// An attribute that begins at the index after whitespace, giving the index after its value, or the index itself
    /// where the tag goes on without one.
    /// </summary>
    private static int Attribute(string text, int index, Ending ending)
    {
        if (AtEnd(text, index, ending) || text[index] is '>' or '/')
        {
            return index;
        }

        if (!XmlConvert.IsStartNCNameChar(text[index]))
        {
            return Invalid;
        }

        var at = SkipSpace(text, QualifiedNameEnd(text, index + 1));
        if (AtEnd(text, at, ending))
        {
            return Partial;
        }

        if (text[at] != '=')
        {
            return Invalid;
        }

        at = SkipSpace(text, at + 1);
        if (AtEnd(text, at, ending))
        {
            return Partial;
        }

        return text[at] is '"' or '\'' ? Value(text, at, ending) : Invalid;
    }

    /// <summary>An attribute's value, which begins at its quote.</summary>
    private static int Value(string text, int index, Ending ending)
    {
        var quote = text[index];
        var at = index + 1;
        while (!AtEnd(text, at, ending))
        {
            var next = text[at] switch
            {
                _ when text[at] == quote => at + 1,
                '<' => Invalid,
                '&' => Reference(text, at, ending),
                _ => XmlCharacterLength(text, at) is var length and > 0 ? at + length : Invalid,
            };

            if (next < 0 || text[at] == quote)
            {
                return next;
            }

            at = next;
        }

        return Partial;
    }

    private static int EndTag(string text, int index, Ending ending)
    {
        var at = index + 2;
        if (AtEnd(text, at, ending))
        {
            return Partial;
        }

        if (!XmlConvert.IsStartNCNameChar(text[at]))
        {
            return Invalid;
        }

        at = SkipSpace(text, QualifiedNameEnd(text, at + 1));
        if (AtEnd(text, at, ending))
        {
            return Partial;
        }

        return text[at] == '>' ? at + 1 : Invalid;
    }

    /// <summary>
    /// A reference to an entity or a character. Expat checks the character a reference names once the reference ends,
    /// and the reader does as it reads the reference.
    /// </summary>
    private static int Reference(string text, int index, Ending ending)
    {
        var at = index + 1;
        if (AtEnd(text, at, ending))
        {
            return Partial;
        }

        if (text[at] == '#')
        {
            var hexadecimal = at + 1 < text.Length && text[at + 1] == 'x';
            var digits = at + (hexadecimal ? 2 : 1);
            at = digits;
            while (!AtEnd(text, at, ending)
                && (hexadecimal ? char.IsAsciiHexDigit(text[at]) : char.IsAsciiDigit(text[at])))
            {
                at++;
            }

            if (at == digits && !AtEnd(text, at, ending))
            {
                return Invalid;
            }
        }
        else if (XmlConvert.IsStartNCNameChar(text[at]))
        {
            at = NameEnd(text, at + 1);
        }
        else
        {
            return Invalid;
        }

        if (AtEnd(text, at, ending))
        {
            return Partial;
        }

        return text[at] == ';' ? at + 1 : Invalid;
    }

    /// <summary>A comment, which begins at its <c>&lt;!</c> and ends at its first <c>--</c>.</summary>
    private static int Comment(string text, int index, Ending ending)
    {
        for (var at = index + 2; at < index + 4; at++)
        {
            if (AtEnd(text, at, ending))
            {
                return Partial;
            }

            if (text[at] != '-')
            {
                return Invalid;
            }
        }

        for (var at = index + 4; !AtEnd(text, at, ending);)
        {
            if (text.AsSpan(at).StartsWith("--", StringComparison.Ordinal))
            {
                return AtEnd(text, at + 2, ending) ? Partial : text[at + 2] == '>' ? at + 3 : Invalid;
            }

            var length = XmlCharacterLength(text, at);
            if (length == 0)
            {
                return Invalid;
            }

            at += length;
        }

        return Partial;
    }

    /// <summary>
    /// A processing instruction. Expat reads one whose target is xml as a declaration, and refuses one whose target is
    /// xml in another case.
    /// </summary>
    private static int ProcessingInstruction(string text, int index, Ending ending)
    {
        var target = index + 2;
        if (AtEnd(text, target, ending))
        {
            return Partial;
        }

        if (!XmlConvert.IsStartNCNameChar(text[target]))
        {
            return Invalid;
        }

        var at = NameEnd(text, target + 1);
        if (AtEnd(text, at, ending))
        {
            return Partial;
        }

        var name = text.AsSpan(target, at - target);
        if (name.Equals("xml", StringComparison.OrdinalIgnoreCase) && name is not "xml")
        {
            return Invalid;
        }

        if (text[at] == '?')
        {
            return AtEnd(text, at + 1, ending) ? Partial : text[at + 1] == '>' ? at + 2 : Invalid;
        }

        if (!IsSpace(text[at]))
        {
            return Invalid;
        }

        while (!AtEnd(text, at, ending))
        {
            if (text.AsSpan(at).StartsWith("?>", StringComparison.Ordinal))
            {
                return at + 2;
            }

            var length = XmlCharacterLength(text, at);
            if (length == 0)
            {
                return Invalid;
            }

            at += length;
        }

        return Partial;
    }

    private static (string Error, int Index, int From) From((string Error, int Index) stop, int from) =>
        (stop.Error, stop.Index, from);

    /// <summary>
    /// Whether expat runs out at the index: at the body's end, or at the stand-in for the character the body ends
    /// inside or the byte it has left over.
    /// </summary>
    private static bool AtEnd(string text, int index, Ending ending) => index >= Available(text, ending);

    private static int Available(string text, Ending ending) =>
        ending == Ending.Whole ? text.Length : text.Length - 1;

    /// <summary>The text from the index to where expat runs out.</summary>
    private static ReadOnlySpan<char> Before(string text, int index, Ending ending) =>
        text.AsSpan(index, Available(text, ending) - index);

    /// <summary>
    /// How many characters of the text a character XML allows takes at the index, 2 for a surrogate pair, and 0 where
    /// XML allows none.
    /// </summary>
    private static int XmlCharacterLength(string text, int index)
    {
        if (index + 1 < text.Length && char.IsSurrogatePair(text[index], text[index + 1]))
        {
            return 2;
        }

        return XmlConvert.IsXmlChar(text[index]) ? 1 : 0;
    }

    private static bool AllXml(string text, int start, int end)
    {
        for (var index = start; index < end;)
        {
            var length = XmlCharacterLength(text, index);
            if (length == 0)
            {
                return false;
            }

            index += length;
        }

        return true;
    }

    /// <summary>Expat reads names with namespaces, so an element's or an attribute's name may hold a colon.</summary>
    private static int QualifiedNameEnd(string text, int index)
    {
        while (index < text.Length && (text[index] == ':' || XmlConvert.IsNCNameChar(text[index])))
        {
            index++;
        }

        return index;
    }

    private static int SkipSpace(string text, int index)
    {
        while (index < text.Length && IsSpace(text[index]))
        {
            index++;
        }

        return index;
    }

    private static bool IsSpace(char character) => character is ' ' or '\t' or '\r' or '\n';
}
