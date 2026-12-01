using Stabilt.TellusTalk.Emulator.Requests;

namespace Stabilt.TellusTalk.Emulator.Senders;

/// <summary>A reply number a stored SMS shows from <paramref name="User"/> to <paramref name="Recipient"/>.</summary>
internal sealed record HeldNumber(string User, string Recipient, string Number);

/// <summary>The numbers TellusTalk hands out for replies: each user is shown one per recipient.</summary>
internal static class ReplyNumberPool
{
    public const string DefaultNumber = "+46701740698";

    public static bool TryParse(string value, out IReadOnlyList<string> numbers)
    {
        var listed = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        numbers = listed.Length > 0 && listed.All(PhoneNumbers.IsPlusDigits) ? listed : [];

        return numbers.Count > 0;
    }

    public static IReadOnlyList<string> From(EmulatorOptions options) => options switch
    {
        { ReplyNumbers: { } listed } when TryParse(listed, out var numbers) => numbers,
        { ReplyNumber: { } number } => [number],
        { SmsSender: null, AccountSender: { } account } when PhoneNumbers.IsPlusDigits(account) => [account],
        _ => [DefaultNumber],
    };

    public static string Choose(IReadOnlyList<string> pool, string user, string recipient, IEnumerable<HeldNumber> held)
    {
        var heldForRecipient = held
            .Where(entry => string.Equals(entry.Recipient, recipient, StringComparison.Ordinal))
            .ToList();

        if (heldForRecipient.Find(entry => string.Equals(entry.User, user, StringComparison.Ordinal)) is { } own)
        {
            return own.Number;
        }

        var heldByOthers = heldForRecipient
            .Select(entry => entry.Number)
            .ToHashSet(StringComparer.Ordinal);

        // K8 was not seen with every number held; sharing the first is the emulator's choice.
        return pool.FirstOrDefault(number => !heldByOthers.Contains(number)) ?? pool[0];
    }
}
