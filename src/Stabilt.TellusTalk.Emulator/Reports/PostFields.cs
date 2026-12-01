using System.Text.Json;

namespace Stabilt.TellusTalk.Emulator.Reports;

/// <summary>
/// What K8 posts to a report address, as the object its JSON form is: the fields in their order. <c>TimeField</c> names
/// the one field whose time K8's XML and form write in Python's form, <c>PythonTime</c>, where its JSON writes it as the
/// field holds it.
/// </summary>
internal sealed record PostFields(JsonElement Fields, string TimeField, string? PythonTime);
