using System.Xml;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>
/// Where expat stops in a body that ends in its doctype. Expat cuts a doctype into small tokens, such as a
/// declaration's opening, a name or a literal, and refuses the token the body ends inside where it begins; between
/// tokens it finds no element, at the end. Whether a token may stand where it does is expat's grammar, which this
/// leaves to the reader, but for whether a name at the end may be any name.
/// </summary>
internal static partial class XmlBody
{
    /// <summary>
    /// What expat refuses in a body whose doctype begins at the index and does not end, where, and where the token it
    /// refuses begins, or the last token before the end ends, which the reader must have read the body to for the
    /// answer to be expat's. Null where expat refuses a token before the end.
    /// </summary>
    private static (string Error, int Index, int From)? InDoctype(string text, int index, Ending ending)
    {
        var (kind, start, from) = (DoctypeToken.Space, index, index);
        List<Range> declaration = [];
        while (!AtEnd(text, index, ending))
        {
            var (next, token) = DoctypeTokenAt(text, index, ending);
            if (next == Partial)
            {
                return From(Unclosed(index, ending), index);
            }

            if (next < 0)
            {
                return null;
            }

            if (token != DoctypeToken.Space)
            {
                if (text[index] == '<')
                {
                    declaration.Clear();
                }

                declaration.Add(index..next);
                from = next;
            }

            (kind, start) = (token, index);
            index = next;
        }

        return ByTheEnd(text, ending, kind, start, from, declaration);
    }

    /// <summary>
    /// What expat refuses where the body ends between the doctype's tokens, given the last token's kind and start,
    /// where the last one that is not whitespace ends, and the tokens of the declaration it ends in. Expat reads a
    /// name, and a bracket that may begin more, only once it knows where the token ends: a character the body ends
    /// inside after a name may be part of it, and a byte left over from UTF-16 after a name or a bracket is taken into
    /// the token. That byte keeps a keyword such as <c>SYSTEM</c> from matching, a syntax error, which is left to the
    /// reader.
    /// </summary>
    private static (string Error, int Index, int From)? ByTheEnd(
        string text,
        Ending ending,
        DoctypeToken kind,
        int start,
        int from,
        List<Range> declaration)
    {
        var end = Available(text, ending);
        var adjacent = kind != DoctypeToken.Space && from == end;

        return ending switch
        {
            Ending.Whole => (NoElementFound, text.Length, from),
            Ending.PartialCharacter when adjacent && kind == DoctypeToken.Name => (PartialCharacter, start, start),
            Ending.PartialCharacter => (PartialCharacter, end, from),
            Ending.LeftOverByte when adjacent && kind == DoctypeToken.Bracket => (NoElementFound, end, from),
            Ending.LeftOverByte when adjacent && kind == DoctypeToken.Name =>
                TakesAnyName(text, declaration) ? (NoElementFound, end, from) : null,
            _ => (UnclosedToken, end, from),
        };
    }

    /// <summary>
    /// Whether expat's grammar takes any name as the last of a declaration's tokens, the first being the declaration's
    /// opening, rather than a keyword. A name where neither may stand the reader refuses where it begins.
    /// </summary>
    private static bool TakesAnyName(string text, List<Range> declaration)
    {
        if (declaration.Count < 2 || text[declaration[^1].Start] == '#')
        {
            return false;
        }

        var opening = text[declaration[0]];
        if (!opening.StartsWith("<!", StringComparison.Ordinal))
        {
            return false;
        }

        var keyword = opening[2..];
        var before = text[declaration[^2]];

        return before switch
        {
            _ when declaration.Count == 2 => keyword is "DOCTYPE" or "ENTITY" or "ELEMENT" or "ATTLIST" or "NOTATION",
            "(" or "|" or "," => true,
            "%" => keyword is "ENTITY" && declaration.Count == 3,
            "NDATA" => keyword is "ENTITY",
            _ => keyword is "ATTLIST"
                && (declaration.Count == 3 || before[0] is '"' or '\'' || before is "#IMPLIED" or "#REQUIRED"),
        };
    }

    /// <summary>The token of a doctype at the index, as expat's tokenizer for a document's prolog reads it.</summary>
    private static (int Next, DoctypeToken Kind) DoctypeTokenAt(string text, int index, Ending ending)
    {
        var character = text[index];
        if (IsSpace(character))
        {
            return (SkipSpace(text, index), DoctypeToken.Space);
        }

        return character switch
        {
            '"' or '\'' => (Literal(text, index, ending), DoctypeToken.Other),
            '<' => (Declaration(text, index, ending), DoctypeToken.Other),
            '%' => (Percent(text, index, ending), DoctypeToken.Other),
            '#' => PoundName(text, index, ending),
            ']' => CloseBracket(text, index, ending),
            ')' => CloseParenthesis(text, index, ending),
            '[' or '(' or '|' or ',' or '>' => (index + 1, DoctypeToken.Other),
            _ when XmlConvert.IsNCNameChar(character) => DoctypeName(text, index, ending),
            _ => (Invalid, DoctypeToken.Other),
        };
    }

