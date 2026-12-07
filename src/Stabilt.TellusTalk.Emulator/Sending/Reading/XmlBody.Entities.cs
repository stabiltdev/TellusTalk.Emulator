using System.Xml;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>References to entities a doctype does not declare, as expat refuses them.</summary>
internal static partial class XmlBody
{
    private const string DoctypeStart = "<!DOCTYPE";

    /// <summary>The entities XML declares itself.</summary>
    private static readonly HashSet<string> PredefinedEntities =
        new(StringComparer.Ordinal) { "lt", "gt", "amp", "apos", "quot" };

    /// <summary>
    /// Where expat refuses a reference to an entity that is not declared, when the reader stopped at the name of one in
    /// the document: at the reference, or, in an attribute's value, where its element's start tag begins. The reader
    /// stops at a reference inside the doctype for other reasons, such as an entity that refers to itself, so the place
    /// must follow the doctype.
    /// </summary>
    private static int? UndefinedEntity(string text, int name)
    {
        if (name < 1 || text[name - 1] != '&' || DoctypeEnd(text) is not { } doctypeEnd || name < doctypeEnd)
        {
            return null;
        }

        var end = text.IndexOf(';', name, StringComparison.Ordinal);
        if (end < 0 || !IsName(text.AsSpan(name, end - name)) || PredefinedEntities.Contains(text[name..end]))
        {
            return null;
        }

        return StartTagAround(text, name - 1) ?? name - 1;
    }

    /// <summary>Expat reads names with namespaces on, so a name holds no colon.</summary>
    private static bool IsName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || !XmlConvert.IsStartNCNameChar(name[0]))
        {
            return false;
        }

        foreach (var character in name[1..])
        {
            if (!XmlConvert.IsNCNameChar(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Where the doctype ends, after its <c>&gt;</c>: 0 for a text without one before its first element, and null for
    /// one that does not end. Its quoted literals, and the comments and processing instructions of its internal subset,
    /// may hold a <c>&gt;</c> or a bracket.
    /// </summary>
    private static int? DoctypeEnd(string text)
    {
        var index = PrologEnd(text, 0);
        if (!text.AsSpan(index).StartsWith(DoctypeStart, StringComparison.Ordinal))
        {
            return 0;
        }

        var subset = false;
        for (index += DoctypeStart.Length; index < text.Length; index++)
        {
            var skipped = text[index] switch
            {
                '"' or '\'' => After(text, index, text[index].ToString()),
                '<' when subset && text.AsSpan(index).StartsWith("<!--", StringComparison.Ordinal) =>
                    After(text, index, "-->"),
                '<' when subset && text.AsSpan(index).StartsWith("<?", StringComparison.Ordinal) =>
                    After(text, index, "?>"),
                _ => index + 1,
            };

            if (skipped is not { } next)
            {
                return null;
            }

            switch (text[index])
            {
                case '[':
                    subset = true;
                    break;
                case ']':
                    subset = false;
                    break;
                case '>' when !subset:
                    return index + 1;
            }

            index = next - 1;
        }

        return null;
    }

    /// <summary>
    /// Where the whitespace, comments and processing instructions from the index on end, before a doctype or the root.
    /// </summary>
    private static int PrologEnd(string text, int index)
    {
        while (true)
        {
            while (index < text.Length && text[index] is ' ' or '\t' or '\r' or '\n')
            {
                index++;
            }

            var span = text.AsSpan(index);
            int? next = span.StartsWith("<?", StringComparison.Ordinal) ? After(text, index, "?>")
                : span.StartsWith("<!--", StringComparison.Ordinal) ? After(text, index, "-->")
                : null;

            if (next is null)
            {
                return index;
            }

            index = next.Value;
        }
    }

    /// <summary>The index after the end that closes what starts at the index, or null when nothing closes it.</summary>
    private static int? After(string text, int start, string end)
    {
        var found = text.IndexOf(end, start + 1, StringComparison.Ordinal);

        return found < 0 ? null : found + end.Length;
    }

    /// <summary>
    /// Where the start tag begins whose attribute's value holds the index, or null when the index is in none. A value
    /// holds no <c>&lt;</c>, so such a tag begins at the last one before the index.
    /// </summary>
    private static int? StartTagAround(string text, int index)
    {
        var start = text.LastIndexOf('<', index, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        char? quote = null;
        foreach (var character in text.AsSpan(start + 1, index - start - 1))
        {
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
                return null;
            }
        }

        return quote is null ? null : start;
    }
}
