using System.Text;
using System.Xml;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>
/// Where expat stops near a body's end. Expat cuts a body into tokens before it reads them, so a body that ends inside
/// a token is refused where the token begins, whatever the token holds.
/// </summary>
internal static partial class XmlBody
{
    private const string JunkAfterDocumentElement = "junk after document element";
    private const string UnclosedToken = "unclosed token";
    private const string PartialCharacter = "partial character";

    /// <summary>
    /// What expat refuses after the root element, where it reads only whitespace, comments and processing
    /// instructions: the first other token is junk where it begins, unless it is no token, which is an invalid token
    /// where expat stops, or the body ends inside it.
    /// </summary>
    private static (string Error, int Index)? AfterRoot(string text, int index, Ending ending)
    {
        while (index < text.Length)
        {
            var rest = text.AsSpan(index);
            if (rest[0] is ' ' or '\t' or '\r' or '\n')
            {
                index++;
            }
            else if (rest.StartsWith("<!--", StringComparison.Ordinal))
            {
                // Expat ends a comment at its first "--", which must be followed by '>'.
                var dashes = text.IndexOf("--", index + 4, StringComparison.Ordinal);
                if (dashes < 0 || dashes + 2 == text.Length)
                {
                    return Unclosed(index, ending);
                }

                if (text[dashes + 2] != '>')
                {
                    return (InvalidToken, dashes + 2);
                }

                index = dashes + 3;
            }
            else if (rest.StartsWith("<?", StringComparison.Ordinal))
            {
                // Expat reads a target of xml as a declaration, and refuses one of xml in another case.
                var target = NameEnd(text, index + 2);
                var name = text.AsSpan(index + 2, target - index - 2);
                if (name.Equals("xml", StringComparison.OrdinalIgnoreCase))
                {
                    return name is "xml" ? (JunkAfterDocumentElement, index) : (InvalidToken, target);
                }

                var end = text.IndexOf("?>", index + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    return Unclosed(index, ending);
                }

                index = end + 2;
            }
            else
            {
                return OtherToken(text, index, ending);
            }
        }

        return null;
    }

    /// <summary>
    /// The token after the root element that is neither a comment nor a processing instruction, as expat's tokenizer
    /// for a document's prolog reads it.
    /// </summary>
    private static (string Error, int Index) OtherToken(string text, int index, Ending ending)
    {
        var character = text[index];
        if (character == Undecodable && index == text.Length - 1 && ending != Ending.Whole)
        {
            return Unclosed(index, ending);
        }

        if (character == '<')
        {
            return LessThan(text, index, ending);
        }

        if (character is '"' or '\'')
        {
            return text.IndexOf(character, index + 1, StringComparison.Ordinal) < 0
                ? Unclosed(index, ending)
                : (JunkAfterDocumentElement, index);
        }

        if (XmlConvert.IsNCNameChar(character))
        {
            // A name ends at whitespace or at one of the characters a declaration may follow it with.
            var end = NameEnd(text, index);
            return end == text.Length || text[end] is ' ' or '\t' or '\r' or '\n' or '>' or ')' or ',' or '|' or '['
                or '%' or '+' or '*' or '?'
                ? (JunkAfterDocumentElement, index)
                : (InvalidToken, end);
        }

        return character is ']' or '>' or '(' or ')' or '|' or ',' or '[' or '%' or '#'
            ? (JunkAfterDocumentElement, index)
            : (InvalidToken, index);
    }

    /// <summary>A <c>&lt;</c> after the root element that starts no comment or processing instruction.</summary>
    private static (string Error, int Index) LessThan(string text, int index, Ending ending)
    {
        if (index + 1 == text.Length)
        {
            return Unclosed(index, ending);
        }

        var next = text[index + 1];
        if (next != '!')
        {
            return XmlConvert.IsStartNCNameChar(next) || (next == Undecodable && ending == Ending.PartialCharacter)
                ? (JunkAfterDocumentElement, index)
                : (InvalidToken, index + 1);
        }

        if (index + 2 == text.Length)
        {
            return Unclosed(index, ending);
        }

        switch (text[index + 2])
        {
            case '-':
                return index + 3 == text.Length ? Unclosed(index, ending) : (InvalidToken, index + 3);
            case '[':
                return (JunkAfterDocumentElement, index);
            case var letter when char.IsAsciiLetter(letter):
                // A declaration's keyword, such as DOCTYPE, which whitespace must follow.
                var end = index + 3;
                while (end < text.Length && char.IsAsciiLetter(text[end]))
                {
                    end++;
                }

                return end == text.Length ? Unclosed(index, ending)
                    : text[end] is ' ' or '\t' or '\r' or '\n' ? (JunkAfterDocumentElement, index)
                    : (InvalidToken, end);
            default:
                return (InvalidToken, index + 2);
        }
    }

    /// <summary>
    /// A token the body ends inside, refused where it begins: as a partial character when the body ends inside a
    /// character, and otherwise, with a byte left over from UTF-16 too, as an unclosed token.
    /// </summary>
    private static (string Error, int Index) Unclosed(int index, Ending ending) =>
        (ending == Ending.PartialCharacter ? PartialCharacter : UnclosedToken, index);

    /// <summary>
    /// The index after the <c>&gt;</c> of the start tag that begins at the index, outside its values.
    /// </summary>
    private static int StartTagEnd(string text, int index)
    {
        char? quote = null;
        for (index++; index < text.Length; index++)
        {
            var character = text[index];
            if (quote is null && character is '"' or '\'')
            {
                quote = character;
            }
            else if (quote == character)
            {
                quote = null;
            }
            else if (quote is null && character == '>')
            {
                return index + 1;
            }
        }

        return text.Length;
    }

    private static int NameEnd(string text, int index)
    {
        while (index < text.Length && XmlConvert.IsNCNameChar(text[index]))
        {
            index++;
        }

        return index;
    }

    /// <summary>
    /// How the body ends in the encoding: in a whole character, inside one, or, in UTF-16, with a byte left over. The
    /// decoder holds back what it cannot decode yet.
    /// </summary>
    private static Ending EndingOf(byte[] body, int start, Encoding encoding)
    {
        var count = body.Length - start;
        var decoded = encoding.GetDecoder().GetCharCount(body, start, count, flush: false);
        if (decoded == encoding.GetCharCount(body, start, count))
        {
            return Ending.Whole;
        }

        return encoding is UnicodeEncoding && count % 2 == 1 ? Ending.LeftOverByte : Ending.PartialCharacter;
    }

    /// <summary>
    /// How a body ends, which the text it decodes to cannot tell, since it ends in a stand-in either way.
    /// </summary>
    private enum Ending
    {
        Whole,
        PartialCharacter,
        LeftOverByte,
    }
}