    /// <summary>A quoted literal, which holds any character XML allows but its quote.</summary>
    private static int Literal(string text, int index, Ending ending)
    {
        var close = text.IndexOf(text[index], index + 1, StringComparison.Ordinal);
        var end = close < 0 || close >= Available(text, ending) ? Available(text, ending) : close;
        if (!AllXml(text, index + 1, end))
        {
            return Invalid;
        }

        return end == close ? close + 1 : Partial;
    }

    /// <summary>
    /// A token that begins with <c>&lt;</c>: a comment, a processing instruction, or a declaration's opening, whose
    /// keyword is ASCII letters followed by whitespace. A <c>&lt;</c> before anything else begins an element, which a
    /// doctype may not hold.
    /// </summary>
    private static int Declaration(string text, int index, Ending ending)
    {
        if (AtEnd(text, index + 1, ending))
        {
            return Stopped(text, index + 1, ending);
        }

        switch (text[index + 1])
        {
            case '?':
                return ProcessingInstruction(text, index, ending);
            case '!' when AtEnd(text, index + 2, ending):
                return Stopped(text, index + 2, ending);
            case '!' when text[index + 2] == '-':
                return Comment(text, index, ending);
            case '!':
                break;
            default:
                return Invalid;
        }

        var at = index + 2;
        while (!AtEnd(text, at, ending) && (char.IsAsciiLetter(text[at]) || text[at] == '_'))
        {
            at++;
        }

        if (at == index + 2 && !AtEnd(text, at, ending))
        {
            return Invalid;
        }

        return AtEnd(text, at, ending) ? Stopped(text, at, ending) : IsSpace(text[at]) ? at : Invalid;
    }

    /// <summary>
    /// A token cut short at the index, where the body ends or a character it ends inside begins. Expat reads that
    /// character as no letter of a keyword, nor as anything a <c>&lt;</c> may begin in a doctype.
    /// </summary>
    private static int Stopped(string text, int index, Ending ending) =>
        ending == Ending.PartialCharacter && index == Available(text, ending) ? Invalid : Partial;

    /// <summary>A reference to a parameter entity, or a <c>%</c> on its own before whitespace.</summary>
    private static int Percent(string text, int index, Ending ending)
    {
        var at = index + 1;
        if (AtEnd(text, at, ending))
        {
            return Partial;
        }

        if (IsSpace(text[at]))
        {
            return at;
        }

        if (!XmlConvert.IsStartNCNameChar(text[at]))
        {
            return Invalid;
        }

        at = NameEnd(text, at + 1);
        if (AtEnd(text, at, ending))
        {
            return Partial;
        }

        return text[at] == ';' ? at + 1 : Invalid;
    }

    private static (int Next, DoctypeToken Kind) PoundName(string text, int index, Ending ending)
    {
        var at = index + 1;
        if (AtEnd(text, at, ending))
        {
            return (Partial, DoctypeToken.Other);
        }

        return XmlConvert.IsStartNCNameChar(text[at]) ? DoctypeName(text, at, ending) : (Invalid, DoctypeToken.Other);
    }

    /// <summary>A name, with a <c>?</c>, <c>*</c> or <c>+</c> after it as part of the token.</summary>
    private static (int Next, DoctypeToken Kind) DoctypeName(string text, int index, Ending ending)
    {
        var at = QualifiedNameEnd(text, index);

        return AtEnd(text, at, ending) ? (at, DoctypeToken.Name)
            : text[at] is '?' or '*' or '+' ? (at + 1, DoctypeToken.Other)
            : (at, DoctypeToken.Other);
    }

    /// <summary>A <c>]</c>, or the <c>]]&gt;</c> that closes a conditional section.</summary>
    private static (int Next, DoctypeToken Kind) CloseBracket(string text, int index, Ending ending)
    {
        if (AtEnd(text, index + 1, ending))
        {
            return (index + 1, DoctypeToken.Bracket);
        }

        return text.AsSpan(index).StartsWith("]]>", StringComparison.Ordinal)
            ? (index + 3, DoctypeToken.Other)
            : (index + 1, DoctypeToken.Other);
    }

    /// <summary>
    /// A <c>)</c>, with a <c>?</c>, <c>*</c> or <c>+</c> after it as part of the token; expat refuses anything after it
    /// but those, whitespace, <c>&gt;</c>, <c>,</c>, <c>|</c> and another <c>)</c>.
    /// </summary>
    private static (int Next, DoctypeToken Kind) CloseParenthesis(string text, int index, Ending ending)
    {
        var at = index + 1;
        if (AtEnd(text, at, ending))
        {
            return (ending == Ending.PartialCharacter ? Invalid : at, DoctypeToken.Bracket);
        }

        return text[at] switch
        {
            '?' or '*' or '+' => (at + 1, DoctypeToken.Other),
            '>' or ',' or '|' or ')' => (at, DoctypeToken.Other),
            var next when IsSpace(next) => (at, DoctypeToken.Other),
            _ => (Invalid, DoctypeToken.Other),
        };
    }

    /// <summary>
    /// The kinds of a doctype's tokens that matter at the body's end: whitespace, a name, which may go on, a bracket
    /// that may begin more, and the others.
    /// </summary>
    private enum DoctypeToken
    {
        Space,
        Name,
        Bracket,
        Other,
    }
}
