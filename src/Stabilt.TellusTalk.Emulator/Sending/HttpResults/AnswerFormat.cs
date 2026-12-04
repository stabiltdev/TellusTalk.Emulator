using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace Stabilt.TellusTalk.Emulator.Sending.HttpResults;

internal enum AnswerFormat
{
    Json,
    Xml,
    Form,
}

/// <summary>
/// K8 was seen to answer in the XML or JSON that <c>Accept</c> named, and in the body's format without <c>Accept</c> or
/// with <c>*/*</c>. How it weighs quality values and several types, and what it answers <c>text/xml</c> or a form in
/// <c>Accept</c>, was not seen.
/// </summary>
internal static class AnswerFormats
{
    public static AnswerFormat Choose(IList<MediaTypeHeaderValue> accept, AnswerFormat body) => accept
        .Where(type => Quality(type) > 0)
        .OrderByDescending(Quality)
        .Select(type => Named(type.MediaType))
        .OfType<AnswerFormat>()
        .FirstOrDefault(body);

    public static string ContentType(AnswerFormat format) => format switch
    {
        AnswerFormat.Json => "application/json",
        AnswerFormat.Xml => "application/xml",
        AnswerFormat.Form => "application/x-www-form-urlencoded",
        _ => throw new InvalidOperationException($"No content type for the answer format '{format}'."),
    };

    private static double Quality(MediaTypeHeaderValue type) => type.Quality ?? 1;

    private static AnswerFormat? Named(StringSegment mediaType)
    {
        if (Is(mediaType, "application/json"))
        {
            return AnswerFormat.Json;
        }

        if (Is(mediaType, "application/xml") || Is(mediaType, "text/xml"))
        {
            return AnswerFormat.Xml;
        }

        return Is(mediaType, "application/x-www-form-urlencoded") ? AnswerFormat.Form : null;
    }

    private static bool Is(StringSegment mediaType, string name) =>
        mediaType.Equals(name, StringComparison.OrdinalIgnoreCase);
}
