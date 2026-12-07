using System.Net.Http.Headers;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

internal enum BodyFormat
{
    Json,
    Xml,
    Form,
    Multipart,
    Unparsed,
}

internal static class BodyFormats
{
    /// <summary>
    /// The specification names JSON, XML and form bodies, and K8 was seen to read <c>multipart/form-data</c> as a form
    /// too. K8 hands the bytes of any other to its validator, as it was seen to for <c>text/plain</c>, and a body without
    /// a type is taken to go the same way.
    /// </summary>
    public static BodyFormat Of(string? contentType)
    {
        if (!MediaTypeHeaderValue.TryParse(contentType, out var mediaType))
        {
            return BodyFormat.Unparsed;
        }

        if (Is(mediaType, "application/json"))
        {
            return BodyFormat.Json;
        }

        if (Is(mediaType, "application/xml") || Is(mediaType, "text/xml"))
        {
            return BodyFormat.Xml;
        }

        if (Is(mediaType, "application/x-www-form-urlencoded"))
        {
            return BodyFormat.Form;
        }

        return Is(mediaType, "multipart/form-data") ? BodyFormat.Multipart : BodyFormat.Unparsed;
    }

    private static bool Is(MediaTypeHeaderValue mediaType, string name) =>
        string.Equals(mediaType.MediaType, name, StringComparison.OrdinalIgnoreCase);
}
