namespace Stabilt.TellusTalk.Emulator;

/// <summary>The emulator's settings, from the section <c>Emulator</c>: in a container, <c>Emulator__RetentionLimit</c> and so on.</summary>
internal sealed class EmulatorOptions
{
    public const string Section = "Emulator";

    /// <summary>How many messages are kept; the oldest go first.</summary>
    public int RetentionLimit { get; set; } = 1000;

    /// <summary>
    /// The user's Sender setting in TellusTalk, shown when a request names no source: <c>replysms</c>, <c>text:&lt;name&gt;</c>,
    /// <c>number:&lt;number&gt;</c> or <c>subject</c>. Without it the setting is <c>replysms</c>.
    /// </summary>
    public string? SmsSender { get; set; }

    /// <summary>
    /// The numbers TellusTalk hands out for replies, separated by commas and tried in the order written: each user is
    /// shown one per recipient. When neither it nor an obsolete setting names one, the pool is <c>+46701740698</c>
    /// alone.
    /// </summary>
    public string? ReplyNumbers { get; set; }

    /// <summary>
    /// Obsolete: use <see cref="ReplyNumbers"/>. Honoured as a pool of one when <see cref="ReplyNumbers"/> is not set.
    /// </summary>
    public string? ReplyNumber { get; set; }

    /// <summary>
    /// Obsolete: use <see cref="SmsSender"/> and <see cref="ReplyNumbers"/>. Honoured only when <see cref="SmsSender"/>
    /// is not set.
    /// </summary>
    public string? AccountSender { get; set; }

    /// <summary>
    /// The user's Max number of parts in TellusTalk, which cuts a text sent without <c>sms_max_parts</c>; the
    /// organisation's default is 8.
    /// </summary>
    public int SmsMaxParts { get; set; } = 8;

    /// <summary>How long after a message is sent, or falls due, its delivery report goes out.</summary>
    public int ReportDelaySeconds { get; set; } = 1;

    /// <summary>Numbers whose reports say the operator could not deliver, separated by commas.</summary>
    public string FailingNumbers { get; set; } = string.Empty;

    /// <summary>Whether a send is held back when the same user sent the same subject and text to the same number in the five minutes before.</summary>
    public bool BlockDuplicates { get; set; } = true;

    public bool Fails(string number) => FailingNumbers
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Contains(number, StringComparer.Ordinal);
}
