namespace Stabilt.TellusTalk.Emulator.Senders;

/// <summary>
/// A sender name and what a phone shows of it. The specification allows 11 characters, and a phone showed the first 11
/// of a longer name. A character is a code point, so the cut never splits an emoji in two.
/// </summary>
internal static class SenderName
{
    public const int MaxLength = 11;

    public static int Length(string name) => name
        .EnumerateRunes()
        .Count();

    public static string Shown(string name) => Length(name) <= MaxLength
        ? name
        : string.Concat(name
            .EnumerateRunes()
            .Take(MaxLength));
}
