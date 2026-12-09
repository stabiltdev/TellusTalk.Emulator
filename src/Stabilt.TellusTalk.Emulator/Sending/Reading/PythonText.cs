using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>
/// A parsed JSON value as Python's <c>str()</c> prints it and <c>int()</c> reads it. K8 runs on Python and puts such a
/// value into its refusals, so Python's rules decide both, not only the values that were observed.
/// </summary>
internal static class PythonText
{
    private const int MaxIntDigits = 4300;

    public static string Of(JsonElement value) => value.ValueKind == JsonValueKind.String
        ? value.GetString()!
        : Repr(value);

    public static string TypeName(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => "NoneType",
        JsonValueKind.True or JsonValueKind.False => "bool",
        JsonValueKind.Number => IsInteger(value.GetRawText()) ? "int" : "float",
        JsonValueKind.String => "str",
        JsonValueKind.Array => "list",
        JsonValueKind.Object => "dict",
        _ => throw new ArgumentException("An absent value has no type in Python.", nameof(value)),
    };

    /// <summary>Python's <c>not value</c>, an absent value read as <c>None</c>.</summary>
    public static bool IsFalse(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.False => true,
        JsonValueKind.String => value.GetString()!.Length == 0,
        JsonValueKind.Array => value.GetArrayLength() == 0,
        JsonValueKind.Object => !value
            .EnumerateObject()
            .Any(),
        JsonValueKind.Number => IsZero(value.GetRawText()),
        _ => false,
    };

    /// <summary>
    /// Python's <c>int()</c> of the value, or null where it raises, as Python documents it: a bool is 0 or 1, a float
    /// is truncated toward zero and infinity raises, and a string is read in base 10 as optional whitespace, an
    /// optional <c>+</c> or <c>-</c>, Unicode decimal digits (category Nd) with single underscores between them, and
    /// optional whitespace. The whitespace <c>int()</c> skips is exactly .NET's, although <c>str.strip()</c> also
    /// removes U+001C to U+001F, and by default <c>int()</c> refuses more than 4,300 digits.
    /// </summary>
    public static BigInteger? Int(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => BigInteger.One,
        JsonValueKind.False => BigInteger.Zero,
        JsonValueKind.Number => IntOfNumber(value.GetRawText()),
        JsonValueKind.String => IntOfString(value.GetString()!),
        _ => null,
    };

    /// <summary>A number Python's <c>json</c> reads as a float too large for one, which is infinity.</summary>
    public static bool IsInfinite(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number &&
        !IsInteger(value.GetRawText()) &&
        double.IsInfinity(double.Parse(value.GetRawText(), CultureInfo.InvariantCulture));

    private static BigInteger? IntOfNumber(string raw)
    {
        if (IsInteger(raw))
        {
            return BigInteger.Parse(raw, CultureInfo.InvariantCulture);
        }

        var number = double.Parse(raw, CultureInfo.InvariantCulture);

        return double.IsInfinity(number) ? null : new BigInteger(number);
    }

    private static BigInteger? IntOfString(string text)
    {
        var characters = text
            .EnumerateRunes()
            .Select(AsAscii)
            .ToArray();
        var number = new string(characters).Trim(' ');
        var negative = number is ['-', ..];
        var groups = (number is ['+' or '-', ..] ? number[1..] : number).Split('_');
        if (groups.Any(group => group.Length == 0 || !group.All(char.IsAsciiDigit)))
        {
            return null;
        }

        var digits = string.Concat(groups);
        if (digits.Length > MaxIntDigits)
        {
            return null;
        }

        var magnitude = BigInteger.Parse(digits, CultureInfo.InvariantCulture);

        return negative ? -magnitude : magnitude;
    }

    private static char AsAscii(Rune rune)
    {
        if (Rune.IsWhiteSpace(rune))
        {
            return ' ';
        }

        if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.DecimalDigitNumber)
        {
            return (char)('0' + (int)Rune.GetNumericValue(rune));
        }

        return rune.IsAscii ? (char)rune.Value : '?';
    }

    private static string Repr(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => "None",
        JsonValueKind.True => "True",
        JsonValueKind.False => "False",
        JsonValueKind.Number => Number(value.GetRawText()),
        JsonValueKind.String => Quoted(value.GetString()!),
        JsonValueKind.Array => Array(value),
        _ => Dictionary(value),
    };

    private static string Array(JsonElement value)
    {
        var items = value
            .EnumerateArray()
            .Select(Repr);

        return "[" + string.Join(", ", items) + "]";
    }

    /// <summary>An object's properties as Python's <c>dict</c> holds them: a repeated key keeps its first place and its last value.</summary>
    public static IReadOnlyList<KeyValuePair<string, JsonElement>> Entries(JsonElement value)
    {
        var entries = new List<KeyValuePair<string, JsonElement>>();
        foreach (var property in value.EnumerateObject())
        {
            var index = entries.FindIndex(entry => string.Equals(entry.Key, property.Name, StringComparison.Ordinal));
            if (index >= 0)
            {
                entries[index] = new(property.Name, property.Value);
            }
            else
            {
                entries.Add(new(property.Name, property.Value));
            }
        }

        return entries;
    }

