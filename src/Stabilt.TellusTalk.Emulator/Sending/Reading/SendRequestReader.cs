using System.Text.Json;
using Stabilt.TellusTalk.Emulator.Requests;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

/// <summary>
/// Reads a send request the way TellusTalk accepts one: what TellusTalk was seen to refuse and what the emulator cannot
/// record is refused, and what its specification forbids becomes a warning.
/// </summary>
internal static class SendRequestReader
{
    /// <summary>
    /// The levels a body may nest, the send object or the list being the first: System.Text.Json's default depth, so a
    /// writer that adds no level to a body's values needs no depth of its own. How deep K8 reads a body was not seen.
    /// </summary>
    public const int MaxDepth = 64;

    private const string NotAnAddress = "TellusTalk Emulator: 'to' must be an address or a list of addresses.";

    private const string RecipientObjects =
        "TellusTalk Emulator: the emulator handles plain recipients only, not recipient objects. " +
        "TellusTalk itself accepts them.";

    private const string LogRecipient =
        "TellusTalk Emulator: the emulator does not handle log: recipients, which TellusTalk answers with a log_href " +
        "the emulator cannot give. TellusTalk itself accepts them.";

    private const string LogPrefix = "log:";

    /// <summary>
    /// Every channel caught, by its prefix. <c>log:</c> is not caught: TellusTalk answers it with a <c>log_href</c> that
    /// a client waits for.
    /// </summary>
    private static readonly (string Prefix, MessageChannel Channel)[] Prefixes =
    [
        ("sms:", MessageChannel.Sms),
        ("email:", MessageChannel.Email),
        ("fax:", MessageChannel.Fax),
        ("mms:", MessageChannel.Mms),
        ("voice:", MessageChannel.Voice),
        ("group:", MessageChannel.Group),
    ];

    private static readonly Warning ListBody = new(
        WarningCodes.BodyIsAList,
        null,
        "The body is a list of send objects, which TellusTalk's specification does not define; TellusTalk takes the " +
        "list as one job.");

    private static readonly JsonDocumentOptions BodyOptions = new() { MaxDepth = MaxDepth };

