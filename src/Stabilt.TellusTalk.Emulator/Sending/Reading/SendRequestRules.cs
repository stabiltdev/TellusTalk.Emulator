using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Requests;
using Stabilt.TellusTalk.Emulator.Senders;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>
/// Every rule about a send request: the shape the specification gives a field; K8's refusals and server errors, in the
/// order K8 was seen to check them and elsewhere in one that keeps every order seen; and the warnings about what the
/// specification forbids and TellusTalk accepts.
/// </summary>
internal static class SendRequestRules
{
    private const string UnknownSourceSuffix = "; must be one of frozenset({'replysms', 'number', 'text', 'subject'})";

    private const string UnknownCharacterSetSuffix =
        "; must be one of frozenset({'optimize', 'unicode', 'binary', 'gsm'})";

    private static readonly FrozenSet<string> Sources =
        new[] { "replysms", "text", "number", "subject" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> CharacterSets =
        new[] { "optimize", "gsm", "unicode", "binary" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly Func<SendRequestBody, ReadResult?>[] InOrder =
    [
        To,
        Text,
        Attachments,
        BillingId,
        Sender,
        ValidityTime,
        MaxParts,
        ReplyTo,
        ReportTo,
        CharacterSet,
        Header,
    ];

    /// <summary>Every field whose shape the schemas fix, by its JSON name.</summary>
    public static FrozenDictionary<string, JsonShape> Shapes { get; } =
        new Dictionary<string, JsonShape>(StringComparer.Ordinal)
        {
            ["text"] = JsonShape.String,
            ["html"] = JsonShape.String,
            ["subject"] = JsonShape.String,
            ["attachments"] = JsonShape.List,
            ["scheduled_send_time"] = JsonShape.String,
            ["billing_id"] = JsonShape.String,
            ["report_to"] = JsonShape.Addresses,
            ["reply_to"] = JsonShape.Addresses,
            ["sms_max_parts"] = JsonShape.Number,
            ["sms_header"] = JsonShape.String,
            ["sms_flash"] = JsonShape.Boolean,
            ["sms_validity_time"] = JsonShape.Number,
            ["sms_originator_text"] = JsonShape.String,
            ["sms_originator_number"] = JsonShape.String,
            ["sms_originator_source"] = JsonShape.String,
            ["sms_single_thread"] = JsonShape.Boolean,
            ["sms_format"] = JsonShape.String,
            ["sms_character_set"] = JsonShape.String,
            ["sms_udh"] = JsonShape.String,
        }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The first rule the body breaks, as K8 answers it, or null.</summary>
    public static ReadResult? Refusal(SendRequestBody body) => InOrder
        .Select(rule => rule(body))
        .FirstOrDefault(result => result is not null);

    /// <summary>The rules about the request as a whole, which every message of it carries.</summary>
    public static IReadOnlyList<Warning> Check(SendRequest request) => [.. RequestWarnings(request)];

    /// <summary>The rules about an SMS, which only the request's SMS messages carry.</summary>
    public static IReadOnlyList<Warning> CheckSms(SendRequest request) =>
        [.. SenderWarnings(request), .. EncodingWarnings(request), .. MaxPartsWarnings(request)];

    /// <summary>
    /// K8's "missing or empty", here and for <c>text</c>, is read as Python's truth test run before the type, so
    /// <c>0</c> and <c>false</c> are taken as missing; only null, absence and, in <c>text</c>, <c>""</c> were seen.
    /// </summary>
    private static RefusedByTellusTalk? To(SendRequestBody body)
    {
        if (PythonText.IsFalse(body.To))
        {
            return new RefusedByTellusTalk("key: to is missing or empty");
        }

        return body.To.ValueKind is JsonValueKind.String or JsonValueKind.Array or JsonValueKind.Object
            ? null
            : new RefusedByTellusTalk(
                $"key: to is of type <class '{PythonText.TypeName(body.To)}'> expected (str,dict,list)");
    }

    private static RefusedByTellusTalk? Text(SendRequestBody body)
    {
        if (PythonText.IsFalse(body.Text))
        {
            return new RefusedByTellusTalk("key: text is missing or empty");
        }

        return body.Text.ValueKind == JsonValueKind.String
            ? null
            : new RefusedByTellusTalk($"key: text is of type {PythonText.TypeName(body.Text)} expected (str)");
    }

    /// <summary>
    /// K8's texts are read as Python iterating <c>attachments</c> and calling <c>pop</c> with a name and a default on
    /// each item, so what cannot be iterated, or an item that is not an object, fails with Python's own error: a
    /// string's items are its characters, an object's its keys. A list item fails as a list's <c>pop</c> does, which
    /// takes no default.
    /// </summary>
    private static FailedInTellusTalk? Attachments(SendRequestBody body)
    {
        var attachments = body.Attachments;

        return attachments.ValueKind switch
        {
            JsonValueKind.Undefined => null,
            JsonValueKind.String or JsonValueKind.Object => PythonText.IsFalse(attachments) ? null : NoPop("str"),
            JsonValueKind.Array => attachments
                .EnumerateArray()
                .Select(ItemFailure)
                .FirstOrDefault(failure => failure is not null),
            _ => new FailedInTellusTalk($"'{PythonText.TypeName(attachments)}' object is not iterable"),
        };
    }

    private static FailedInTellusTalk? ItemFailure(JsonElement item) => item.ValueKind switch
    {
        JsonValueKind.Object => null,
        JsonValueKind.Array => new FailedInTellusTalk("pop expected at most 1 argument, got 2"),
        _ => NoPop(PythonText.TypeName(item)),
    };

    private static FailedInTellusTalk NoPop(string type) => new($"'{type}' object has no attribute 'pop'");

    private static RefusedByTellusTalk? ReplyTo(SendRequestBody body) => AddressList(body.ReplyTo, "reply_to");

    private static RefusedByTellusTalk? ReportTo(SendRequestBody body) => AddressList(body.ReportTo, "report_to");

    private static RefusedByTellusTalk? AddressList(JsonElement value, string field) =>
        value.ValueKind is JsonValueKind.Undefined or JsonValueKind.String or JsonValueKind.Array or JsonValueKind.Object
            ? null
            : new RefusedByTellusTalk(
                $"400 Bad Request: {field} is of type <class '{PythonText.TypeName(value)}'>. Expected (list,dict,str)");

    /// <summary>
    /// Which of the validity time and the max parts K8 refuses first varies between its servers; the emulator keeps the
    /// order of the server seen first.
    /// </summary>
    private static RefusedByTellusTalk? ValidityTime(SendRequestBody body) =>
        Count(body.SmsValidityTime, "sms_validity_time");

    private static RefusedByTellusTalk? MaxParts(SendRequestBody body) => Count(body.SmsMaxParts, "sms_max_parts");

    /// <summary>
    /// K8 was seen to refuse <c>null</c>, <c>"abc"</c>, <c>"1.0"</c> and <c>[1]</c> and to take <c>"2"</c>,
    /// <c>1.5</c> and <c>true</c>, which reads as Python's <c>int()</c> run on the value, so whatever <c>int()</c>
    /// raises on is refused. A <c>ValueError</c> is written as the field's refusal; the <c>OverflowError</c> of
    /// infinity, which Python's <c>json</c> reads for <c>1e400</c>, came back as its own text alone.
    /// </summary>
    private static RefusedByTellusTalk? Count(JsonElement value, string field)
    {
        if (value.ValueKind == JsonValueKind.Undefined || PythonText.Int(value) is not null)
        {
            return null;
        }

        return PythonText.IsInfinite(value)
            ? new RefusedByTellusTalk("cannot convert float infinity to integer")
            : new RefusedByTellusTalk($"Invalid {field} not an int: {PythonText.Of(value)}");
    }

    /// <summary>
    /// K8 was seen to check the deprecated <c>sms_format</c> in place of an absent <c>sms_character_set</c>, naming it
    /// <c>sms_character_set</c> all the same, and to take an empty one. That it does both for a null one too, and that a
    /// binary SMS's <c>sms_udh</c> meets the truth test, are readings.
    /// </summary>
    private static RefusedByTellusTalk? CharacterSet(SendRequestBody body)
    {
        var value = IsUnset(body.SmsCharacterSet) ? body.SmsFormat : body.SmsCharacterSet;

        if (IsUnset(value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            return new RefusedByTellusTalk($"Invalid sms_character_set not a string: {PythonText.Of(value)}");
        }

        var characterSet = value.GetString()!;
        if (!CharacterSets.Contains(characterSet))
        {
            return new RefusedByTellusTalk($"Invalid sms_character_set: {characterSet}{UnknownCharacterSetSuffix}");
        }

        return string.Equals(characterSet, "binary", StringComparison.Ordinal) && PythonText.IsFalse(body.SmsUdh)
            ? new RefusedByTellusTalk("400 Bad Request: Binary sms_format missing sms_udh")
            : null;
    }

    /// <summary>A character set that is absent, null or empty, which K8 reads as none given.</summary>
    internal static bool IsUnset(JsonElement value) =>
        value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ||
        (value.ValueKind == JsonValueKind.String && value.GetString()!.Length == 0);

    private static RefusedByTellusTalk? Header(SendRequestBody body) =>
        body.SmsHeader.ValueKind is JsonValueKind.Undefined or JsonValueKind.String
            ? null
            : new RefusedByTellusTalk($"Invalid sms_header not a string: {PythonText.Of(body.SmsHeader)}");

    private static RefusedByTellusTalk? Sender(SendRequestBody body) =>
        SenderRefusal(body) is { } text ? new RefusedByTellusTalk(text) : null;

    /// <summary>The order between the three sender rules is unobserved.</summary>
    private static string? SenderRefusal(SendRequestBody body)
    {
        var typed = new (string Name, JsonElement Value)[]
        {
            ("subject", body.Subject),
            ("sms_originator_source", body.SmsOriginatorSource),
            ("sms_originator_text", body.SmsOriginatorText),
            ("sms_originator_number", body.SmsOriginatorNumber),
        };

        foreach (var (name, value) in typed)
        {
            if (value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.String))
            {
                return $"Invalid {name} not a string: {PythonText.Of(value)}";
            }
        }

        if (body.SmsOriginatorSource.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var source = body.SmsOriginatorSource.GetString()!;
        if (!Sources.Contains(source))
        {
            return $"Invalid sms_originator_source: {source}{UnknownSourceSuffix}";
        }

        return source switch
        {
            "subject" => Missing(body.Subject, "subject", "non-empty string", "."),
            "text" => Missing(body.SmsOriginatorText, "sms_originator_text", "string", string.Empty),
            "number" => Missing(body.SmsOriginatorNumber, "sms_originator_number", "number", string.Empty),
            _ => null,
        };
    }

    /// <summary>
    /// K8 was seen to refuse a space, a hyphen, an underscore and a dot, and to take <c>å</c> and an empty id, which
    /// reads as Python's <c>str.isalnum()</c>: every character a letter or a number, in any script.
    /// </summary>
    private static RefusedByTellusTalk? BillingId(SendRequestBody body)
    {
        if (body.BillingId.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var id = body.BillingId.GetString()!;
        return id.EnumerateRunes().All(IsAlphanumeric) ? null : new RefusedByTellusTalk($"Invalid billing_id {id}");
    }

    private static bool IsAlphanumeric(Rune rune) => Rune.GetUnicodeCategory(rune) is
        UnicodeCategory.UppercaseLetter or
        UnicodeCategory.LowercaseLetter or
        UnicodeCategory.TitlecaseLetter or
        UnicodeCategory.ModifierLetter or
        UnicodeCategory.OtherLetter or
        UnicodeCategory.DecimalDigitNumber or
        UnicodeCategory.LetterNumber or
        UnicodeCategory.OtherNumber;

    private static string? Missing(JsonElement value, string field, string expected, string ending) =>
        value.ValueKind == JsonValueKind.Undefined
            ? $"400 Bad Request: Missing/invalid '{field}'. Expected {expected}, got 'None'{ending}"
            : value.GetString()!.Length == 0
                ? $"400 Bad Request: Missing/invalid '{field}'. Expected {expected}, got ''{ending}"
                : null;

    private static IEnumerable<Warning> SenderWarnings(SendRequest request)
    {
        if (request.OriginatorText is { } text && SenderName.Length(text) > SenderName.MaxLength)
        {
            yield return new Warning(
                WarningCodes.OriginatorTextTooLong,
                "sms_originator_text",
                $"The sender name '{text}' {TooLong(text)}");
        }

        if (SenderResolver.RequestSource(request) is "subject" &&
            request.Subject is { } subject &&
            SenderName.Length(subject) > SenderName.MaxLength)
        {
            yield return new Warning(
                WarningCodes.SubjectTooLong,
                "subject",
                $"The subject '{subject}' is the sender and {TooLong(subject)}");
        }

        if (request.OriginatorNumber is { } number && !PhoneNumbers.IsPlusDigits(number))
        {
            yield return new Warning(
                WarningCodes.OriginatorNumberInvalid,
                "sms_originator_number",
                $"The sender number '{number}' is not '+' followed by digits, as the specification asks.");
        }
    }

    private static string TooLong(string name) =>
        $"has {SenderName.Length(name)} characters; the specification allows {SenderName.MaxLength}, and a phone " +
        $"shows the first {SenderName.MaxLength}, '{SenderName.Shown(name)}'.";

    private static IEnumerable<Warning> EncodingWarnings(SendRequest request)
    {
        if (request.Body.SmsFormat.ValueKind != JsonValueKind.Undefined)
        {
            yield return new Warning(
                WarningCodes.FormatDeprecated,
                "sms_format",
                "sms_format is deprecated; the specification asks for sms_character_set instead.");
        }

        if (string.Equals(request.CharacterSet, "binary", StringComparison.Ordinal) && !IsHex(request.Text ?? string.Empty))
        {
            yield return new Warning(
                WarningCodes.BinaryNotHex,
                "text",
                "A binary SMS's text must be hex-encoded bytes.");
        }
    }

    private static IEnumerable<Warning> MaxPartsWarnings(SendRequest request)
    {
        if (request.MaxParts is < 1)
        {
            yield return new Warning(
                WarningCodes.MaxPartsInvalid,
                "sms_max_parts",
                $"sms_max_parts is {request.MaxParts}; the specification's minimum is 1, so the emulator uses the " +
                "user's Max number of parts.");
        }
    }

    private static IEnumerable<Warning> RequestWarnings(SendRequest request)
    {
        if (request.ScheduledSendTime is { } scheduled && !ScheduledTime.TryParse(scheduled, out _))
        {
            yield return new Warning(
                WarningCodes.ScheduledTimeInvalid,
                "scheduled_send_time",
                $"'{scheduled}' is not an ISO 8601 date and time; the emulator sends the message at once.");
        }
    }

    private static bool IsHex(string text) =>
        text.Length % 2 == 0 && text.All(char.IsAsciiHexDigit);
}

internal enum JsonShape
{
    String,
    Number,
    Boolean,
    List,
    Addresses,
}