    private static string Dictionary(JsonElement value)
    {
        var rendered = Entries(value)
            .Select(entry => $"{Quoted(entry.Key)}: {Repr(entry.Value)}");

        return "{" + string.Join(", ", rendered) + "}";
    }

    /// <summary>Python's <c>json</c> reads a number with a fraction or an exponent as a float, any other as an int.</summary>
    private static bool IsInteger(string raw) => raw.IndexOfAny(['.', 'e', 'E']) < 0;

    private static bool IsZero(string raw) => IsInteger(raw)
        ? BigInteger.Parse(raw, CultureInfo.InvariantCulture).IsZero
        : double.Parse(raw, CultureInfo.InvariantCulture) == 0;

    /// <summary>A JSON number as Python prints the <c>int</c> or <c>float</c> its <c>json</c> module reads it as.</summary>
    public static string Number(string raw)
    {
        if (IsInteger(raw))
        {
            var integer = BigInteger.Parse(raw, CultureInfo.InvariantCulture);

            return integer.ToString(CultureInfo.InvariantCulture);
        }

        return Float(double.Parse(raw, CultureInfo.InvariantCulture));
    }

    private static string Float(double value)
    {
        if (double.IsInfinity(value))
        {
            return value < 0 ? "-inf" : "inf";
        }

        var sign = double.IsNegative(value) ? "-" : string.Empty;
        if (value == 0)
        {
            return sign + "0.0";
        }

        var (digits, exponent) = Shortest(Math.Abs(value));

        if (exponent is < -4 or >= 16)
        {
            var mantissa = digits.Length == 1 ? digits : $"{digits[0]}.{digits[1..]}";
            var exponentSign = exponent < 0 ? '-' : '+';

            return $"{sign}{mantissa}e{exponentSign}{Math.Abs(exponent):00}";
        }

        if (exponent < 0)
        {
            return $"{sign}0.{new string('0', -exponent - 1)}{digits}";
        }

        var integer = digits.Length > exponent + 1
            ? digits[..(exponent + 1)]
            : digits.PadRight(exponent + 1, '0');
        var fraction = digits.Length > exponent + 1 ? digits[(exponent + 1)..] : "0";

        return $"{sign}{integer}.{fraction}";
    }

    /// <summary>The shortest digits that read back as the same double, and the decimal exponent of the first digit.</summary>
    private static (string Digits, int Exponent) Shortest(double value)
    {
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        var exponent = 0;
        var e = text.IndexOf('E', StringComparison.Ordinal);
        if (e >= 0)
        {
            exponent = int.Parse(text[(e + 1)..], CultureInfo.InvariantCulture);
            text = text[..e];
        }

        var point = text.IndexOf('.', StringComparison.Ordinal);
        var integerLength = point >= 0 ? point : text.Length;
        var all = text.Replace(".", string.Empty, StringComparison.Ordinal);
        var leadingZeros = all.Length - all.TrimStart('0').Length;
        var digits = all.Trim('0');

        return (digits, exponent + integerLength - 1 - leadingZeros);
    }

    private static string Quoted(string value)
    {
        var quote = value.Contains('\'', StringComparison.Ordinal) && !value.Contains('"', StringComparison.Ordinal)
            ? '"'
            : '\'';

        var builder = new StringBuilder();
        builder.Append(quote);
        for (var index = 0; index < value.Length;)
        {
            if (!Rune.TryGetRuneAt(value, index, out var rune))
            {
                builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)value[index]:x4}");
                index++;
                continue;
            }

            index += rune.Utf16SequenceLength;
            Escape(builder, rune, quote);
        }

        builder.Append(quote);

        return builder.ToString();
    }

    private static void Escape(StringBuilder builder, Rune rune, char quote)
    {
        switch (rune.Value)
        {
            case '\\':
                builder.Append("\\\\");
                break;
            case '\n':
                builder.Append("\\n");
                break;
            case '\r':
                builder.Append("\\r");
                break;
            case '\t':
                builder.Append("\\t");
                break;
            default:
                if (rune.Value == quote)
                {
                    builder.Append('\\');
                    builder.Append(quote);
                }
                else if (IsPrintable(rune))
                {
                    builder.Append(rune);
                }
                else if (rune.Value < 0x100)
                {
                    builder.Append(CultureInfo.InvariantCulture, $"\\x{rune.Value:x2}");
                }
                else if (rune.Value < 0x10000)
                {
                    builder.Append(CultureInfo.InvariantCulture, $"\\u{rune.Value:x4}");
                }
                else
                {
                    builder.Append(CultureInfo.InvariantCulture, $"\\U{rune.Value:x8}");
                }

                break;
        }
    }

    /// <summary>Python's <c>str.isprintable</c>: a space is printable, every other separator and every non-graphic category is not.</summary>
    private static bool IsPrintable(Rune rune) => rune.Value == ' ' || Rune.GetUnicodeCategory(rune) is not
        (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse
        or UnicodeCategory.OtherNotAssigned or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
        or UnicodeCategory.SpaceSeparator);
}