    /// <summary>
    /// K8 reads JSON that does not parse, an empty body included, as an empty object. The document is disposed before
    /// the result returns, which <see cref="Read(JsonElement)"/> allows for by keeping copies of what it takes from it.
    /// </summary>
    public static ReadResult Read(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, BodyOptions);
        }
        catch (JsonException)
        {
            return AsEmptyObject();
        }

        using (document)
        {
            return Read(document.RootElement);
        }
    }

    /// <summary>
    /// A body that is no object K8 reads as an empty object when it is false by Python's truth test, and validates
    /// otherwise; a list of objects it takes as one job.
    /// </summary>
    public static ReadResult Read(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            return ReadObject(root, valuesAreText: false);
        }

        if (PythonText.IsFalse(root))
        {
            return AsEmptyObject();
        }

        return BodyValidation.Errors(root) is { } errors ? new RefusedByValidation(errors) : ReadList(root);
    }

    /// <summary>
    /// How K8 answers a list in which one object is refused was not seen; the first object refused refuses the list,
    /// and nothing in it is caught.
    /// </summary>
    private static ReadResult ReadList(JsonElement root)
    {
        List<SendRequest> requests = [];
        foreach (var item in root.EnumerateArray())
        {
            var read = ReadObject(item, valuesAreText: false);
            if (read is not Accepted { Request: var request })
            {
                return read;
            }

            requests.Add(request with { Warnings = [ListBody, .. request.Warnings] });
        }

        return new AcceptedList(requests);
    }

    /// <summary>
    /// The fields <see cref="XmlBody"/> or <see cref="FormBody"/> converts a body into. XML and forms have nothing but
    /// text, so a string the emulator reads as a number or a flag is no wrong type there.
    /// </summary>
    public static ReadResult ReadConverted(JsonElement fields) => ReadObject(fields, valuesAreText: true);

    private static ReadResult ReadObject(JsonElement root, bool valuesAreText)
    {
        var body = root.Deserialize<SendRequestBody>()!;
        if (SendRequestRules.Refusal(body) is { } refusedByTellusTalk)
        {
            return refusedByTellusTalk;
        }

        var (addresses, refusal) = ReadAddresses(body.To);
        if (refusal is not null)
        {
            return new Refused(refusal);
        }

        if (addresses.Any(address => address.StartsWith(LogPrefix, StringComparison.Ordinal)))
        {
            return new Refused(LogRecipient);
        }

        var warnings = new List<Warning>();
        var recipients = addresses
            .Select(address => ReadRecipient(address, warnings))
            .ToList();

        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in root.EnumerateObject())
        {
            fields[field.Name] = field.Value.Clone();
        }

        warnings.AddRange(FieldWarnings(fields, valuesAreText));

        var request = ReadRequest(recipients, body, fields, warnings);

        return new Accepted(request with
        {
            Warnings = [.. warnings, .. SendRequestRules.Check(request)],
            SmsWarnings = SendRequestRules.CheckSms(request),
        });
    }

    /// <summary>
    /// A body of a type K8 does not parse, whose bytes K8 hands its validator; an empty one is false by Python's truth
    /// test, so K8 is taken to read it as an empty object, as it does an empty JSON body.
    /// </summary>
    public static ReadResult ReadUnparsed(int length) =>
        length == 0 ? AsEmptyObject() : new RefusedByValidation(BodyValidation.Bytes(length));

    private static ReadResult AsEmptyObject() => SendRequestRules.Refusal(new SendRequestBody())!;

    private static SendRequest ReadRequest(
        List<Recipient> recipients,
        SendRequestBody body,
        Dictionary<string, JsonElement> fields,
        List<Warning> warnings)
    {
        var (reportTo, invalidReportTo) = ReadReportAddresses(body.ReportTo, "report_to", warnings);
        var (replyTo, invalidReplyTo) = ReadReportAddresses(body.ReplyTo, "reply_to", warnings);

        return new()
        {
            Recipients = recipients,
            Text = ReadString(body.Text),
            Subject = ReadString(body.Subject),
            Header = ReadString(body.SmsHeader),
            OriginatorSource = ReadString(body.SmsOriginatorSource),
            OriginatorText = ReadString(body.SmsOriginatorText),
            OriginatorNumber = ReadString(body.SmsOriginatorNumber),
            CharacterSet = ReadCharacterSet(body),
            MaxParts = ReadCount(body.SmsMaxParts),
            ValidityTime = ReadCount(body.SmsValidityTime),
            Udh = ReadString(body.SmsUdh),
            SingleThread = body.SmsSingleThread.ValueKind == JsonValueKind.True ||
                IsString(body.SmsSingleThread, "true"),
            Flash = ReadFlash(body.SmsFlash),
            ScheduledSendTime = ReadString(body.ScheduledSendTime),
            ReportTo = reportTo,
            InvalidReportTo = invalidReportTo,
            ReplyTo = replyTo,
            InvalidReplyTo = invalidReplyTo,
            Body = body,
            Fields = fields,
            Warnings = warnings,
        };
    }

    /// <summary>
    /// The deprecated <c>sms_format</c> stands in when <c>sms_character_set</c> is absent, null or empty, as
    /// <see cref="SendRequestRules"/> reads it; the rules have refused any value but the four character sets.
    /// </summary>
    private static string? ReadCharacterSet(SendRequestBody body)
    {
        var value = SendRequestRules.IsUnset(body.SmsCharacterSet) ? body.SmsFormat : body.SmsCharacterSet;

        return ReadString(value) is { Length: > 0 } characterSet ? characterSet : null;
    }

    /// <summary>
    /// K8 sent <c>true</c> and <c>"true"</c> as a flash SMS and <c>"false"</c> as an ordinary one, so it does not read the
    /// string by Python's truth test; whether it takes any other value as flash was not seen.
    /// </summary>
    private static bool ReadFlash(JsonElement value) =>
        value.ValueKind == JsonValueKind.True || IsString(value, "true");

    private static bool IsString(JsonElement value, string text) =>
        value.ValueKind == JsonValueKind.String && string.Equals(value.GetString(), text, StringComparison.Ordinal);

    /// <summary>The addresses read, and those that could not be, as sent, for the answer to list.</summary>
    private static (List<ReportAddress> Addresses, List<string> Invalid) ReadReportAddresses(
        JsonElement value,
        string name,
        List<Warning> warnings)
    {
        IEnumerable<JsonElement> values = value.ValueKind switch
        {
            JsonValueKind.String => [value],
            JsonValueKind.Array => value.EnumerateArray(),
            _ => [],
        };

        var addresses = new List<ReportAddress>();
        var invalid = new List<string>();
        foreach (var item in values.Where(item => item.ValueKind == JsonValueKind.String))
        {
            var text = item.GetString()!;
            if (ReportAddress.Parse(text) is { } address)
            {
                addresses.Add(address);
            }
            else
            {
                invalid.Add(text);
                warnings.Add(new Warning(
                    WarningCodes.ReportAddressInvalid,
                    name,
                    $"'{text}' is no e-mail address, sms: number or http(s) URL; the emulator leaves it out."));
            }
        }

        return (addresses, invalid);
    }

    /// <summary>K8's rules have refused every other <c>to</c>: it is a string, a list or an object here.</summary>
    private static (IReadOnlyList<string> Addresses, string? Refusal) ReadAddresses(JsonElement to)
    {
        if (to.ValueKind == JsonValueKind.String)
        {
            return ([to.GetString()!], null);
        }

        if (to.ValueKind == JsonValueKind.Object)
        {
            return ([], RecipientObjects);
        }

        var items = to
            .EnumerateArray()
            .ToList();

        if (items.Exists(item => item.ValueKind == JsonValueKind.Object))
        {
            return ([], RecipientObjects);
        }

        if (items.Exists(item => item.ValueKind != JsonValueKind.String))
        {
            return ([], NotAnAddress);
        }

        var addresses = items
            .Select(item => item.GetString()!)
            .ToList();

        return (addresses, null);
    }

    private static Recipient ReadRecipient(string address, List<Warning> warnings)
    {
        foreach (var (prefix, channel) in Prefixes)
        {
            if (address.StartsWith(prefix, StringComparison.Ordinal))
            {
                var rest = address[prefix.Length..];

                return channel switch
                {
                    MessageChannel.Email => ReadEmail(rest, address, warnings),
                    MessageChannel.Group => new Recipient(channel, rest, address),
                    MessageChannel.Sms => ReadSmsNumber(rest, address, warnings),
                    _ => ReadNumber(channel, rest, address, warnings),
                };
            }
        }

        warnings.Add(new Warning(
            WarningCodes.MissingPrefix,
            "to",
            $"'{address}' lacks the 'sms:' prefix the specification asks for; the emulator reads it as an SMS number."));

        return ReadNumber(MessageChannel.Sms, address, address, warnings);
    }

    /// <summary>
    /// K8 was seen blocking an <c>sms:</c> number that is empty, a <c>+</c> alone, or holds a letter. An address
    /// without a prefix is read as an SMS number on a guess, since it could be an e-mail address, so it is never
    /// blocked as one.
    /// </summary>
    private static Recipient ReadSmsNumber(string number, string address, List<Warning> warnings)
    {
        var recipient = ReadNumber(MessageChannel.Sms, number, address, warnings);

        return recipient with { Invalid = PhoneNumbers.Invalid(recipient.Address) };
    }

    /// <summary>
    /// That TellusTalk removes spaces and hyphens has been observed in an SMS number, not in another channel's.
    /// </summary>
    private static Recipient ReadNumber(MessageChannel channel, string number, string address, List<Warning> warnings)
    {
        if (number.Contains(' ', StringComparison.Ordinal))
        {
            number = number.Replace(" ", string.Empty, StringComparison.Ordinal);
            warnings.Add(new Warning(
                WarningCodes.SpacesRemoved,
                "to",
                channel == MessageChannel.Sms
                    ? $"'{address}' contains spaces; TellusTalk removes them, and so does the emulator."
                    : $"'{address}' contains spaces; the emulator removes them, as TellusTalk does in an SMS number."));
        }

        if (number.Contains('-', StringComparison.Ordinal))
        {
            number = number.Replace("-", string.Empty, StringComparison.Ordinal);
            warnings.Add(new Warning(
                WarningCodes.HyphensRemoved,
                "to",
                channel == MessageChannel.Sms
                    ? $"'{address}' contains hyphens; TellusTalk removes them, and so does the emulator."
                    : $"'{address}' contains hyphens; the emulator removes them, as TellusTalk does in an SMS " +
                      "number."));
        }

        if (channel == MessageChannel.Sms && PhoneNumbers.AsSwedish(number) is { } swedish)
        {
            warnings.Add(new Warning(
                WarningCodes.NotDigits,
                "to",
                $"'{number}' is not '+' followed by digits, as the specification asks of an SMS number; TellusTalk " +
                $"reads it as '{swedish}', and so does the emulator."));
            number = swedish;
        }
        else if (!PhoneNumbers.IsPlusDigits(number))
        {
            warnings.Add(new Warning(
                WarningCodes.NotDigits,
                "to",
                $"'{number}' is not '+' followed by digits, as the specification asks of {NumberKind(channel)} number."));
        }

        return new Recipient(channel, number, address);
    }

    private static string NumberKind(MessageChannel channel) => channel switch
    {
        MessageChannel.Sms => "an SMS",
        MessageChannel.Fax => "a fax",
        MessageChannel.Mms => "an MMS",
        MessageChannel.Voice => "a voice",
        _ => throw new InvalidOperationException($"The channel '{channel}' has no numbers."),
    };

    /// <summary>The specification's pattern for an e-mail address is <c>.+@.+</c>: an '@' with a character each side.</summary>
    private static Recipient ReadEmail(string emailAddress, string address, List<Warning> warnings)
    {
        if (emailAddress.Length < 3 || !emailAddress.AsSpan()[1..^1].Contains('@'))
        {
            warnings.Add(new Warning(
                WarningCodes.EmailInvalid,
                "to",
                $"'{address}' is not a name, '@' and a domain, as the specification asks of an e-mail address."));
        }

        return new Recipient(MessageChannel.Email, emailAddress, address);
    }

    /// <summary>In the order the fields arrived, so the warnings read the way the request does.</summary>
    private static IEnumerable<Warning> FieldWarnings(Dictionary<string, JsonElement> fields, bool valuesAreText)
    {
        foreach (var (name, value) in fields)
        {
            if (!SendRequestBody.Names.Contains(name))
            {
                yield return new Warning(
                    WarningCodes.UnknownField,
                    name,
                    $"'{name}' is not a field TellusTalk's specification defines; TellusTalk accepts it and ignores it.");
            }
            else if (SendRequestRules.Shapes.TryGetValue(name, out var expected) &&
                value.ValueKind != JsonValueKind.Null &&
                !Matches(expected, value) &&
                !(valuesAreText && IsReadAsText(expected, value)))
            {
                yield return new Warning(WarningCodes.WrongJsonType, name, WrongTypeText(name, value, expected));
            }
        }
    }

    /// <summary>
    /// The strings the emulator reads as a number or a flag: a count the rules let through is one <c>int()</c> reads,
    /// and a flag is read from <c>"true"</c> and <c>"false"</c> only.
    /// </summary>
    private static bool IsReadAsText(JsonShape shape, JsonElement value) => shape switch
    {
        JsonShape.Number => value.ValueKind == JsonValueKind.String,
        JsonShape.Boolean => IsString(value, "true") || IsString(value, "false"),
        _ => false,
    };

    private static string WrongTypeText(string name, JsonElement value, JsonShape expected)
    {
        var flashString = string.Equals(name, "sms_flash", StringComparison.Ordinal) &&
            (IsString(value, "true") || IsString(value, "false"));
        var count = expected == JsonShape.Number && value.ValueKind == JsonValueKind.String
            ? ReadCount(value)
            : null;
        var reading = flashString
            ? $"TellusTalk reads the string \"{value.GetString()}\" as {value.GetString()}."
            : count is not null
                ? $"the emulator counts the string \"{value.GetString()}\" as {count}, " +
                  "reading it as Python's int() does."
                : "TellusTalk accepts the request, but how it reads the value is unknown.";

        return $"'{name}' should be {Description(expected)}; {reading}";
    }

    private static bool Matches(JsonShape shape, JsonElement value) => shape switch
    {
        JsonShape.String => value.ValueKind == JsonValueKind.String,
        JsonShape.Number => value.ValueKind == JsonValueKind.Number,
        JsonShape.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        JsonShape.List => value.ValueKind == JsonValueKind.Array,
        _ => value.ValueKind == JsonValueKind.String ||
            (value.ValueKind == JsonValueKind.Array && value
                .EnumerateArray()
                .All(item => item.ValueKind == JsonValueKind.String)),
    };

    private static string Description(JsonShape shape) => shape switch
    {
        JsonShape.String => "a string",
        JsonShape.Number => "a number",
        JsonShape.Boolean => "true or false",
        JsonShape.List => "a list",
        _ => "an address or a list of addresses",
    };

    /// <summary>
    /// A string field of another JSON type is read as its JSON text, the way it would read when printed; a JSON null
    /// is read as absent, since serializers commonly write one for a field they leave out.
    /// </summary>
    private static string? ReadString(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => value.GetRawText(),
    };

    /// <summary>
    /// A count as Python's <c>int()</c> gives it; one beyond the range of an <see cref="int"/> is read as the nearest
    /// <see cref="int"/>, a reading of the emulator's own.
    /// </summary>
    private static int? ReadCount(JsonElement value) =>
        PythonText.Int(value) is { } count ? int.CreateSaturating(count) : null;
}
