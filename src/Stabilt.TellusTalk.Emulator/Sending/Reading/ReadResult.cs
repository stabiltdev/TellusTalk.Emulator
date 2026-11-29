using Stabilt.TellusTalk.Emulator.Requests;

namespace Stabilt.TellusTalk.Emulator.Sending.Reading;

internal abstract record ReadResult;

internal sealed record Accepted(SendRequest Request) : ReadResult;

/// <summary>A list of send objects, which K8 takes as one job; a request for each, in the list's order.</summary>
internal sealed record AcceptedList(IReadOnlyList<SendRequest> Requests) : ReadResult;

/// <summary>A request the emulator cannot record; the text says it is the emulator's limit, not TellusTalk's.</summary>
internal sealed record Refused(string Text) : ReadResult;

/// <summary>A request K8 was seen to refuse; the text is K8's own, word for word.</summary>
internal sealed record RefusedByTellusTalk(string Text) : ReadResult;

/// <summary>A body K8 was seen to refuse before it reads a send from it; the errors are its validator's, as JSON.</summary>
internal sealed record RefusedByValidation(string Errors) : ReadResult;

/// <summary>A request K8 was seen to answer with a server error; the text is K8's own, word for word.</summary>
internal sealed record FailedInTellusTalk(string Text) : ReadResult;
